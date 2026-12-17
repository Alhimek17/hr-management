using HrApp.Api.Models;
using HrApp.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace HrApp.Api.Controllers;

using Microsoft.AspNetCore.Authorization;
using MongoDB.Driver;
using System.Security.Cryptography;

public record RegisterDto(string Username, string Password, string? Role, string? FullName);
public record LoginDto(string Username, string Password);
public record ProfileDto(string FullName, string Phone);
public record AccessDto(string Role, string Department);
public record ForgotDto(string Username);
public record ResetDto(string Token, string Password);
public record PasswordDto(string Current, string Password);

[ApiController, Route("api/auth")]
public class AuthController(UserService service, IConfiguration _config, ResetMail mail,
    ILogger<AuthController> logger) : ControllerBase
{
    private string MyId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private static string Normalize(string email) => email.Trim().ToLowerInvariant();
    private static bool Valid(string password) => password.Length >= 8 && Encoding.UTF8.GetByteCount(password) <= 72;
    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static object PublicInfo(User u) => new { u.Id, u.Username, u.FullName, u.Phone, u.Role, u.Department };
    private static UpdateDefinition<User> Change(string password) => Builders<User>.Update
        .Set(u => u.PasswordHash, BCrypt.Net.BCrypt.HashPassword(password))
        .Set(u => u.Stamp, Guid.NewGuid().ToString())
        .Unset(u => u.ResetHash).Unset(u => u.ResetUntil);

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterDto dto)
    {
        var email = Normalize(dto.Username);
        if (dto.Role is not (null or "Employee") || !Valid(dto.Password) || dto.FullName?.Length > 120 ||
            !System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email ||
            !address.Host.Contains('.') || email.Length > 254)
            return BadRequest("Проверьте email и пароль (от 8 символов до 72 байт).");
        try
        {
            await service.Users.InsertOneAsync(new User { Username = email, FullName = dto.FullName?.Trim() ?? "",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password) });
            return Ok();
        }
        catch (MongoWriteException ex) when (ex.WriteError.Code == 11000)
        {
            return BadRequest("Этот email уже зарегистрирован.");
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        var user = await service.GetByUsername(Normalize(dto.Username));
        if (user == null || Encoding.UTF8.GetByteCount(dto.Password) > 72 ||
            !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash)) return Unauthorized();
        return Ok(new { token = GenerateJwtToken(user), role = user.Role });
    }

    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Me() => Ok(PublicInfo((await service.ById(MyId))!));

    [Authorize, HttpPut("me")]
    public async Task<IActionResult> Edit(ProfileDto dto)
    {
        if (dto.FullName.Trim().Length is < 2 or > 120 || (dto.Phone.Length > 0 &&
            !System.Text.RegularExpressions.Regex.IsMatch(dto.Phone, @"^\+?[0-9]{10,15}\z")))
            return BadRequest("Укажите ФИО и телефон из 10–15 цифр или оставьте телефон пустым.");
        await service.Users.UpdateOneAsync(u => u.Id == MyId, Builders<User>.Update
            .Set(u => u.FullName, dto.FullName.Trim()).Set(u => u.Phone, dto.Phone));
        return Ok();
    }

    [Authorize, HttpPut("password")]
    public async Task<IActionResult> Password(PasswordDto dto)
    {
        var me = (await service.ById(MyId))!;
        if (!Valid(dto.Password) || Encoding.UTF8.GetByteCount(dto.Current) > 72 ||
            !BCrypt.Net.BCrypt.Verify(dto.Current, me.PasswordHash)) return BadRequest("Проверьте оба пароля.");
        var result = await service.Users.UpdateOneAsync(u => u.Id == me.Id && u.PasswordHash == me.PasswordHash,
            Change(dto.Password));
        return result.ModifiedCount == 1 ? Ok() : Unauthorized();
    }

    [HttpPost("forgot")]
    public async Task<IActionResult> Forgot(ForgotDto dto)
    {
        var email = Normalize(dto.Username);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var digest = Digest(token);
        var now = DateTime.UtcNow;
        var updated = await service.Users.UpdateOneAsync(u => u.Username == email &&
            (u.ResetUntil == null || u.ResetUntil < now.AddMinutes(19)), Builders<User>.Update
            .Set(u => u.ResetHash, digest).Set(u => u.ResetUntil, now.AddMinutes(20)));
        if (updated.ModifiedCount == 1)
        {
            try { await mail.Send(email, token); }
            catch (Exception)
            {
                logger.LogError("Password reset delivery failed. Check SMTP settings.");
                await service.Users.UpdateOneAsync(u => u.ResetHash == digest,
                    Builders<User>.Update.Unset(u => u.ResetHash).Unset(u => u.ResetUntil));
            }
        }
        return Ok();
    }

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetDto dto)
    {
        if (dto.Token.Length != 64 || !Valid(dto.Password)) return BadRequest("Проверьте ссылку и пароль.");
        var digest = Digest(dto.Token);
        var now = DateTime.UtcNow;
        var result = await service.Users.UpdateOneAsync(u => u.ResetHash == digest && u.ResetUntil > now,
            Change(dto.Password));
        return result.ModifiedCount == 1 ? Ok() : BadRequest("Ссылка уже использована или устарела.");
    }

    [Authorize(Roles = "HR"), HttpGet("users")]
    public async Task<IActionResult> Users() =>
        Ok((await service.Users.Find(u => u.Role != "HR").ToListAsync()).Select(PublicInfo));

    [Authorize(Roles = "HR"), HttpPut("users/{id}")]
    public async Task<IActionResult> Access(string id, AccessDto dto)
    {
        var department = dto.Department.Trim();
        if (!MongoDB.Bson.ObjectId.TryParse(id, out _) || dto.Role is not ("Manager" or "Employee")
            || department.Length > 80 || (dto.Role == "Manager" && department.Length == 0))
            return BadRequest("Проверьте роль и отдел руководителя.");
        var result = await service.Users.UpdateOneAsync(u => u.Id == id && u.Role != "HR",
            Builders<User>.Update.Set(u => u.Role, dto.Role).Set(u => u.Department, department)
                .Set(u => u.Stamp, Guid.NewGuid().ToString()));
        return result.ModifiedCount == 1 ? Ok() : NotFound();
    }

    [Authorize(Roles = "Manager"), HttpGet("team")]
    public async Task<IActionResult> Team()
    {
        var manager = (await service.ById(MyId))!;
        if (manager.Role != "Manager" || string.IsNullOrWhiteSpace(manager.Department)) return Forbid();
        return Ok(await service.Db.GetCollection<Employee>("employees")
            .Find(e => e.Department == manager.Department && e.Status != "Уволен")
            .Project(e => new { e.FullName, e.Position, e.Department }).ToListAsync());
    }

    private string GenerateJwtToken(User user)
    {
        var claims = new[]
        {
            new Claim("stamp", user.Stamp),
            new Claim(ClaimTypes.NameIdentifier, user.Id!),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role)
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:SecretKey"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.Now.AddHours(2),
            signingCredentials: creds
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
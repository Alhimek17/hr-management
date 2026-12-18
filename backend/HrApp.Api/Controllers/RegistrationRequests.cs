using HrApp.Api.Models;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HrApp.Api.Controllers;

// The other partial declaration applies HR authorization and the staff write lock.
public partial class EmployeesController
{
    private static FilterDefinition<User> Pending()
    {
        var f = Builders<User>.Filter;
        return f.Eq(u => u.Role,"Employee") & f.Ne(u => u.Rejected,true)
            & (f.Eq(u => u.EmployeeId,"") | f.Exists(u => u.EmployeeId,false));
    }

    [HttpGet("requests/count")]
    public async Task<IActionResult> RequestCount() => Ok(await accounts.Users.CountDocumentsAsync(Pending()));

    [HttpGet("requests")]
    public async Task<IActionResult> Requests()
    {
        var rows = await accounts.Users.Find(Pending()).SortByDescending(u => u.RegisteredAt)
            .Project(u => new { u.Id, u.Username, u.FullName, u.Phone, u.RegisteredAt }).ToListAsync();
        var emails = rows.Select(u => u.Username).ToArray();
        var matches = await staffing.People.Find(e => emails.Contains(e.Email))
            .Project(e => new { e.Id, e.Email, e.Number, e.FullName, e.Department, e.Position, e.Status, e.Version })
            .ToListAsync();
        var byEmail = matches.ToLookup(e => e.Email);
        return Ok(rows.Select(u => new {
            u.Id, u.Username, u.FullName, u.Phone, u.RegisteredAt, matches = byEmail[u.Username]
        }));
    }

    private async Task<User?> Applicant(string id)
    {
        if (!ObjectId.TryParse(id,out _)) return null;
        return await accounts.Users.Find(Pending() & Builders<User>.Filter.Eq(u => u.Id,id)).FirstOrDefaultAsync();
    }

    private async Task<bool> Review(User applicant, string employeeId, string? managerDepartment = null)
    {
        var f = Builders<User>.Filter;
        var update = Builders<User>.Update.Set(u => u.EmployeeId,employeeId)
            .Set(u => u.Rejected,employeeId == "")
            .Set(u => u.ReviewedAt, DateTime.UtcNow).Set(u => u.ReviewedBy,User.Identity!.Name!);
        if (managerDepartment != null)
            update = update.Set(u => u.Role,"Manager").Set(u => u.Department,managerDepartment)
                .Set(u => u.Stamp, Guid.NewGuid().ToString())
                .Unset(u => u.ResetHash).Unset(u => u.ResetUntil);
        var result = await accounts.Users.UpdateOneAsync(Pending() & f.Eq(u => u.Id, applicant.Id)
            & f.Eq(u => u.Username, applicant.Username), update);
        return result.ModifiedCount == 1;
    }

    [HttpPost("requests/{id}/reject")]
    public async Task<IActionResult> Reject(string id)
    {
        var user = await Applicant(id);
        if (user == null || !await Review(user,"")) return Conflict("Заявка уже обработана.");
        return NoContent();
    }

    public record LinkForm(string EmployeeId, int Version, bool IdentityChecked);

    [HttpPost("requests/{id}/link")]
    public async Task<IActionResult> Link(string id, LinkForm form)
    {
        var user = await Applicant(id);
        if (user == null) return Conflict("Заявка уже обработана.");
        if (!form.IdentityChecked) return BadRequest("Проверьте личность заявителя и его email.");
        var matches = await staffing.People.Find(e => e.Email == user.Username).Limit(2).ToListAsync();
        if (matches.Count != 1) return Conflict("Проверьте совпадение и уникальность email в карточках.");
        var card = matches[0];
        if (card.Id != form.EmployeeId || card.Version != form.Version || card.Status != "Работает" ||
            card.IsManager() || await accounts.Users.Find(u => u.EmployeeId == card.Id).AnyAsync())
            return Conflict("Карточка недоступна или изменилась. Обновите список заявок.");
        if (!await Review(user,card.Id!)) return Conflict("Заявка уже обработана.");
        return NoContent();
    }

    [HttpPost("requests/{id}/hire")]
    public async Task<IActionResult> Hire(string id, Employee emp)
    {
        var user = await Applicant(id);
        if (user == null) return Conflict("Заявка уже обработана.");
        return await Save(null,emp,user);
    }
}

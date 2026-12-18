using MongoDB.Driver;
using MongoDB.Bson;
using HrApp.Api.Models;
using HrApp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrApp.Api.Controllers;

[StaffWrite]
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "HR")] // Доступ только для роли HR
public partial class EmployeesController(EmployeeService _service, Staffing staffing, UserService accounts) : ControllerBase
{


    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await _service.GetAll());

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest();
        var emp = await _service.GetById(id);
        return emp == null ? NotFound() : Ok(emp);
    }

    [HttpPost]
    public Task<IActionResult> Create(Employee emp) => Save(null, emp);

    [HttpPut("{id}")]
    public Task<IActionResult> Update(string id, Employee emp) => Save(id, emp);

    private async Task<IActionResult> Save(string? id, Employee emp, User? applicant = null)
    {
        var password = emp.TakePassword();
        Employee? old = null;
        if (id != null)
        {
            if (!ObjectId.TryParse(id, out _)) return BadRequest();
            old = await _service.GetById(id);
            if (old == null) return NotFound();
            if (old.Version != emp.Version) return Conflict("Карточка изменилась. Откройте её заново.");
        }
        emp.Id = id;
        if (emp.Status != "Уволен" && await staffing.Assign(emp) is string issue) return BadRequest(issue);
        if (emp.Number == "") emp.Number = old?.Number is { Length: > 0 } number ? number :
            System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000).ToString();
        if (StaffRules.Check(emp) is string message) return BadRequest(message);
        if (applicant != null)
        {
            if ((!emp.IsManager() && emp.JobId == "") || password != "" || emp.Email != applicant.Username)
                return BadRequest("Выберите должность, сохраните email заявителя и его пароль.");
            if (emp.IsManager())
            {
                if (!await staffing.Departments.Find(d => d.Name == emp.Department).AnyAsync())
                    return BadRequest("Выберите существующий отдел.");
                if (emp.HireDate == "") emp.HireDate = Today;
            }
            if (await staffing.People.Find(e => e.Email == emp.Email).AnyAsync())
                return Conflict("Карточка уже существует. Проверьте её в списке заявок.");
        }
        User? manager = null;
        if (old == null && applicant == null && emp.IsManager())
        {
            if (emp.Email == "" || password.Length < 8 || System.Text.Encoding.UTF8.GetByteCount(password) > 72)
                return BadRequest("Для руководителя нужны email и пароль от 8 символов.");
            if (!await staffing.Departments.Find(d => d.Name == emp.Department).AnyAsync())
                return BadRequest("Выберите существующий отдел.");
            if (await accounts.GetByUsername(emp.Email) != null || await staffing.People.Find(e => e.Email == emp.Email).AnyAsync())
                return Conflict("Email занят. Укажите свободный адрес руководителя.");
            if (emp.HireDate == "") emp.HireDate = Today;
            manager = new User { Username = emp.Email, FullName = emp.FullName, Phone = emp.Phone,
                Department = emp.Department, Role = "Manager", PasswordHash = BCrypt.Net.BCrypt.HashPassword(password) };
        }
        else if (password != "") return BadRequest("Пароль доступен только при создании руководителя.");
        if (old != null && (old.Email != emp.Email || old.Department != emp.Department || old.IsManager() != emp.IsManager())
            && await accounts.Users.Find(u => u.EmployeeId == id).AnyAsync())
            return Conflict("У сотрудника есть аккаунт. Сохраните email и используйте кадровый перевод для смены назначения.");
        if (PrepareEmployment(emp,old) is string problem) return BadRequest(problem);
        var changes = old == null ? "Создание карточки" : StaffRules.Changes(old, emp);
        if (changes == "") return NoContent();
        emp.History = old?.History ?? [];
        emp.History.Add(new StaffChange(DateTime.UtcNow, User.Identity!.Name!, changes));
        emp.Version = (old?.Version ?? 0) + 1;
        try
        {
            if (old == null)
            {
                await _service.Create(emp);
                if (applicant != null)
                {
                    try
                    {
                        if (!await Review(applicant, emp.Id!, emp.IsManager() ? emp.Department : null))
                        {
                            await _service.Delete(emp.Id!, emp.Version);
                            return Conflict("Заявка изменилась. Обновите список.");
                        }
                    }
                    catch
                    {
                        if (!await accounts.Users.Find(u => u.EmployeeId == emp.Id).AnyAsync())
                            await _service.Delete(emp.Id!, emp.Version);
                        throw;
                    }
                }
                if (manager != null)
                {
                    manager.EmployeeId = emp.Id!;
                    try { await accounts.Users.InsertOneAsync(manager); }
                    catch (MongoWriteException ex) when (ex.WriteError.Code == 11000)
                    {
                        await _service.Delete(emp.Id!, emp.Version);
                        return Conflict("Этот адрес уже зарегистрирован.");
                    }
                    catch
                    {
                        if (!await accounts.Users.Find(u => u.EmployeeId == emp.Id).AnyAsync())
                            await _service.Delete(emp.Id!,emp.Version);
                        throw;
                    }
                }
                return CreatedAtAction(nameof(Get), new { id = emp.Id }, emp);
            }
            return await _service.Update(emp, old.Version) ? NoContent() : Conflict("Откройте карточку заново.");
        }
        catch (MongoWriteException ex) when (ex.WriteError.Code == 11000)
        {
            return Conflict("Этот табельный номер уже занят.");
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id, int? version)
    {
        if (version < 0 || !ObjectId.TryParse(id, out _)) return BadRequest();
        if (await _service.Delete(id, version)) return NoContent();
        return version == null ? NotFound() : Conflict("Обновите список сотрудников.");
    }
}

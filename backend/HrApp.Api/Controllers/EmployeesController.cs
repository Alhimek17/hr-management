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

    private async Task<IActionResult> Save(string? id, Employee emp)
    {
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
        if (!ObjectId.TryParse(id, out _)) return BadRequest();
        if (await _service.Delete(id, version)) return NoContent();
        return version == null ? NotFound() : Conflict("Обновите список сотрудников.");
    }
}

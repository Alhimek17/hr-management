using HrApp.Api.Services;
using HrApp.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HrApp.Api.Controllers;

[ApiController, Authorize(Roles="HR"), Route("api/staffing"), StaffWrite]
public class StaffingController(Staffing db) : ControllerBase
{
    public record DepartmentForm(string Name);
    public record JobForm(string DepartmentId,string Name,decimal Salary,decimal Capacity);
    private string Author => User.Identity!.Name!;
    private static string NewId() => Guid.NewGuid().ToString("N");

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var departments = await db.Departments.Find(_ => true).SortBy(d => d.Name).ToListAsync();
        var jobs = await db.Jobs.Find(_ => true).SortBy(j => j.Name).ToListAsync();
        var assignments = await db.People.Find(e => e.JobId != "" && e.Status != "Уволен")
            .Project(e => new { e.JobId,e.Rate }).ToListAsync();
        var rates = assignments.ToLookup(a => a.JobId);
        return Ok(new { departments, jobs = jobs.Select(j => new {
            j.Id,j.Name,j.DepartmentId,j.Salary,j.Capacity, used = rates[j.Id].Sum(a => a.Rate)
        }) });
    }

    [HttpPost("departments")]
    [HttpPut("departments/{id}")]
    public async Task<IActionResult> Department(DepartmentForm form, [FromRoute] string? id = null)
    {
        var name = form.Name.Trim();
        if (name.Length is < 1 or > 80) return BadRequest("Название отдела должно содержать 1–80 символов.");
        var list = await db.Departments.Find(_ => true).ToListAsync();
        if (list.Any(d => d.Id != id && d.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))
            return Conflict("Отдел уже существует.");
        var item = new Division(id ?? NewId(),name);
        if (id == null) await db.Departments.InsertOneAsync(item);
        else
        {
            var old = list.FirstOrDefault(d => d.Id == id);
            if (old == null) return NotFound();
            if (old.Name != name && (await db.Accounts.Find(a => a.Department == name).AnyAsync()
                || await db.People.Find(e => e.Department == name).AnyAsync()))
                return Conflict("Это название уже используется в карточках или профилях.");
            await db.Departments.ReplaceOneAsync(d => d.Id == id,item);
            if (old.Name != name)
            {
                await db.Accounts.UpdateManyAsync(a => a.Department == old.Name,
                    Builders<User>.Update.Set(a => a.Department,name));
                await db.People.UpdateManyAsync(e => e.Department == old.Name,Builders<Employee>.Update
                    .Set(e => e.Department,name).Inc(e => e.Version,1)
                    .Push(e => e.History,new StaffChange(DateTime.UtcNow,Author,$"Отдел · {old.Name} → {name}")));
            }
        }
        return Ok(item);
    }

    [HttpDelete("departments/{id}")]
    public async Task<IActionResult> RemoveDepartment(string id)
    {
        var dept = await db.Departments.Find(d => d.Id == id).FirstOrDefaultAsync();
        if (dept == null) return NotFound();
        if (await db.Jobs.Find(j => j.DepartmentId == id).AnyAsync() ||
            await db.Accounts.Find(a => a.Department == dept.Name).AnyAsync() ||
            await db.People.Find(e => e.Department == dept.Name).AnyAsync())
            return Conflict("В отделе есть должности, сотрудники или учётные записи.");
        await db.Departments.DeleteOneAsync(d => d.Id == id);
        return NoContent();
    }

    [HttpPost("jobs")]
    [HttpPut("jobs/{id}")]
    public async Task<IActionResult> Position(JobForm form, [FromRoute] string? id = null)
    {
        var name = form.Name.Trim();
        if (name.Length is < 1 or > 80 || form.Salary is <= 0 or > 999999999 ||
            form.Capacity is <= 0 or > 9999 || decimal.Round(form.Capacity,2) != form.Capacity ||
            decimal.Round(form.Salary,2) != form.Salary) return BadRequest("Проверьте название, оклад и число ставок.");
        var dept = await db.Departments.Find(d => d.Id == form.DepartmentId).FirstOrDefaultAsync();
        if (dept == null) return BadRequest("Выберите существующий отдел.");
        var list = await db.Jobs.Find(j => j.DepartmentId == dept.Id).ToListAsync();
        if (list.Any(j => j.Id != id && j.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))
            return Conflict("Такая должность уже есть в отделе.");
        var item = new Job(id ?? NewId(),dept.Id,name,form.Salary,form.Capacity);
        if (id == null) await db.Jobs.InsertOneAsync(item);
        else
        {
            if (!list.Any(j => j.Id == id)) return BadRequest("Нельзя менять отдел позиции.");
            if (Employee.IsManagerTitle(list.Single(j => j.Id == id).Name) != Employee.IsManagerTitle(name)
                && await db.People.Find(e => e.JobId == id).AnyAsync())
                return Conflict("Для смены роли используйте отдельную штатную позицию.");
            if (await db.Occupied(id) > item.Capacity) return Conflict("Ставок меньше, чем занято сотрудниками.");
            await db.Jobs.ReplaceOneAsync(j => j.Id == id,item);
            await db.Refresh(item,dept.Name,Author);
        }
        return Ok(item);
    }

    [HttpDelete("jobs/{id}")]
    public async Task<IActionResult> RemoveJob(string id)
    {
        if (await db.People.Find(e => e.JobId == id).AnyAsync()) return Conflict("Позиция привязана к карточкам.");
        return (await db.Jobs.DeleteOneAsync(j => j.Id == id)).DeletedCount == 1 ? NoContent() : NotFound();
    }
}

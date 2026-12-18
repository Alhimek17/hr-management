using HrApp.Api.Models;
using Microsoft.AspNetCore.Mvc.Filters;
using MongoDB.Driver;

namespace HrApp.Api.Services;

// Serialize schedule changes and assignments in this single-instance application.
public sealed class StaffWriteAttribute : ActionFilterAttribute
{
    private static readonly SemaphoreSlim Gate = new(1,1);
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (HttpMethods.IsGet(context.HttpContext.Request.Method)) { await next(); return; }
        await Gate.WaitAsync(context.HttpContext.RequestAborted);
        try { await next(); }
        finally { Gate.Release(); }
    }
}

public record Division(string Id,string Name);
public record Job(string Id,string DepartmentId,string Name,decimal Salary,decimal Capacity);

public class Staffing(UserService users)
{
    public readonly IMongoCollection<Division> Departments = users.Db.GetCollection<Division>("departments");
    public readonly IMongoCollection<Job> Jobs = users.Db.GetCollection<Job>("jobs");
    public readonly IMongoCollection<Employee> People = users.Db.GetCollection<Employee>("employees");
    public readonly IMongoCollection<User> Accounts = users.Users;

    public static decimal Pay(decimal salary, decimal rate) => Math.Round(salary * rate,2,MidpointRounding.AwayFromZero);

    public async Task<decimal> Occupied(string jobId, string? except = null)
    {
        var rates = await People.Find(e => e.JobId == jobId && e.Id != except && e.Status != "Уволен")
            .Project(e => e.Rate).ToListAsync();
        return rates.Sum();
    }

    public async Task<string?> Assign(Employee e)
    {
        if (e.Rate <= 0 || e.Rate > 1 || decimal.Round(e.Rate,2) != e.Rate)
            return "Ставка сотрудника должна быть от 0,01 до 1.";
        if (e.JobId == "")
        {
            if (e.Rate != 1) return "Для неполной ставки выберите штатную позицию.";
            return null;
        }
        var job = await Jobs.Find(j => j.Id == e.JobId).FirstOrDefaultAsync();
        if (job == null) return "Позиция удалена. Обновите список.";
        var dept = await Departments.Find(d => d.Id == job.DepartmentId).FirstAsync();
        if (e.Status != "Уволен" && await Occupied(job.Id,e.Id) + e.Rate > job.Capacity)
            return "Недостаточно свободных ставок.";
        e.Department = dept.Name;
        e.Position = job.Name;
        e.Salary = Pay(job.Salary,e.Rate);
        return null;
    }

    public async Task Refresh(Job job, string department, string author)
    {
        var linked = await People.Find(e => e.JobId == job.Id && e.Status != "Уволен").ToListAsync();
        foreach (var e in linked)
        {
            var pay = Pay(job.Salary,e.Rate);
            if (e.Department == department && e.Position == job.Name && e.Salary == pay) continue;
            var change = new StaffChange(DateTime.UtcNow,author,
                $"Штатное расписание · {department} · {job.Name} · {pay} ₽");
            await People.UpdateOneAsync(x => x.Id == e.Id, Builders<Employee>.Update
                .Set(x => x.Department,department).Set(x => x.Position,job.Name)
                .Set(x => x.Salary,pay).Inc(x => x.Version,1).Push(x => x.History,change));
        }
    }
}

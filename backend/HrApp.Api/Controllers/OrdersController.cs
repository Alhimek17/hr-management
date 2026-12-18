using HrApp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Globalization;

namespace HrApp.Api.Controllers;

public record PersonnelOrder(string Id, string EmployeeId, string Number, string FullName, string Kind,
    string[] Lines, DateTime Created, string Author, bool Cancelled = false);

[ApiController, Authorize(Roles="HR"), Route("api/orders"), StaffWrite]
public class OrdersController(UserService users, EmployeeService employees) : ControllerBase
{
    private readonly IMongoCollection<PersonnelOrder> archive = users.Db.GetCollection<PersonnelOrder>("orders");
    public record RequestForm(string EmployeeId,string EventId,int Version,string Organization,string Basis);

    [HttpGet]
    public async Task<IActionResult> List() =>
        Ok(await archive.Find(_=>true).SortByDescending(x=>x.Created).ToListAsync());

    [HttpPost("preview")]
    public Task<IActionResult> Preview(RequestForm form) => Generate(form,false);

    [HttpPost]
    public Task<IActionResult> Issue(RequestForm form) => Generate(form,true);

    private static string Date(string iso) => DateOnly.ParseExact(iso,"yyyy-MM-dd",CultureInfo.InvariantCulture)
        .ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);

    private async Task<IActionResult> Generate(RequestForm f,bool save)
    {
        if (!ObjectId.TryParse(f.EmployeeId,out _) || f.Organization.Trim().Length is < 1 or > 120 ||
            f.Basis.Trim().Length is < 1 or > 200 || (f.Organization+f.Basis).Any(char.IsControl))
            return BadRequest("Укажите организацию и документ-основание.");
        var person = await employees.GetById(f.EmployeeId);
        if (person == null) return NotFound();
        if (person.Version != f.Version) return Conflict("Карточка изменилась. Выберите событие заново.");
        var ev = person.Events.FirstOrDefault(e=>e.Id==f.EventId);
        if (ev == null || ev.Cancelled || ev.Kind is not ("Приём" or "Перевод" or "Увольнение" or "Отпуск"))
            return BadRequest("Для этого события нельзя оформить приказ.");
        if (await archive.Find(x=>x.Id==ev.Id).AnyAsync()) return Conflict("Этот приказ уже есть в архиве.");
        var now = DateTime.UtcNow;
        var number = now.ToString("yyyy")+"-К-"+ev.Id[..10].ToUpperInvariant();
        var ru = CultureInfo.GetCultureInfo("ru-RU");
        var title = ev.Kind switch {
            "Приём"=>"О приёме на работу", "Перевод"=>"О переводе на другую работу",
            "Отпуск"=>"О предоставлении отпуска", _=>"О прекращении трудового договора"
        };
        var lines = new List<string> {f.Organization.Trim(), $"ПРИКАЗ № {number}",
            $"{now:dd.MM.yyyy}", title, $"Сотрудник — {person.FullName}", $"Табельный номер — {person.Number}"};
        var start = Date(ev.Start);
        switch (ev.Kind)
        {
            case "Приём": lines.Add($"Принять на работу с {start}."); break;
            case "Перевод":
                lines.Add($"Перевести с {start} на указанную ниже должность.");
                lines.Add("Прежнее назначение — "+ev.Previous); break;
            case "Увольнение":
                lines.Add($"Прекратить трудовой договор {start}.");
                lines.Add("Причина увольнения — "+ev.Note); break;
            case "Отпуск":
                int days = DateOnly.Parse(ev.End,CultureInfo.InvariantCulture).DayNumber -
                    DateOnly.Parse(ev.Start,CultureInfo.InvariantCulture).DayNumber + 1;
                lines.Add($"Предоставить отпуск с {start} по {Date(ev.End)} включительно.");
                lines.Add($"Продолжительность — {days} календ. дн."); break;
        }
        lines.Add("Подразделение — "+ev.Department);
        lines.Add("Должность — "+ev.Position);
        if (ev.Kind is "Приём" or "Перевод")
            lines.Add($"Ставка — {ev.Rate.ToString("0.##",ru)}. Оплата в месяц — {ev.Salary.ToString("N2",ru)} руб.");
        lines.Add("Основание — "+f.Basis.Trim());
        lines.Add("Руководитель       ______________________");
        lines.Add("С приказом ознакомлен(а)       ______________________");
        lines.Add("Дата ознакомления       ______________________");
        if (lines.Any(line=>line.Any(char.IsControl))) return BadRequest("Проверьте текст полей карточки.");
        var order = new PersonnelOrder(ev.Id,f.EmployeeId,number,person.FullName,ev.Kind,lines.ToArray(),
            now,User.Identity!.Name!);
        if (save)
        {
            try { await archive.InsertOneAsync(order); }
            catch (MongoWriteException ex) when (ex.WriteError.Code==11000) { return Conflict("Приказ уже создан."); }
        }
        return Ok(order);
    }

    [HttpGet("{id}/{format}")]
    public async Task<IActionResult> Download(string id,string format)
    {
        var order = await archive.Find(x=>x.Id==id).FirstOrDefaultAsync();
        if (order==null) return NotFound();
        if (order.Cancelled) return Conflict("Отпуск отменён.");
        Response.Headers.CacheControl = "no-store";
        if (format=="pdf") return File(OrderFiles.Pdf(order.Lines),"application/pdf",$"order-{id}.pdf");
        if (format=="docx") return File(OrderFiles.Docx(order.Lines),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",$"order-{id}.docx");
        return BadRequest();
    }
}

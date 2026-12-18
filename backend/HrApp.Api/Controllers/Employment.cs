using MongoDB.Driver;
using HrApp.Api.Models;
using HrApp.Api.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using System.Globalization;

namespace HrApp.Api.Controllers;

public partial class EmployeesController
{
    public record ActionForm(int Version, string Kind, string Start, string End = "",
        string Note = "", string JobId = "", decimal Rate = 1, string EventId = "");

    private static bool ValidDay(string date) => DateOnly.TryParseExact(date, "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    private static bool Before(string a,string b) => string.CompareOrdinal(a,b)<0;
    private static string Today => DateTime.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static string Assignment(Employee e) => $"{e.Department} · {e.Position} · {e.Rate} ст. · {e.Salary} ₽";

    private void Record(Employee e, string kind, string start, string end="", string note="", string previous="")
    {
        e.Events.Add(new WorkEvent(Guid.NewGuid().ToString("N"),kind,start,end,note,
            e.Department,e.Position,e.Rate,e.Salary,User.Identity!.Name!,previous));
    }

    private string? PrepareEmployment(Employee e,Employee? old)
    {
        // Only the dedicated endpoint can change existing personnel events.
        e.Events = old?.Events ?? [];
        if (e.Status != (old?.Status ?? "Работает")) return "Используйте кадровое событие для изменения статуса.";
        if (old != null && old.HireDate != e.HireDate) return "Оформите приём через кадровые события.";
        if (old != null && (old.HireDate != "" || old.Status == "Уволен") &&
            (old.JobId != e.JobId || old.Department != e.Department || old.Position != e.Position ||
             old.Rate != e.Rate || (old.Status == "Уволен" && old.Salary != e.Salary)))
            return "Для смены назначения оформите перевод.";
        if (old == null && e.HireDate != "")
        {
            if (Before(Today,e.HireDate)) return "Приём будущей датой недоступен.";
            Record(e,"Приём",e.HireDate);
        }
        return null;
    }

    [HttpPost("{id}/events")]
    public async Task<IActionResult> AddEvent(string id, ActionForm form)
    {
        if (!ObjectId.TryParse(id,out _)) return BadRequest();
        var e = await _service.GetById(id);
        if (e == null) return NotFound();
        if (e.Version != form.Version) return Conflict("Карточка изменилась. Откройте её заново.");
        if (e.Status == "Уволен") return BadRequest("Сотрудник уже уволен.");
        var start = form.Start;
        var note = form.Note.Trim();
        if (note.Length > 250) return BadRequest("Сократите текст до 250 символов.");
        if (form.Kind != "Отмена" && !ValidDay(start)) return BadRequest("Проверьте дату события.");
        if (form.Kind is not ("Приём" or "Отмена") && (e.HireDate == "" || Before(start,e.HireDate)))
            return BadRequest("Сначала оформите приём. Событие не может быть раньше приёма.");
        if (form.Kind is "Приём" or "Перевод" or "Увольнение")
        {
            if (Before(Today,start)) return BadRequest("Дата не может быть в будущем.");
            if (e.Events.Any(x => x.Kind == "Перевод" && Before(start,x.Start)))
                return BadRequest("Дата раньше последнего перевода.");
        }
        if (e.HireDate != "" && e.Events.Count == 0)
            Record(e,"Приём",e.HireDate,note:"По данным карточки на момент переноса");
        var periods = e.Events.Where(x => !x.Cancelled && x.End != "").ToList();
        switch (form.Kind)
        {
            case "Приём":
                if (e.HireDate != "") return BadRequest("Приём уже оформлен.");
                e.HireDate = start;
                if (StaffRules.Check(e) is string invalid) return BadRequest(invalid);
                Record(e,form.Kind,start);
                break;
            case "Перевод":
                if (form.JobId == "" || (e.JobId == form.JobId && e.Rate == form.Rate))
                    return BadRequest("Выберите новую позицию или ставку.");
                var previous = Assignment(e);
                e.JobId = form.JobId;
                e.Rate = form.Rate;
                if (await staffing.Assign(e) is string issue) return BadRequest(issue);
                Record(e,form.Kind,start,previous:previous);
                break;
            case "Увольнение":
                if (note == "") return BadRequest("Укажите основание увольнения.");
                if (periods.Any(x => Before(start,x.End))) return BadRequest("После даты увольнения есть дни отсутствия.");
                e.Status = "Уволен";
                Record(e,form.Kind,start,note:note);
                break;
            case "Отпуск":
            case "Больничный":
                if (!ValidDay(form.End) || Before(form.End,start)) return BadRequest("Проверьте даты отсутствия.");
                if (periods.Any(x => !Before(x.End,start) && !Before(form.End,x.Start)))
                    return BadRequest("Периоды отсутствия пересекаются.");
                if (form.Kind == "Больничный" && (note == "" || Before(Today,start)))
                    return BadRequest("Укажите номер листка и дату начала не позднее сегодняшней.");
                if (form.Kind == "Больничный" && periods.Any(x=>x.Kind == form.Kind && x.Note == note))
                    return Conflict("Листок уже зарегистрирован.");
                Record(e,form.Kind,start,form.End,note);
                break;
            case "Отмена":
                int index = e.Events.FindIndex(x=>x.Id==form.EventId && x.Kind=="Отпуск" && !x.Cancelled && Before(Today,x.Start));
                if (index < 0) return BadRequest("Можно отменить только будущий отпуск.");
                e.Events[index] = e.Events[index] with { Cancelled=true };
                start = e.Events[index].Start;
                break;
            default: return BadRequest("Неизвестный вид события.");
        }
        e.History.Add(new StaffChange(DateTime.UtcNow,User.Identity!.Name!,form.Kind+" · "+start));
        e.Version++;
        if (form.Kind == "Перевод" && e.IsManager() &&
            !await accounts.Users.Find(u => u.EmployeeId == id && u.Role == "Manager").AnyAsync())
            return BadRequest("Назначение нового руководителя доступно при создании карточки с паролем.");
        if (!await _service.Update(e,form.Version)) return Conflict("Обновите карточку.");
        if (form.Kind is "Перевод" or "Увольнение")
            await accounts.Users.UpdateOneAsync(u => u.EmployeeId == id && u.Role == "Manager",
                Builders<User>.Update.Set(u => u.Department, e.Department)
                    .Set(u => u.Role, e.IsManager() && e.Status != "Уволен" ? "Manager" : "Employee")
                    .Set(u => u.Stamp, Guid.NewGuid().ToString()));
        if (form.Kind == "Отмена")
            await accounts.Db.GetCollection<PersonnelOrder>("orders").UpdateOneAsync(x=>x.Id==form.EventId,
                Builders<PersonnelOrder>.Update.Set(x=>x.Cancelled,true));
        return Ok(e);
    }
}

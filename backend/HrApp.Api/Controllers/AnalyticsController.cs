using HrApp.Api.Models;
using HrApp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace HrApp.Api.Controllers;

[ApiController, Authorize(Roles="HR"), Route("api/analytics")]
public class AnalyticsController(Staffing db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Report(DateOnly from,DateOnly to,string format="json")
    {
        Response.Headers.CacheControl="no-store";
        if(from==default || from>to || to>DateOnly.FromDateTime(DateTime.UtcNow) ||
            to.DayNumber-from.DayNumber>=3660 || format is not ("json" or "pdf" or "xlsx"))
            return BadRequest("Выберите до 3660 календарных дней без будущих дат.");
        var people=await db.People.Find(_=>true).Project<Employee>(Builders<Employee>.Projection
            .Exclude(x=>x.Passport).Exclude(x=>x.Snils).Exclude(x=>x.Inn).Exclude(x=>x.Phone)
            .Exclude(x=>x.History).Exclude(x=>x.Email)).ToListAsync();
        var report=Analytics.Build(people,from,to);
        var name=$"hr-{from:yyyyMMdd}-{to:yyyyMMdd}";
        if(format=="pdf") return File(OrderFiles.Pdf(Analytics.Lines(report)),"application/pdf",name+".pdf");
        if(format=="xlsx") return File(Analytics.Excel(report),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",name+".xlsx");
        return Ok(report);
    }
}

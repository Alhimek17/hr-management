using HrApp.Api.Models;
using HrApp.Api.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HrApp.Api.Controllers;

public partial class EmployeesController
{
    public record Selection(string[] Ids,string[] Fields);
    public record ProblemRow(int Row,string Message);

    [HttpGet("fields")]
    public IActionResult Fields() => Ok(StaffFiles.Fields);

    private IActionResult DownloadSheet(string format,string[] fields,IEnumerable<Employee> people,string name)
    {
        if (format is not ("csv" or "xlsx")) return BadRequest();
        Response.Headers.CacheControl="no-store";
        return File(StaffFiles.Write(format,fields,people),format=="csv" ? "text/csv; charset=utf-8" :
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",name+"."+format);
    }

    [HttpGet("template/{format}")]
    public IActionResult Template(string format) => DownloadSheet(format,StaffFiles.Fields[..12],[],"template");

    [HttpPost("export/{format}")]
    public async Task<IActionResult> Export(string format,Selection request)
    {
        if(request.Ids.Length is 0 or > StaffFiles.Limit || request.Ids.Any(id=>!ObjectId.TryParse(id,out _)) ||
           request.Fields.Length==0 || request.Fields.Except(StaffFiles.Fields).Any() ||
           request.Fields.Distinct().Count()!=request.Fields.Length) return BadRequest();
        var people=await staffing.People.Find(e=>request.Ids.Contains(e.Id!))
            .Project<Employee>(Builders<Employee>.Projection.Exclude(e=>e.Events).Exclude(e=>e.History)).ToListAsync();
        if(people.Count!=request.Ids.Length) return Conflict("Обновите список сотрудников.");
        var map=people.ToDictionary(e=>e.Id!);
        return DownloadSheet(format,request.Fields,request.Ids.Select(id=>map[id]),"employees");
    }

    [HttpPost("import"), RequestSizeLimit(6_000_000)]
    public async Task<IActionResult> Import(IFormFile file,[FromQuery] bool commit=false)
    {
        var ext=Path.GetExtension(file.FileName).ToLowerInvariant();
        if(ext is not (".csv" or ".xlsx") || file.Length is 0 or > 5_000_000)
            return BadRequest("Выберите непустой CSV или XLSX до 5 МБ.");
        List<StaffFiles.Row> rows;
        try
        {
            using var stream=file.OpenReadStream();
            rows=StaffFiles.Read(stream,ext==".xlsx");
        }
        catch(InvalidDataException ex) { return BadRequest(ex.Message); }
        catch(Exception ex) when (ex is not OutOfMemoryException)
        {
            return BadRequest("Не удалось прочитать файл. Используйте шаблон XLSX или CSV в UTF-8.");
        }
        var errors=new List<ProblemRow>();
        var numberIndex=Array.IndexOf(rows[0].Cells,"Табельный номер");
        var numbers=rows.Skip(1).Select(r=>r.Cells.ElementAtOrDefault(numberIndex) ?? "").Where(s=>s.Length<=8).Distinct().ToArray();
        var known=(await staffing.People.Find(e=>numbers.Contains(e.Number)).Project(e=>e.Number).ToListAsync()).ToHashSet();
        int valid=0,added=0;
        foreach(var row in rows.Skip(1))
        {
            var e=new Employee();
            var issue=StaffFiles.Map(rows[0].Cells,row,e) ?? PrepareEmployment(e,null);
            if(issue==null && !known.Add(e.Number)) issue="Табельный номер уже есть в базе или в файле.";
            if(issue!=null) { errors.Add(new(row.Number,issue)); continue; }
            if(commit)
            {
                e.Version=1;
                e.History.Add(new StaffChange(DateTime.UtcNow,User.Identity!.Name!,"Импорт "+ext));
                try { await _service.Create(e); added++; }
                catch(MongoWriteException ex) when (ex.WriteError.Code==11000)
                {
                    errors.Add(new(row.Number,"Табельный номер уже занят.")); continue;
                }
            }
            valid++;
        }
        return Ok(new {total=rows.Count-1,valid,added,errors});
    }
}

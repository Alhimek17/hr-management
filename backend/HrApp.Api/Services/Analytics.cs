using HrApp.Api.Models;
using System.Globalization;
using ClosedXML.Excel;

namespace HrApp.Api.Services;

public record Flow(string Month,int Hired,int Left);
public record Segment(string Name,int Count);
public record Breakdown(string Title,Segment[] Items);
public record Candidate(string Name,string Department,string Position);
public record Metrics(DateOnly From, DateOnly To, decimal Average, decimal? Turnover, int Active,
    int Hired,int Left,int Excluded,Flow[] Trend,Breakdown[] Groups,Candidate[] Reserve);

public static class Analytics
{
    static DateOnly? Day(string? s) => DateOnly.TryParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var d) ? d : null;

    static string Age(Employee e,DateOnly end)
    {
        if (Day(e.BirthDate) is not DateOnly birth || birth>end) return "Не указан";
        int years=end.Year-birth.Year;
        if (birth.AddYears(years)>end) years--;
        return years switch { <25=>"До 25", <35=>"25–34", <45=>"35–44", <55=>"45–54", _=>"55+" };
    }

    public static Metrics Build(IEnumerable<Employee> people, DateOnly from, DateOnly to)
    {
        int months=(to.Year-from.Year)*12+to.Month-from.Month+1;
        var trend=Enumerable.Range(0,months).Select(i=>new Flow(from.AddMonths(i).ToString("MM.yyyy"),0,0)).ToArray();
        int Index(DateOnly d)=>(d.Year-from.Year)*12+d.Month-from.Month;
        long days=0;
        int excluded=0;
        var active=new List<(string Department,string Age,string Gender)>();
        var candidates=new List<Candidate>();
        foreach(var e in people)
        {
            if(e.Reserve && e.Status=="Работает") candidates.Add(new(e.FullName,e.Department,e.Position));
            var events=e.Events.Where(x=>!x.Cancelled).ToList();
            var exit=Day(events.LastOrDefault(x=>x.Kind=="Увольнение")?.Start);
            if(Day(e.HireDate) is not DateOnly hire || (e.Status=="Уволен" && exit==null) || exit<hire)
            {
                excluded++;
                continue;
            }
            if(hire>to || exit<from) continue;
            if(hire>=from)
            {
                int i=Index(hire);
                trend[i]=trend[i] with {Hired=trend[i].Hired+1};
            }
            int first=Math.Max(from.DayNumber,hire.DayNumber);
            int last=Math.Min(to.DayNumber,exit?.DayNumber ?? to.DayNumber);
            days+=last-first+1;
            if(exit is DateOnly left && left<=to)
            {
                int i=Index(left);
                trend[i]=trend[i] with {Left=trend[i].Left+1};
                continue;
            }
            var assignment=events.Where(x=>x.Kind is "Приём" or "Перевод")
                .OrderBy(x=>x.Start,StringComparer.Ordinal).ToList();
            string department=assignment.Any(x=>Day(x.Start)>to)
                ? assignment.LastOrDefault(x=>Day(x.Start)<=to)?.Department ?? "Не указан" : e.Department;
            active.Add((department,Age(e,to),e.Gender==""?"Не указан":e.Gender));
        }
        Breakdown Group(string label,IEnumerable<string> values) => new(label,
            values.GroupBy(x=>x).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key)
                .Select(g=>new Segment(g.Key,g.Count())).ToArray());
        var average=(decimal)days/(to.DayNumber-from.DayNumber+1);
        int exits=trend.Sum(x=>x.Left);
        return new(from,to,Math.Round(average,2),days==0?null:Math.Round(exits*100m/average,2),
            active.Count,trend.Sum(x=>x.Hired),exits,excluded,trend,
            [Group("Отделы",active.Select(x=>x.Department)),Group("Возраст",active.Select(x=>x.Age)),
             Group("Пол",active.Select(x=>x.Gender))],candidates.OrderBy(c=>c.Name).ToArray());
    }

    public static string[] Lines(Metrics m)
    {
        var lines=new List<string>{"HR Management","Отчёт по персоналу",$"{m.From:dd.MM.yyyy} — {m.To:dd.MM.yyyy}",
            "Показатели периода",$"Среднесписочная численность — {m.Average}",
            $"Текучесть — {(m.Turnover is decimal t ? t+" %" : "нет данных")}",
            $"Принято — {m.Hired}    Уволено — {m.Left}    На конец периода — {m.Active}",
            $"Исключено карточек без корректных дат — {m.Excluded}",
            "Человеко-дни разделены на календарные дни. День увольнения включён.",
            "Текучесть учитывает все увольнения за период.","Динамика по месяцам"};
        lines.AddRange(m.Trend.Select(x=>$"{x.Month}     Принято — {x.Hired}     Уволено — {x.Left}"));
        foreach(var g in m.Groups)
        {
            lines.Add(g.Title+" на конец периода");
            lines.AddRange(g.Items.Select(x=>x.Name+" — "+x.Count));
        }
        lines.Add("Кадровый резерв на сегодня — "+m.Reserve.Length);
        lines.AddRange(m.Reserve.Select(x=>$"{x.Name} · {x.Department} · {x.Position}"));
        return lines.ToArray();
    }

    public static byte[] Excel(Metrics m)
    {
        using var book=new XLWorkbook();
        IXLWorksheet Sheet(string title,params string[] headers)
        {
            var s=book.AddWorksheet(title);
            for(int i=0;i<headers.Length;i++)
            {
                s.Cell(1,i+1).Value=headers[i];
                s.Column(i+1).Width=i==0?42:32;
            }
            var h=s.Range(1,1,1,headers.Length);
            h.Style.Fill.BackgroundColor=XLColor.FromHtml("#183B60");
            h.Style.Font.FontColor=XLColor.White;
            h.Style.Font.Bold=true;
            s.SheetView.FreezeRows(1);
            return s;
        }
        var summary=Sheet("Сводка","Показатель","Значение");
        void Add(int row,string label,XLCellValue value)
        {
            summary.Cell(row,1).Value=label;
            summary.Cell(row,2).Value=value;
        }
        Add(2,"Период",$"{m.From:dd.MM.yyyy} — {m.To:dd.MM.yyyy}");
        Add(3,"Среднесписочная численность",m.Average);
        if(m.Turnover is decimal t) Add(4,"Текучесть, %",t); else Add(4,"Текучесть, %","Нет данных");
        Add(5,"Принято",m.Hired); Add(6,"Уволено",m.Left); Add(7,"На конец периода",m.Active);
        Add(8,"Исключено из-за дат",m.Excluded); Add(9,"Кадровый резерв на сегодня",m.Reserve.Length);
        var flow=Sheet("Динамика","Месяц","Принято","Уволено");
        int row=2;
        foreach(var x in m.Trend)
        {
            flow.Cell(row,1).Value=x.Month;
            flow.Cell(row,2).Value=x.Hired;
            flow.Cell(row++,3).Value=x.Left;
        }
        var groups=Sheet("Структура","Группа","Категория","Человек");
        row=2;
        foreach(var g in m.Groups)
        foreach(var x in g.Items)
        {
            groups.Cell(row,1).Value=g.Title;
            groups.Cell(row,2).Value=x.Name;
            groups.Cell(row++,3).Value=x.Count;
        }
        var reserve=Sheet("Резерв на сегодня","ФИО","Отдел","Должность");
        row=2;
        foreach(var c in m.Reserve)
        {
            reserve.Cell(row,1).Value=c.Name;
            reserve.Cell(row,2).Value=c.Department;
            reserve.Cell(row++,3).Value=c.Position;
        }
        using var output=new MemoryStream();
        book.SaveAs(output);
        return output.ToArray();
    }
}

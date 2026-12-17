using ClosedXML.Excel;
using HrApp.Api.Models;
using Microsoft.VisualBasic.FileIO;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace HrApp.Api.Services;

public static class StaffFiles
{
    public static readonly string[] Fields = ["Табельный номер","ФИО","Отдел","Должность","Оклад",
        "Email","Телефон","Дата рождения","Дата приёма","Паспорт","СНИЛС","ИНН","Статус","Ставка"];
    public record Row(int Number,string[] Cells,string? Problem=null);
    public const int Limit=1000;
    private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;

    public static byte[] Write(string format,string[] fields,IEnumerable<Employee> people)
    {
        IEnumerable<string[]> Rows()
        {
            yield return fields;
            foreach (var e in people)
            {
                string[] data=[e.Number,e.FullName,e.Department,e.Position,e.Salary.ToString(Inv),
                    e.Email,e.Phone,e.BirthDate,e.HireDate,e.Passport,e.Snils,e.Inn,e.Status,e.Rate.ToString(Inv)];
                yield return fields.Select(f=>data[Array.IndexOf(Fields,f)]).ToArray();
            }
        }
        if (format=="csv")
        {
            static string Quote(string value)
            {
                if (value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') value="'"+value;
                return "\""+value.Replace("\"","\"\"")+"\"";
            }
            return Encoding.UTF8.GetBytes("\uFEFF"+string.Join("\r\n",Rows().Select(r=>string.Join(";",r.Select(Quote))))+"\r\n");
        }
        using var book=new XLWorkbook();
        var sheet=book.AddWorksheet("Сотрудники");
        int row=0;
        foreach (var values in Rows())
        {
            row++;
            for(int i=0;i<fields.Length;i++)
            {
                var cell=sheet.Cell(row,i+1);
                if (row>1 && fields[i] is "Оклад" or "Ставка") cell.Value=double.Parse(values[i],Inv);
                else cell.Value=values[i];
            }
        }
        for(int i=0;i<fields.Length;i++)
        {
            var col=sheet.Column(i+1);
            col.Width=fields[i] is "ФИО" or "Email" or "Должность" ? 34 : 23;
            col.Style.NumberFormat.Format=fields[i] is "Оклад" or "Ставка" ? "0.00" : "@";
        }
        var header=sheet.Range(1,1,1,fields.Length);
        header.Style.Font.Bold=true;
        header.Style.Font.FontColor=XLColor.White;
        header.Style.Fill.BackgroundColor=XLColor.FromHtml("#183B60");
        sheet.Row(1).Height=24;
        sheet.SheetView.FreezeRows(1);
        using var output=new MemoryStream();
        book.SaveAs(output);
        return output.ToArray();
    }

    public static List<Row> Read(Stream stream,bool excel)
    {
        var rows=excel ? Excel(stream) : Csv(stream);
        if (rows.Count<2) throw new InvalidDataException("Нет данных. Заполните строки под заголовками.");
        var h=rows[0];
        if (h.Problem!=null || h.Cells.Distinct().Count()!=h.Cells.Length ||
            h.Cells.Except(Fields).Any() || Fields.Take(5).Except(h.Cells).Any())
            throw new InvalidDataException("Проверьте заголовки по шаблону. Первые пять полей обязательны.");
        return rows;
    }

    private static List<Row> Csv(Stream stream)
    {
        using var reader=new StreamReader(stream,new UTF8Encoding(false,true));
        var text=reader.ReadToEnd();
        var first=text.Split('\n',2)[0];
        using var csv=new TextFieldParser(new StringReader(text));
        csv.SetDelimiters(first.Contains(';') ? ";" : ",");
        var rows=new List<Row>();
        while(!csv.EndOfData)
        {
            if(rows.Count>Limit) throw new InvalidDataException("Допустимо до 1000 строк.");
            int line=(int)csv.LineNumber;
            try
            {
                var cells=csv.ReadFields()!;
                for(int i=0;i<cells.Length;i++)
                {
                    var v=cells[i].Trim();
                    cells[i]=v.Length>1 && v[0]==39 && "=+-@".Contains(v[1]) ? v[1..] : v;
                }
                rows.Add(new(line,cells));
            }
            catch(MalformedLineException) { rows.Add(new(line,[],"Ошибка кавычек CSV.")); }
        }
        return rows;
    }

    private static List<Row> Excel(Stream stream)
    {
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read,true))
        {
            if(zip.Entries.Count>500 || zip.Entries.Sum(x=>x.Length)>20_000_000)
                throw new InvalidDataException("Слишком большая книга.");
        }
        stream.Position=0;
        using var book=new XLWorkbook(stream);
        var sheet=book.Worksheet(1);
        var last=sheet.LastRowUsed()?.RowNumber() ?? 0;
        int width=sheet.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
        if(last>Limit+1 || width<1 || width>Fields.Length)
            throw new InvalidDataException("Проверьте первую строку и ограничение в 1000 записей.");
        var rows=new List<Row>();
        for(int i=1;i<=last;i++)
        {
            string? problem=sheet.Row(i).LastCellUsed()?.Address.ColumnNumber>width ? "Лишние столбцы." : null;
            var cells=new string[width];
            for(int j=0;j<width;j++)
            {
                var cell=sheet.Cell(i,j+1);
                if(cell.HasFormula || cell.DataType==XLDataType.Error)
                {
                    problem="Замените формулы и ошибки значениями.";
                    cells[j]="";
                }
                else cells[j]=cell.DataType==XLDataType.DateTime ? cell.GetDateTime().ToString("yyyy-MM-dd",Inv)
                    : cell.Value.ToString(Inv).Trim();
            }
            if(problem!=null || cells.Any(v=>v!="")) rows.Add(new(i,cells,problem));
        }
        return rows;
    }

    public static string? Map(string[] fields,Row row,Employee e)
    {
        if(row.Problem!=null) return row.Problem;
        if(row.Cells.Length!=fields.Length) return "Число полей не совпадает с заголовком.";
        if(row.Cells.Any(s=>s.Length>254 || s.Any(char.IsControl))) return "Слишком длинное поле или перенос строки.";
        var values=fields.Zip(row.Cells).ToDictionary(p=>p.First,p=>p.Second);
        string Get(string key)=>values.GetValueOrDefault(key,"");
        string Day(string key)=>DateOnly.TryParseExact(Get(key),["yyyy-MM-dd","dd.MM.yyyy"],Inv,
            DateTimeStyles.None,out var date) ? date.ToString("yyyy-MM-dd",Inv) : Get(key);
        if(Get("Статус") is not ("" or "Работает")) return "Импортируются только работающие сотрудники.";
        if(!decimal.TryParse(Get("Оклад").Replace(',','.'),NumberStyles.AllowDecimalPoint,Inv,out var salary))
            return "Проверьте оклад.";
        if(Get("Ставка")!="" && (!decimal.TryParse(Get("Ставка").Replace(',','.'),NumberStyles.AllowDecimalPoint,Inv,out var rate) || rate!=1))
            return "Неполную ставку назначьте через штатное расписание.";
        e.Number=Get("Табельный номер");
        e.FullName=Get("ФИО");
        e.Department=Get("Отдел");
        e.Position=Get("Должность");
        e.Salary=salary;
        e.Email=Get("Email");
        e.Phone=Get("Телефон");
        e.Passport=Get("Паспорт");
        e.Snils=Get("СНИЛС");
        e.Inn=Get("ИНН");
        e.BirthDate=Day("Дата рождения");
        e.HireDate=Day("Дата приёма");
        return StaffRules.Check(e);
    }
}

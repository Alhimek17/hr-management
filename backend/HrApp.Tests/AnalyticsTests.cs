using HrApp.Api.Models;
using HrApp.Api.Services;
namespace HrApp.Tests;

public class AnalyticsTests
{
    static WorkEvent Event(string kind,string day,string dept="ИТ") =>
        new("id",kind,day,"","",dept,"Специалист",1,50000,"hr","");

    [Fact]
    public void LeapYearAndInclusiveDismissal()
    {
        var data=new Employee[]{
            new() { HireDate="2024-02-01",Rate=0.5m },
            new() { HireDate="2024-02-29",Status="Уволен",Events=[Event("Увольнение","2024-02-29")] },
            new() { HireDate="2024-03-01" }
        };
        var r=Analytics.Build(data,new(2024,2,1),new(2024,2,29));
        Assert.Equal(1.03m,r.Average);
        Assert.Equal(96.67m,r.Turnover);
        Assert.Equal(1,r.Active);
        Assert.Equal(new Flow("02.2024",2,1),r.Trend.Single());
    }

    [Fact]
    public void PreviousDepartmentAndAgeAtCutoff()
    {
        var e=new Employee { HireDate="2023-12-01",Department="Склад",BirthDate="1999-02-01",
            Gender="Женский",Reserve=true,Events=[Event("Приём","2023-12-01"),Event("Перевод","2024-02-02","Склад")] };
        var r=Analytics.Build([e],new(2023,12,31),new(2024,1,31));
        Assert.Equal(2,r.Trend.Length);
        Assert.Equal("ИТ",r.Groups[0].Items.Single().Name);
        Assert.Equal("До 25",r.Groups[1].Items.Single().Name);
        Assert.Equal("Женский",r.Groups[2].Items.Single().Name);
        Assert.Single(r.Reserve);
        Assert.Equal(0,r.Hired);
        var later=Analytics.Build([e],new(2024,2,1),new(2024,2,2));
        Assert.Equal("Склад",later.Groups[0].Items.Single().Name);
        Assert.Equal("25–34",later.Groups[1].Items.Single().Name);
    }

    [Fact]
    public void MissingDatesAndEmptyPeriod()
    {
        var r=Analytics.Build([new(),new(){HireDate="2021-01-01",Status="Уволен"}],new(2024,1,1),new(2024,1,1));
        Assert.Equal(2,r.Excluded);
        Assert.Null(r.Turnover);
        Assert.Equal(0,r.Average);
        Assert.All(r.Groups,g=>Assert.Empty(g.Items));
    }
}

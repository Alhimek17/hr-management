using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using HrApp.Api.Services;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using HrApp.Api.Models;

namespace HrApp.Tests;

public class LabHost : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        int port = int.Parse(Environment.GetEnvironmentVariable("LAB_MONGO_PORT") ?? "27017");
        builder.UseSetting("MongoDb:ConnectionString", $"mongodb://127.0.0.1:{port}/?serverSelectionTimeoutMS=4000");
        builder.UseSetting("MongoDb:DatabaseName", "lab7_" + Guid.NewGuid().ToString("N"));
    }
}

public class ApiTests(LabHost host) : IClassFixture<LabHost>, IDisposable
{
    readonly HttpClient client = host.CreateClient();
    readonly string username = "lab" + Guid.NewGuid().ToString("N") + "@example.test";
    const string Password = "sample-2026";
    const string Staff = "/api/Employees";
    record Session(string Token, string Role);
    public void Dispose() => client.Dispose();

    Task<HttpResponseMessage> Register(string? role) =>
        client.PostAsJsonAsync("/api/auth/register", new { username, password = Password, role });
    Task<HttpResponseMessage> Login(string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { username, password });

    async Task SignIn(string? role)
    {
        Assert.Equal(HttpStatusCode.OK, (await Register(null)).StatusCode);
        if (role != null) await host.Services.GetRequiredService<UserService>().Users.UpdateOneAsync(
            u => u.Username == username, Builders<User>.Update.Set(u => u.Role, role));
        var response = await Login(Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<Session>();
        Assert.NotNull(session);
        Assert.Equal(role ?? "Employee", session.Role);
        Assert.False(string.IsNullOrWhiteSpace(session.Token));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
    }

    [Fact]
    public async Task DuplicateRegistration()
    {
        Assert.Equal(HttpStatusCode.OK, (await Register(null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(null)).StatusCode);
    }

    [Fact]
    public async Task InvalidPassword()
    {
        Assert.Equal(HttpStatusCode.OK, (await Register(null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login("incorrect")).StatusCode);
    }

    [Fact]
    public async Task AnonymousAccess()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Staff)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task RestrictedRole(string? role)
    {
        await SignIn(role);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Staff)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Staff, new Employee())).StatusCode);
    }

    [Fact]
    public async Task EmployeeLifecycle()
    {
        await SignIn("HR");
        var person = new Employee { FullName = "Петров Пётр", Position = "Инженер",
                                    Department = "ИТ", Salary = 65000 };
        var created = await client.PostAsJsonAsync(Staff, person);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var item = await created.Content.ReadFromJsonAsync<Employee>();
        Assert.NotNull(item);
        Assert.False(string.IsNullOrEmpty(item.Id));
        string path = Staff + "/" + item.Id;
        Assert.EndsWith(path, created.Headers.Location?.ToString());
        var list = await client.GetFromJsonAsync<Employee[]>(Staff);
        Assert.Contains(list!, e => e.Id == item.Id && e.FullName == person.FullName);
        var saved = await client.GetFromJsonAsync<Employee>(path);
        Assert.NotNull(saved);
        Assert.Equal(person.Department, saved.Department);
        Assert.Equal(person.Position, saved.Position);
        Assert.Equal(person.Salary, saved.Salary);
        saved.Salary = 72000;
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(path, saved)).StatusCode);
        Assert.Equal(72000m, (await client.GetFromJsonAsync<Employee>(path))!.Salary);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("HR")]
    [InlineData("Manager")]
    public async Task RejectElevatedRegistration(string role) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(role)).StatusCode);

    [Fact]
    public async Task PasswordRevokesSession()
    {
        await SignIn(null);
        var change = await client.PutAsJsonAsync("/api/auth/password", new { current = Password, password = "Next-password" });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login("Next-password")).StatusCode);
    }

    [Fact]
    public async Task EmployeeCannotAssignRoles()
    {
        await SignIn(null);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/auth/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/auth/users/123",
            new { role = "Manager", department = "ИТ" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/auth/team")).StatusCode);
    }

    [Fact]
    public async Task TeamIsLimitedToDepartmentAndPublicFields()
    {
        await SignIn("Manager");
        var db = host.Services.GetRequiredService<UserService>();
        await db.Users.UpdateOneAsync(u => u.Username == username,
            Builders<User>.Update.Set(u => u.Department, username));
        var people = db.Db.GetCollection<Employee>("employees");
        await people.InsertManyAsync(new[] {
            new Employee { FullName = "Visible", Department = username, Salary = 50000 },
            new Employee { FullName = "Hidden", Department = "Other" }
        });
        var json = await client.GetStringAsync("/api/auth/team");
        Assert.Contains("Visible", json);
        Assert.DoesNotContain("Hidden", json);
        Assert.DoesNotContain("salary", json);
    }

    [Fact]
    public async Task InvalidProfilePhoneIsRejected()
    {
        await SignIn(null);
        var response = await client.PutAsJsonAsync("/api/auth/me", new { fullName = "Иван", phone = "abc" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CardHistoryAndConflicts()
    {
        await SignIn("HR");
        var data = new Employee { FullName = "Иван Орлов", Position = "Инженер", Department = "КБ",
            Number = "987654", Passport = "1234567890", Inn = "123456789012", Snils = "12345678901" };
        var created = await client.PostAsJsonAsync(Staff, data);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Staff,data)).StatusCode);
        var item = (await created.Content.ReadFromJsonAsync<Employee>())!;
        var path = Staff + "/" + item.Id;
        Assert.DoesNotContain(data.Passport, await client.GetStringAsync(Staff));
        item.Email = "mail@example.test";
        item.History.Clear();
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(path,item)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path,item)).StatusCode);
        var saved = (await client.GetFromJsonAsync<Employee>(path))!;
        Assert.Equal(2, saved.History.Count);
        Assert.Equal("Email", saved.History.Last().Fields);
        Assert.Equal(username, saved.History.Last().Author);
        Assert.Equal(data.Passport, saved.Passport);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync(path+"?version=1")).StatusCode);
    }

    [Theory]
    [InlineData("Passport","1234")]
    [InlineData("Snils","1234567890a")]
    [InlineData("Inn","1111")]
    [InlineData("Email","abc")]
    [InlineData("Phone","abc")]
    [InlineData("HireDate","2025-02-29")]
    [InlineData("Number","0001")]
    public async Task InvalidCard(string field,string value)
    {
        await SignIn("HR");
        var person = new Employee { FullName = "Иван Орлов", Position = "Инженер", Department = "КБ" };
        typeof(Employee).GetProperty(field)!.SetValue(person,value);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Staff,person)).StatusCode);
    }

    const string Schedule = "/api/staffing";

    [Theory]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task ScheduleIsPrivate(string role)
    {
        await SignIn(role);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(Schedule)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync(Schedule+"/departments",new {name="КБ"})).StatusCode);
    }

    [Fact]
    public async Task ScheduleLifecycle()
    {
        await SignIn("HR");
        var departments = Schedule+"/departments";
        var jobs = Schedule+"/jobs";
        var dept = (await (await client.PostAsJsonAsync(departments,new {name="Архив"}))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Division>())!;
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(departments,new {name=" архив "})).StatusCode);
        var form = new {departmentId=dept.Id,name="Архивист",salary=51000,capacity=0.5m};
        var job = (await (await client.PostAsJsonAsync(jobs,form)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Job>())!;
        var pos = jobs+"/"+job.Id;
        var unit = departments+"/"+dept.Id;
        Assert.Equal(HttpStatusCode.Conflict,(await client.DeleteAsync(unit)).StatusCode);
        var data = new Employee { FullName="Павел Орлов",JobId=job.Id,Rate=0.5m, Salary=99 };
        var created = (await (await client.PostAsJsonAsync(Staff,data)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<Employee>())!;
        Assert.Equal(25500m,created.Salary);
        Assert.Equal("Архив",created.Department);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync(Staff,data)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await client.DeleteAsync(pos)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await client.PutAsJsonAsync(pos,form with {capacity=0.25m})).StatusCode);
        (await client.PutAsJsonAsync(unit,new {name="Архивный отдел"})).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(pos,form with {salary=60000,name="Эксперт"})).EnsureSuccessStatusCode();
        var path = Staff+"/"+created.Id;
        var saved = (await client.GetFromJsonAsync<Employee>(path))!;
        Assert.Equal(30000m,saved.Salary);
        Assert.Equal("Эксперт",saved.Position);
        Assert.Equal("Архивный отдел",saved.Department);
        Assert.Equal(3,saved.History.Count);
        saved.Status="Уволен";
        (await client.PutAsJsonAsync(path,saved)).EnsureSuccessStatusCode();
        var next = (await (await client.PostAsJsonAsync(Staff,data)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<Employee>())!;
        (await client.DeleteAsync(Staff+"/"+next.Id)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(pos)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(unit)).EnsureSuccessStatusCode();
    }
}

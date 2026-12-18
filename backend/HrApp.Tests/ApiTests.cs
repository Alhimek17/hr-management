using HrApp.Api.Controllers;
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
    public async Task ManagerCardAndTeam()
    {
        await SignIn("HR");
        var email = "mgr" + username;
        var department = Guid.NewGuid().ToString("N");
        var credentials = new { username = email, password = Password };
        (await client.PostAsJsonAsync(Schedule + "/departments", new { name = department })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(Staff,new { fullName = "Ирина Орлова", position = "Инженер", department })).EnsureSuccessStatusCode();
        var before = (await client.GetFromJsonAsync<Employee[]>(Staff))!.Length;
        var boss = new { email, department, fullName = "Антон Иванов", position = "Руководитель", managerPassword = Password };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Staff,
            new { email,department,fullName = "Антон Иванов",position = "Руководитель" })).StatusCode);
        var created = await client.PostAsJsonAsync(Staff,boss);
        created.EnsureSuccessStatusCode();
        Assert.DoesNotContain(Password, await created.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(Staff,boss)).StatusCode);
        var after = (await client.GetFromJsonAsync<Employee[]>(Staff))!;
        Assert.Equal(before + 1, after.Length);
        Assert.Equal("Антон Иванов", Assert.Single(after, e => e.Email == email).FullName);
        var hrToken = client.DefaultRequestHeaders.Authorization;
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        var session = await login.Content.ReadFromJsonAsync<Session>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
        var team = await client.GetFromJsonAsync<Employee[]>("/api/auth/team");
        Assert.Equal("Ирина Орлова", Assert.Single(team!).FullName);
        var managerToken = client.DefaultRequestHeaders.Authorization;
        client.DefaultRequestHeaders.Authorization = hrToken;
        var card = (await created.Content.ReadFromJsonAsync<Employee>())!;
        (await client.PostAsJsonAsync(Staff + "/" + card.Id + "/events",
            new { version = card.Version, kind = "Увольнение", start = card.HireDate, note = "Заявление" })).EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = managerToken;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/team")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", credentials)).StatusCode);
    }

    [Fact]
    public async Task OnlyHrCanLinkAUniqueCard()
    {
        await SignIn("HR");
        var hr = client.DefaultRequestHeaders.Authorization;
        var db = host.Services.GetRequiredService<UserService>();
        var email = "request" + username;
        var credentials = new { username = email, password = Password };
        (await client.PostAsJsonAsync("/api/auth/register",credentials)).EnsureSuccessStatusCode();
        var user = (await db.GetByUsername(email))!;
        var endpoint = Staff + "/requests/" + user.Id;
        var people = db.Db.GetCollection<Employee>("employees");
        var person = new Employee { FullName = "Анна", Email = email, Passport = "1234567890" };
        await people.InsertOneAsync(person);
        var link = new { employeeId=person.Id,version=0,identityChecked=true };
        await db.Users.UpdateOneAsync(u => u.Id == user.Id, Builders<User>.Update.Set(u => u.EmailVerified,true));
        var login = await client.PostAsJsonAsync("/api/auth/login",credentials);
        var token = new AuthenticationHeaderValue("Bearer",(await login.Content.ReadFromJsonAsync<Session>())!.Token);
        client.DefaultRequestHeaders.Authorization = token;
        Assert.DoesNotContain(person.Passport, await client.GetStringAsync("/api/auth/me"));
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(Staff+"/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync(endpoint+"/link",link)).StatusCode);
        client.DefaultRequestHeaders.Authorization = hr;
        var duplicate = new Employee { FullName = "Другая запись", Email = email };
        await people.InsertOneAsync(duplicate);
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(endpoint+"/link",link)).StatusCode);
        await people.DeleteOneAsync(e => e.Id == duplicate.Id);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync(endpoint+"/link",new {employeeId=person.Id,version=0})).StatusCode);
        (await client.PostAsJsonAsync(endpoint+"/link",link)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(endpoint+"/reject",new {})).StatusCode);
        client.DefaultRequestHeaders.Authorization = token;
        Assert.Contains(person.Passport, await client.GetStringAsync("/api/auth/me"));
    }

    [Fact]
    public async Task ApproveManagerFromScheduledJob()
    {
        await SignIn("HR");
        var hr = client.DefaultRequestHeaders.Authorization;
        var email = "lead" + username;
        var login = new { username=email, password=Password };
        (await client.PostAsJsonAsync("/api/auth/register",login)).EnsureSuccessStatusCode();
        var db = host.Services.GetRequiredService<UserService>();
        var applicant = (await db.GetByUsername(email))!;
        var endpoint = Staff + "/requests/" + applicant.Id + "/hire";
        var dept = (await (await client.PostAsJsonAsync(Schedule+"/departments",new { name=username })).Content.ReadFromJsonAsync<Division>())!;
        var job = (await (await client.PostAsJsonAsync(Schedule+"/jobs",new { departmentId=dept.Id,name="Руководитель",salary=90000,capacity=2 })).Content.ReadFromJsonAsync<Job>())!;
        var form = new { email,fullName="Лев Белов",jobId=job.Id,department="Другой отдел" };
        var first = (await (await client.PostAsJsonAsync("/api/auth/login",login)).Content.ReadFromJsonAsync<Session>())!;
        Assert.Equal("Employee",first.Role);
        var old = new AuthenticationHeaderValue("Bearer",first.Token);
        client.DefaultRequestHeaders.Authorization = old;
        Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync(endpoint,form)).StatusCode);
        client.DefaultRequestHeaders.Authorization = hr;
        (await client.PostAsJsonAsync(endpoint,form)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(endpoint,form)).StatusCode);
        var saved = (await db.GetByUsername(email))!;
        Assert.Equal(applicant.Id,saved.Id);
        Assert.Equal(applicant.PasswordHash,saved.PasswordHash);
        Assert.Equal(username,saved.Department);
        Assert.Equal("Manager",saved.Role);
        Assert.Equal(saved.EmployeeId,Assert.Single((await client.GetFromJsonAsync<Employee[]>(Staff))!,e=>e.Email==email).Id);
        client.DefaultRequestHeaders.Authorization = old;
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task RejectedRequestCannotCreateAnEmployee()
    {
        await SignIn("HR");
        var email = "reject" + username;
        (await client.PostAsJsonAsync("/api/auth/register",new { username=email,password=Password })).EnsureSuccessStatusCode();
        var db = host.Services.GetRequiredService<UserService>();
        var endpoint = Staff + "/requests/" + (await db.GetByUsername(email))!.Id;
        (await client.PostAsJsonAsync(endpoint+"/reject",new {})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(endpoint+"/hire",new { email })).StatusCode);
        Assert.DoesNotContain(email,await client.GetStringAsync(Staff+"/requests"));
        Assert.DoesNotContain(email,await client.GetStringAsync(Staff));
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
        Assert.False((await client.GetAsync("/api/auth/users")).IsSuccessStatusCode);
        Assert.False((await client.PutAsJsonAsync("/api/auth/users/123",
            new { role = "Manager", department = "ИТ" })).IsSuccessStatusCode);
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
        var data = new Employee { FullName="Павел Орлов",HireDate="2024-01-01",JobId=job.Id,Rate=0.5m, Salary=99 };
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
        (await client.PostAsJsonAsync(path+"/events", new {version=saved.Version,kind="Увольнение",start="2025-01-01",note="По заявлению"})).EnsureSuccessStatusCode();
        var next = (await (await client.PostAsJsonAsync(Staff,data)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<Employee>())!;
        (await client.DeleteAsync(Staff+"/"+next.Id)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(pos)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(unit)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task EmploymentTimeline()
    {
        await SignIn("HR");
        var person = new Employee { FullName="Иван Петров",Department="Цех",Position="Мастер",Salary=41000 };
        var e = (await (await client.PostAsJsonAsync(Staff,person)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<Employee>())!;
        var endpoint = Staff+"/"+e.Id+"/events";
        Task<HttpResponseMessage> Add(string kind,string start,string end="",string note="",string eventId="") =>
            client.PostAsJsonAsync(endpoint,new {version=e.Version,kind,start,end,note,eventId});
        async Task<Employee> Read(Task<HttpResponseMessage> task) =>
            (await (await task).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Employee>())!;
        Assert.Equal(HttpStatusCode.BadRequest,(await Add("Отпуск","2024-01-01","2024-01-04")).StatusCode);
        e = await Read(Add("Приём","2024-01-01"));
        Assert.Equal(HttpStatusCode.BadRequest,(await Add("Приём","2024-01-02")).StatusCode);
        e = await Read(Add("Отпуск","2024-02-28","2024-03-01"));
        Assert.Equal(HttpStatusCode.BadRequest,(await Add("Больничный","2024-03-01","2024-03-05","123")).StatusCode);
        e = await Read(Add("Больничный","2024-03-02","2024-03-05","123"));
        Assert.Equal(HttpStatusCode.Conflict,(await Add("Больничный","2024-04-02","2024-04-05","123")).StatusCode);
        e = await Read(Add("Отпуск","2099-01-01","2099-01-10"));
        Assert.Equal(HttpStatusCode.BadRequest,(await Add("Увольнение","2025-01-01",note:"Заявление")).StatusCode);
        e = await Read(Add("Отмена","",eventId:e.Events.Last().Id));
        Assert.True(e.Events.Last().Cancelled);
        Assert.Equal(HttpStatusCode.BadRequest,(await Add("Увольнение","2025-01-01")).StatusCode);
        e = await Read(Add("Увольнение","2025-01-01",note:"Заявление"));
        Assert.Equal("Уволен",e.Status);
        Assert.Equal("Заявление",e.Events.Last().Note);
        Assert.Equal(HttpStatusCode.BadRequest,(await Add("Отпуск","2025-01-02","2025-01-05")).StatusCode);
    }

    [Fact]
    public async Task TransferPreservesAssignment()
    {
        await SignIn("HR");
        var db = host.Services.GetRequiredService<Staffing>();
        var division = new Division("test-dept","Сервис");
        await db.Departments.InsertOneAsync(division);
        await db.Jobs.InsertOneAsync(new Job("test-job",division.Id,"Техник",60000,1));
        var data = new Employee { FullName="Пётр Смирнов",Department="Цех",Position="Мастер",HireDate="2024-01-01" };
        var e = (await (await client.PostAsJsonAsync(Staff,data)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Employee>())!;
        var path = Staff+"/"+e.Id+"/events";
        e.Position="Начальник";
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PutAsJsonAsync(Staff+"/"+e.Id,e)).StatusCode);
        var form = new {version=e.Version,kind="Перевод",start="2024-03-01",jobId="test-job",rate=0.5m};
        var saved = (await (await client.PostAsJsonAsync(path,form)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Employee>())!;
        Assert.Equal(30000m,saved.Salary);
        Assert.Equal("Сервис",saved.Department);
        Assert.Contains("Мастер",saved.Events.Last().Previous);
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(path,form)).StatusCode);
        saved.Events.Clear();
        saved.Phone="+79001234567";
        (await client.PutAsJsonAsync(Staff+"/"+e.Id,saved)).EnsureSuccessStatusCode();
        Assert.Equal(2,(await client.GetFromJsonAsync<Employee>(Staff+"/"+e.Id))!.Events.Count);
    }

    [Theory]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task RestrictedPersonnelEvents(string role)
    {
        await SignIn(role);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync(Staff+"/123/events",
            new {version=1,kind="Приём",start="2024-01-01"})).StatusCode);
    }

    [Theory]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task PrivateArchive(string role)
    {
        await SignIn(role);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("/api/orders/demo/pdf")).StatusCode);
    }

    [Theory]
    [InlineData("Приём","Принять на работу")]
    [InlineData("Увольнение","Причина увольнения")]
    [InlineData("Отпуск","3 календ. дн.")]
    [InlineData("Перевод","Прежнее назначение")]
    public async Task OrderSnapshot(string kind,string expected)
    {
        await SignIn("HR");
        var db=host.Services.GetRequiredService<EmployeeService>();
        var id=Guid.NewGuid().ToString("N");
        var person=new Employee {FullName="Ольга Синицына",Number="123456",Events=[
            new WorkEvent(id,kind,"2024-02-28",kind=="Отпуск"?"2024-03-01":"","Заявление","Склад",
                "Мастер",1,50000,username,"Младший мастер")]};
        await db.Create(person);
        var form=new { employeeId=person.Id,eventId=id,version=0,organization="ООО А & Б",basis="Документ № 7" };
        const string url="/api/orders";
        (await client.PostAsJsonAsync(url+"/preview",form)).EnsureSuccessStatusCode();
        Assert.DoesNotContain((await client.GetFromJsonAsync<PersonnelOrder[]>(url))!,o=>o.Id==id);
        var order=(await (await client.PostAsJsonAsync(url,form)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<PersonnelOrder>())!;
        Assert.Contains(order.Lines,l=>l.Contains(expected));
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(url,form)).StatusCode);
        await db.Delete(person.Id!,null);
        var saved=(await client.GetFromJsonAsync<PersonnelOrder[]>(url))!.Single(o=>o.Id==id);
        Assert.Equal(order.Lines,saved.Lines);
        var pdf=await client.GetByteArrayAsync(url+"/"+id+"/pdf");
        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));
        using var zip=new System.IO.Compression.ZipArchive(new MemoryStream(await client.GetByteArrayAsync(url+"/"+id+"/docx")));
        using var file=zip.GetEntry("word/document.xml")!.Open();
        var xml=System.Xml.Linq.XDocument.Load(file);
        Assert.Contains("ООО А & Б",xml.Root!.Value);
        Assert.Contains(person.FullName,xml.Root.Value);
    }

    [Fact]
    public async Task CancelledVacationOrder()
    {
        await SignIn("HR");
        var e=(await (await client.PostAsJsonAsync(Staff,new Employee {FullName="Пётр Иванов",Department="Склад",
            Position="Мастер",HireDate="2023-02-01"})).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Employee>())!;
        var path=Staff+"/"+e.Id+"/events";
        var leave=(await (await client.PostAsJsonAsync(path,new {version=e.Version,kind="Отпуск",start="2099-01-10",end="2099-01-12"}))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Employee>())!;
        var id=leave.Events.Last().Id;
        var form=new { employeeId=e.Id,eventId=id,version=leave.Version,organization="Тест",basis="График" };
        (await client.PostAsJsonAsync("/api/orders",form)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(path,new {version=leave.Version,kind="Отмена",start="",eventId=id})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await client.GetAsync("/api/orders/"+id+"/pdf")).StatusCode);
    }

    private async Task<HttpResponseMessage> Upload(byte[] bytes,string ext,bool save)
    {
        using var form=new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes),"file","people."+ext);
        return await client.PostAsync(Staff+"/import?commit="+save,form);
    }

    private record ImportSummary(int Total,int Added,int Valid,EmployeesController.ProblemRow[] Errors);

    [Theory]
    [InlineData("csv","801001")]
    [InlineData("xlsx","801002")]
    public async Task StaffRoundTrip(string format,string number)
    {
        await SignIn("HR");
        var person=new Employee { Number=number, FullName="Павел Орлов", Department="Склад; Запад",
            Position="Мастер", Email="p@example.test", Salary=45000.50m, Passport="0123456789",
            Phone="+79001234567",HireDate="2024-01-10" };
        var file=StaffFiles.Write(format,StaffFiles.Fields[..12],[person,person, new Employee {Number="01"}]);
        var preview=(await (await Upload(file,format,false)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ImportSummary>())!;
        Assert.Equal(0,preview.Added);
        Assert.Equal(1,preview.Valid);
        Assert.Equal(3,preview.Total);
        Assert.Equal(3,preview.Errors[0].Row);
        var report=(await (await Upload(file,format,true)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ImportSummary>())!;
        Assert.Equal(1,report.Added);
        Assert.Equal(2,report.Errors.Length);
        var again=(await (await Upload(file,format,true)).Content.ReadFromJsonAsync<ImportSummary>())!;
        Assert.Equal(0,again.Added);
        var stored=await host.Services.GetRequiredService<Staffing>().People.Find(e=>e.Number==number).SingleAsync();
        Assert.Equal(person.Phone,stored.Phone);
        Assert.Equal(person.Passport,stored.Passport);
        Assert.Equal(person.Salary,stored.Salary);
        Assert.Equal("Приём",stored.Events.Single().Kind);
        var fields=StaffFiles.Fields[..5];
        var result=await client.PostAsJsonAsync(Staff+"/export/"+format,new {ids=new[]{stored.Id},fields});
        var rows=StaffFiles.Read(new MemoryStream(await result.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync()),format=="xlsx");
        Assert.Equal(2,rows.Count);
        Assert.Equal(fields,rows[0].Cells);
        Assert.Equal(person.Department,rows[1].Cells[2]);
        Assert.Equal(5,rows[1].Cells.Length);
    }

    [Theory]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task ExchangeRequiresHR(string role)
    {
        await SignIn(role);
        Assert.Equal(HttpStatusCode.Forbidden,(await Upload([1],"xlsx",true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync(Staff+"/export/csv",new {ids=new[]{"123"},fields=new[]{"ФИО"}})).StatusCode);
    }

    [Fact]
    public async Task RejectInvalidFilesAndFields()
    {
        await SignIn("HR");
        Assert.Equal(HttpStatusCode.BadRequest,(await Upload([1,2],"xlsx",true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await Upload("A,B\n1,2"u8.ToArray(),"csv",true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync(Staff+"/export/csv",
            new {ids=new[]{"123456789012345678901234"},fields=new[]{"History"}})).StatusCode);
    }

    [Theory]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task PrivateMetrics(string role)
    {
        await SignIn(role);
        foreach(var format in new[]{"json","pdf","xlsx"})
            Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("/api/analytics?from=2024-01-01&to=2024-02-01&format="+format)).StatusCode);
    }

    [Fact]
    public async Task AnalyticsValidation()
    {
        await SignIn("HR");
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync("/api/analytics?from=2024-02-01&to=2024-01-01")).StatusCode);
        var person=new Employee {FullName="Олег Орлов",Department="ИТ",Position="Инженер",Gender="Ошибка"};
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync(Staff,person)).StatusCode);
    }
}

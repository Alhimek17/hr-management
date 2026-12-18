using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace HrApp.Api.Models;

public class Employee
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }
    [BsonIgnore, System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ManagerPassword { private get; set; }
    public string TakePassword()
    {
        var value = ManagerPassword ?? "";
        ManagerPassword = null;
        return value;
    }
    public bool IsManager() => IsManagerTitle(Position);
    public static bool IsManagerTitle(string title) =>
        title.Trim().Equals("Руководитель", StringComparison.OrdinalIgnoreCase) ||
        title.Trim().Equals("Руководитель отдела", StringComparison.OrdinalIgnoreCase);
    public string FullName { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public decimal Salary { get; set; }
    public string JobId { get; set; } = "";
    public decimal Rate { get; set; } = 1;
    public string Number { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Passport { get; set; } = "";
    public string Snils { get; set; } = "";
    public string Inn { get; set; } = "";
    public string HireDate { get; set; } = "";
    public string BirthDate { get; set; } = "";
    public string Gender { get; set; } = "";
    public bool Reserve { get; set; }
    public string Status { get; set; } = "Работает";
    public int Version { get; set; }
    public List<WorkEvent> Events { get; set; } = [];
    public List<StaffChange> History { get; set; } = [];
}

public record StaffChange(DateTime At, string Author, string Fields);

public record WorkEvent(string Id, string Kind, string Start, string End, string Note,
    string Department, string Position, decimal Rate, decimal Salary, string Author,
    string Previous, bool Cancelled = false);

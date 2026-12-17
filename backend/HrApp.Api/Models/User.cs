using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace HrApp.Api.Models;

public class User
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Department { get; set; } = "";
    public string Stamp { get; set; } = "initial";
    public string? ResetHash { get; set; }
    public DateTime? ResetUntil { get; set; }
    public string Role { get; set; } = "Employee"; // HR, Manager, Employee
}
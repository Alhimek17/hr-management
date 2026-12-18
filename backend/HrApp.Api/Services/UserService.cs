using HrApp.Api.Models;
using MongoDB.Driver;

namespace HrApp.Api.Services;

public class UserService
{
    public IMongoCollection<User> Users { get; }
    public IMongoDatabase Db { get; }

    public UserService(IConfiguration config)
    {
        Db = new MongoClient(config["MongoDb:ConnectionString"]).GetDatabase(config["MongoDb:DatabaseName"]);
        Users = Db.GetCollection<User>("users");
        Users.Indexes.CreateOne(new CreateIndexModel<User>(
            Builders<User>.IndexKeys.Ascending(u => u.Username), new CreateIndexOptions { Unique = true }));
    }

    public async Task<User?> GetByUsername(string username) =>
        await Users.Find(u => u.Username == username).FirstOrDefaultAsync();

    public async Task<User?> ById(string id) =>
        await Users.Find(u => u.Id == id).FirstOrDefaultAsync();

    public async Task<bool> Active(User user)
    {
        if (user.EmployeeId == "") return true;
        var card = await Db.GetCollection<Employee>("employees").Find(e => e.Id == user.EmployeeId).FirstOrDefaultAsync();
        if (card == null || card.Status == "Уволен" || card.Email != user.Username) return false;
        return user.Role != "Manager" || (card.IsManager() && card.Department == user.Department);
    }

    public async Task Bootstrap(string email, string password)
    {
        email = email.Trim().ToLowerInvariant();
        if (!System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email ||
            password.Length < 10 || System.Text.Encoding.UTF8.GetByteCount(password) > 72)
            throw new InvalidOperationException("Set a valid Bootstrap email and a password of 10–72 bytes.");
        var existing = await GetByUsername(email);
        if (existing != null)
        {
            if (existing.Role != "HR") throw new InvalidOperationException("Bootstrap email already registered.");
            return;
        }
        await Users.InsertOneAsync(new User { Username = email, Role = "HR", FullName = "HR-менеджер",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password) });
    }
}

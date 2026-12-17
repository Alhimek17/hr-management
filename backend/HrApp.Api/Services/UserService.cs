using HrApp.Api.Models;
using MongoDB.Driver;

namespace HrApp.Api.Services;

public class UserService
{
    private readonly IMongoCollection<User> _users;

    public UserService(IConfiguration config)
    {
        var client = new MongoClient(config["MongoDb:ConnectionString"]);
        var db = client.GetDatabase(config["MongoDb:DatabaseName"]);
        _users = db.GetCollection<User>("users");
    }

    public async Task<User?> GetByUsername(string username) =>
        await _users.Find(u => u.Username == username).FirstOrDefaultAsync();

    public async Task Create(User user) => await _users.InsertOneAsync(user);
}
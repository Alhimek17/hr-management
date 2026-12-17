using HrApp.Api.Models;
using MongoDB.Driver;

namespace HrApp.Api.Services;

public class EmployeeService
{
    private readonly IMongoCollection<Employee> _employees;

    public EmployeeService(IConfiguration config)
    {
        var client = new MongoClient(config["MongoDb:ConnectionString"]);
        var db = client.GetDatabase(config["MongoDb:DatabaseName"]);
        _employees = db.GetCollection<Employee>("employees");
    }

    public async Task<List<Employee>> GetAll() => 
        await _employees.Find(_ => true).ToListAsync();
    public async Task<Employee?> GetById(string id) => 
        await _employees.Find(e => e.Id == id).FirstOrDefaultAsync();
    public async Task Create(Employee emp) => 
        await _employees.InsertOneAsync(emp);
    public async Task Update(string id, Employee emp) => 
        await _employees.ReplaceOneAsync(e => e.Id == id, emp);
    public async Task Delete(string id) => 
        await _employees.DeleteOneAsync(e => e.Id == id);
}
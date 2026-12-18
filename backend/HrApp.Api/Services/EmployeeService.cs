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
        _employees.Indexes.CreateOne(new CreateIndexModel<Employee>(Builders<Employee>.IndexKeys.Ascending(e => e.Number),
            new CreateIndexOptions<Employee> { Unique = true, PartialFilterExpression = Builders<Employee>.Filter.Gt(e => e.Number, "") }));
    }

    public async Task<List<Employee>> GetAll() =>
        await _employees.Find(_ => true).Project<Employee>(Builders<Employee>.Projection
            .Exclude(e => e.Passport).Exclude(e => e.Snils).Exclude(e => e.Inn)
            .Exclude(e => e.Events).Exclude(e => e.History).Exclude(e => e.BirthDate).Exclude(e => e.Phone)).ToListAsync();

    public async Task<Employee?> GetById(string id) =>
        await _employees.Find(e => e.Id == id).FirstOrDefaultAsync();

    public Task Create(Employee emp) => _employees.InsertOneAsync(emp);

    public async Task<bool> Update(Employee emp, int version)
    {
        var filter = Builders<Employee>.Filter;
        var current = filter.Eq(e => e.Version, version);
        if (version == 0) current |= filter.Exists(e => e.Version, false);
        return (await _employees.ReplaceOneAsync(filter.Eq(e => e.Id, emp.Id) & current, emp)).MatchedCount == 1;
    }

    public async Task<bool> Delete(string id, int? version)
    {
        var filter = Builders<Employee>.Filter.Eq(e => e.Id, id);
        if (version > 0) filter &= Builders<Employee>.Filter.Eq(e => e.Version, version.Value);
        if (version == 0) filter &= Builders<Employee>.Filter.Eq(e => e.Version,0) | Builders<Employee>.Filter.Exists(e => e.Version,false);
        return (await _employees.DeleteOneAsync(filter)).DeletedCount == 1;
    }
}

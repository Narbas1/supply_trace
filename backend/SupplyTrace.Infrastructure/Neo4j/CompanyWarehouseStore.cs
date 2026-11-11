using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed class CompanyWarehouseStore(IDriver driver, IOptions<Neo4jOptions> options)
{
    public Task<Dictionary<string, object>?> CreateCompanyAsync(
        string userId, string name, string email, string? registrationCode, string? phone, string? description)
    {
        return QueryAsync("""
            MATCH (u:User {id: $userId})
            CREATE (c:Company {id: $id, name: $name, email: $email,
                registrationCode: $registrationCode, phone: $phone, description: $description,
                createdAt: datetime($now), updatedAt: datetime($now)})
            CREATE (u)-[:MEMBER_OF {role: 'Owner', active: true}]->(c)
            RETURN c {.*, createdAt: toString(c.createdAt), updatedAt: toString(c.updatedAt)} AS item
            """, new { userId, id = Guid.NewGuid().ToString(), name, email, registrationCode, phone,
                description, now = DateTimeOffset.UtcNow.ToString("O") }, true);
    }

    public Task<Dictionary<string, object>?> GetCompanyAsync(Guid companyId) => QueryAsync("""
        MATCH (c:Company {id: $companyId})
        RETURN c {.*, createdAt: toString(c.createdAt), updatedAt: toString(c.updatedAt)} AS item
        """, new { companyId = companyId.ToString() }, false);

    public Task<Dictionary<string, object>?> CreateWarehouseAsync(
        Guid companyId, string name, string address) => QueryAsync("""
        MATCH (c:Company {id: $companyId})
        CREATE (c)-[:HAS_WAREHOUSE]->(w:Warehouse {
            id: $id, companyId: $companyId, name: $name, address: $address,
            status: 'Active', createdAt: datetime($now), updatedAt: datetime($now)})
        RETURN w {.*, createdAt: toString(w.createdAt), updatedAt: toString(w.updatedAt)} AS item
        """, new { companyId = companyId.ToString(), id = Guid.NewGuid().ToString(), name,
            address, now = DateTimeOffset.UtcNow.ToString("O") }, true);

    public Task<Dictionary<string, object>?> GetWarehouseAsync(Guid companyId, Guid warehouseId)
        => QueryAsync("""
        MATCH (:Company {id: $companyId})-[:HAS_WAREHOUSE]->
            (w:Warehouse {id: $warehouseId, companyId: $companyId})
        RETURN w {.*, createdAt: toString(w.createdAt), updatedAt: toString(w.updatedAt)} AS item
        """, new { companyId = companyId.ToString(), warehouseId = warehouseId.ToString() }, false);

    private async Task<Dictionary<string, object>?> QueryAsync(string query, object parameters, bool write)
    {
        await using var session = driver.AsyncSession(config => config
            .WithDatabase(options.Value.Database)
            .WithDefaultAccessMode(write ? AccessMode.Write : AccessMode.Read));

        async Task<Dictionary<string, object>?> Execute(IAsyncQueryRunner transaction)
        {
            var cursor = await transaction.RunAsync(query, parameters);
            var records = await cursor.ToListAsync();
            return records.Count == 0 ? null : records[0]["item"].As<Dictionary<string, object>>();
        }

        return write
            ? await session.ExecuteWriteAsync(transaction => Execute(transaction))
            : await session.ExecuteReadAsync(transaction => Execute(transaction));
    }
}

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
            CREATE (u)-[:MEMBER_OF {role: 'Owner', roles:['Owner'], active: true}]->(c)
            RETURN c {.*, createdAt: toString(c.createdAt), updatedAt: toString(c.updatedAt)} AS item
            """, new { userId, id = Guid.NewGuid().ToString(), name, email, registrationCode, phone,
                description, now = DateTimeOffset.UtcNow.ToString("O") }, true, "company_registered", userId);
    }

    public Task<Dictionary<string, object>?> GetCompanyAsync(string userId,Guid companyId) => QueryAsync("""
        MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(c:Company {id: $companyId})
        RETURN c {.*, createdAt: toString(c.createdAt), updatedAt: toString(c.updatedAt)} AS item
        """, new { userId,companyId = companyId.ToString() }, false);

    public Task<Dictionary<string, object>?> CreateWarehouseAsync(
        string userId, Guid companyId, string name, string address) => QueryAsync("""
        MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(c:Company {id: $companyId})
        WHERE any(role IN coalesce(m.roles,[m.role]) WHERE role IN ['Owner','Admin'])
        CREATE (c)-[:HAS_WAREHOUSE]->(w:Warehouse {
            id: $id, companyId: $companyId, name: $name, address: $address,
            status: 'Active', createdAt: datetime($now), updatedAt: datetime($now)})
        RETURN w {.*, createdAt: toString(w.createdAt), updatedAt: toString(w.updatedAt)} AS item
        """, new { userId, companyId = companyId.ToString(), id = Guid.NewGuid().ToString(), name,
            address, now = DateTimeOffset.UtcNow.ToString("O") }, true, "warehouse_created", userId);

    public Task<Dictionary<string, object>?> GetWarehouseAsync(string userId,Guid companyId, Guid warehouseId)
        => QueryAsync("""
        MATCH (:User {id:$userId})-[:MEMBER_OF {active:true}]->(:Company {id: $companyId})-[:HAS_WAREHOUSE]->
            (w:Warehouse {id: $warehouseId, companyId: $companyId})
        RETURN w {.*, createdAt: toString(w.createdAt), updatedAt: toString(w.updatedAt)} AS item
        """, new { userId,companyId = companyId.ToString(), warehouseId = warehouseId.ToString() }, false);

    public Task<Dictionary<string, object>?> ListCompaniesAsync(string userId, int page, int pageSize)
        => QueryAsync("""
        MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(c:Company)
        WITH DISTINCT c, m.role AS role,coalesce(m.roles,[m.role]) AS roles ORDER BY c.name, c.id
        WITH collect(c { .id, .name, .email, role:role,roles:roles }) AS companies
        RETURN {items:companies[$skip..$end], totalCount:size(companies),
            page:$page, pageSize:$pageSize} AS item
        """, new { userId, page, pageSize, skip = (page - 1) * pageSize, end = page * pageSize }, false);

    public Task<Dictionary<string, object>?> ListWarehousesAsync(
        string userId,Guid companyId, int page, int pageSize, string? search, string? status)
        => QueryAsync("""
        MATCH (:User {id:$userId})-[:MEMBER_OF {active:true}]->(:Company {id:$companyId})-[:HAS_WAREHOUSE]->(w:Warehouse {companyId:$companyId})
        WHERE ($search IS NULL OR toLower(w.name) CONTAINS toLower($search)
            OR toLower(w.address) CONTAINS toLower($search))
          AND ($status IS NULL OR w.status = $status)
        WITH DISTINCT w ORDER BY w.name, w.id
        WITH collect(w {.*, createdAt:toString(w.createdAt), updatedAt:toString(w.updatedAt)}) AS warehouses
        RETURN {items:warehouses[$skip..$end], totalCount:size(warehouses),
            page:$page, pageSize:$pageSize} AS item
        """, new { userId,companyId = companyId.ToString(), page, pageSize, search, status,
            skip = (page - 1) * pageSize, end = page * pageSize }, false);

    public Task<Dictionary<string, object>?> UpdateCompanyAsync(string userId, Guid companyId,
        string name, string email, string? registrationCode, string? phone, string? description)
        => QueryAsync("""
        MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(c:Company {id:$companyId})
        WHERE any(role IN coalesce(m.roles,[m.role]) WHERE role IN ['Owner','Admin'])
        SET c.name=$name, c.email=$email, c.registrationCode=$registrationCode,
            c.phone=$phone, c.description=$description, c.updatedAt=datetime()
        RETURN c {.*, createdAt:toString(c.createdAt), updatedAt:toString(c.updatedAt)} AS item
        """, new { userId, companyId = companyId.ToString(), name, email, registrationCode, phone, description }, true,"company_updated",userId);

    public Task<Dictionary<string, object>?> UpdateWarehouseAsync(string userId, Guid companyId,
        Guid warehouseId, string name, string address)
        => QueryAsync("""
        MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(:Company {id:$companyId})
            -[:HAS_WAREHOUSE]->(w:Warehouse {id:$warehouseId, companyId:$companyId})
        WHERE any(role IN coalesce(m.roles,[m.role]) WHERE role IN ['Owner','Admin'])
        SET w.name=$name, w.address=$address, w.updatedAt=datetime()
        RETURN w {.*, createdAt:toString(w.createdAt), updatedAt:toString(w.updatedAt)} AS item
        """, new { userId, companyId = companyId.ToString(), warehouseId = warehouseId.ToString(), name, address }, true,"warehouse_updated",userId);

    public Task<Dictionary<string, object>?> ArchiveWarehouseAsync(string userId, Guid companyId, Guid warehouseId)
        => QueryAsync("""
        MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(:Company {id:$companyId})
            -[:HAS_WAREHOUSE]->(w:Warehouse {id:$warehouseId, companyId:$companyId})
        WHERE any(role IN coalesce(m.roles,[m.role]) WHERE role IN ['Owner','Admin'])
        WITH w,w.status<>'Archived' AS changed
        SET w.updatedAt = CASE WHEN w.status = 'Archived' THEN w.updatedAt ELSE datetime() END,
            w.status='Archived'
        RETURN w { .id,companyId:$companyId,changed:changed } AS item
        """, new { userId, companyId = companyId.ToString(), warehouseId = warehouseId.ToString() }, true,"warehouse_archived",userId);

    private async Task<Dictionary<string, object>?> QueryAsync(string query, object parameters, bool write,
        string? eventType = null, string? actorUserId = null)
    {
        await using var session = driver.AsyncSession(config => config
            .WithDatabase(options.Value.Database)
            .WithDefaultAccessMode(write ? AccessMode.Write : AccessMode.Read));

        async Task<Dictionary<string, object>?> Execute(IAsyncQueryRunner transaction)
        {
            if (write && parameters.GetType().GetProperty("companyId")?.GetValue(parameters) is string cid)
                await OperationsDb.LockCompanyAsync(transaction, cid);
            var cursor = await transaction.RunAsync(query, parameters);
            var records = await cursor.ToListAsync();
            var result = records.Count == 0 ? null : records[0]["item"].As<Dictionary<string, object>>();
            if (result is not null && eventType is not null && result.GetValueOrDefault("changed") is not false)
            {
                var company = parameters.GetType().GetProperty("companyId")?.GetValue(parameters) as string
                    ?? (string)result.GetValueOrDefault("companyId", result["id"]);
                await OperationsDb.EventAsync(transaction, company, actorUserId!, (string)result["id"], eventType,
                    new { entityId = result["id"] });
            }
            return result;
        }

        return write
            ? await session.ExecuteWriteAsync(transaction => Execute(transaction))
            : await session.ExecuteReadAsync(transaction => Execute(transaction));
    }
}

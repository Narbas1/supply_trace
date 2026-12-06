using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed class CatalogStore(IDriver driver, IOptions<Neo4jOptions> options)
{
    private IAsyncSession Session() => driver.AsyncSession(c => c.WithDatabase(options.Value.Database));

    public async Task EnsureSchemaAsync()
    {
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "migrations", "003_catalogs.cypher"));
        await using var session = Session();
        foreach (var statement in script.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(s => !string.IsNullOrWhiteSpace(s)))
            await (await session.RunAsync(statement)).ConsumeAsync();
    }

    public Task<Dictionary<string, object>?> CreateAsync(string userId, Guid companyId,
        bool product, Dictionary<string, object?> fields)
    {
        var label = product ? "Product" : "ExternalPartner";
        var relation = product ? "HAS_PRODUCT" : "HAS_EXTERNAL_PARTNER";
        return QueryAsync($$"""
            MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(c:Company {id:$companyId})
            WHERE any(role IN coalesce(m.roles,[m.role]) WHERE role IN ['Owner','Admin'])
            CREATE (c)-[:{{relation}}]->(n:{{label}})
            SET n = $fields, n.id=$id, n.companyId=$companyId, n.status='Active',
                n.createdAt=datetime(), n.updatedAt=datetime()
            RETURN n {.*, createdAt:toString(n.createdAt), updatedAt:toString(n.updatedAt)} AS item
            """, new { userId, companyId = companyId.ToString(), id = Guid.NewGuid().ToString(), fields }, true,
                product ? "product_created" : "partner_created", userId);
    }

    public Task<Dictionary<string, object>?> GetAsync(string userId, Guid companyId, Guid id, bool product)
    {
        var label = product ? "Product" : "ExternalPartner";
        var relation = product ? "HAS_PRODUCT" : "HAS_EXTERNAL_PARTNER";
        return QueryAsync($$"""
            MATCH (:User {id:$userId})-[:MEMBER_OF {active:true}]->(:Company {id:$companyId})
                -[:{{relation}}]->(n:{{label}} {id:$id, companyId:$companyId})
            RETURN n {.*, createdAt:toString(n.createdAt), updatedAt:toString(n.updatedAt)} AS item
            """, new { userId, companyId = companyId.ToString(), id = id.ToString() }, false);
    }

    public Task<Dictionary<string, object>?> ListAsync(string userId, Guid companyId, bool product,
        int page, int pageSize, string? search, string? status, string? type)
    {
        // Labels/relationships are fixed choices controlled by code, never request text.
        var label = product ? "Product" : "ExternalPartner";
        var relation = product ? "HAS_PRODUCT" : "HAS_EXTERNAL_PARTNER";
        var typeField = product ? "productType" : "partnerType";
        var match = $$"""
            MATCH (:User {id:$userId})-[:MEMBER_OF {active:true}]->(:Company {id:$companyId})
                -[:{{relation}}]->(n:{{label}} {companyId:$companyId})
            WHERE ($search IS NULL OR toLower(n.name) CONTAINS toLower($search)
                OR toLower(coalesce(n.sku, '')) CONTAINS toLower($search))
                AND ($status IS NULL OR n.status=$status) AND ($type IS NULL OR n.{{typeField}}=$type)
            """;
        return QueryAsync($$"""
            CALL { {{match}} RETURN count(DISTINCT n) AS total }
            CALL {
                {{match}}
                WITH DISTINCT n ORDER BY n.name, n.id SKIP $skip LIMIT $pageSize
                RETURN collect(n {.*, createdAt:toString(n.createdAt), updatedAt:toString(n.updatedAt)}) AS items
            }
            RETURN {items:items, totalCount:total, page:$page, pageSize:$pageSize} AS item
            """, new { userId, companyId = companyId.ToString(), page, pageSize,
                skip = (page - 1) * pageSize, search, status, type }, false);
    }

    public async Task<Dictionary<string, object>?> UpdateProductAsync(string userId, Guid companyId,
        Guid id, Dictionary<string, object?> fields)
    {
        await using var session = Session();
        return await session.ExecuteWriteAsync(async tx =>
        {
            await OperationsDb.LockCompanyAsync(tx, companyId.ToString());
            var parameters = new { userId, companyId = companyId.ToString(), id = id.ToString(), fields };
            var rows = await (await tx.RunAsync("""
                MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(:Company {id:$companyId})
                    -[:HAS_PRODUCT]->(n:Product {id:$id, companyId:$companyId})
                WHERE any(role IN coalesce(m.roles,[m.role]) WHERE role IN ['Owner','Admin'])
                SET n._catalogLock=true REMOVE n._catalogLock
                RETURN n.unit AS unit, (EXISTS { MATCH (:GoodsReceiptLine)-[:FOR_PRODUCT]->(n) }
                    OR EXISTS { MATCH (:BomLine)-[:FOR_PRODUCT]->(n) }
                    OR EXISTS { MATCH (n)-[:HAS_BOM]->(:BomVersion) }
                    OR EXISTS { MATCH (:Batch)-[:OF_PRODUCT]->(n) }) AS used
                """, parameters)).ToListAsync();
            if (rows.Count == 0) return null;
            if (rows[0]["used"].As<bool>() && rows[0]["unit"].As<string>() != (string)fields["unit"]!)
                throw new InventoryException(409, "Cannot change the unit of a product used in a receipt.");
            var updated = await (await tx.RunAsync("""
                MATCH (n:Product {id:$id, companyId:$companyId})
                SET n += $fields, n.updatedAt=datetime()
                RETURN n {.*, createdAt:toString(n.createdAt), updatedAt:toString(n.updatedAt)} AS item
                """, parameters)).ToListAsync();
            await OperationsDb.EventAsync(tx,companyId.ToString(),userId,id.ToString(),"product_updated",new {productId=id,unit=fields["unit"]});
            return updated[0]["item"].As<Dictionary<string, object>>();
        });
    }

    public Task<Dictionary<string, object>?> ArchiveProductAsync(string userId, Guid companyId, Guid id)
        => QueryAsync("""
        MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(:Company {id:$companyId})
            -[:HAS_PRODUCT]->(n:Product {id:$id, companyId:$companyId})
        WHERE any(role IN coalesce(m.roles,[m.role]) WHERE role IN ['Owner','Admin'])
        WITH n,n.status<>'Archived' AS changed
        SET n.updatedAt=CASE WHEN n.status='Archived' THEN n.updatedAt ELSE datetime() END,
            n.status='Archived'
        RETURN n { .id,.companyId,.unit,changed:changed } AS item
        """, new { userId, companyId = companyId.ToString(), id = id.ToString() }, true,"product_archived",userId);

    private async Task<Dictionary<string, object>?> QueryAsync(string query, object parameters, bool write,
        string? eventType = null, string? actorUserId = null)
    {
        await using var session = Session();
        async Task<Dictionary<string, object>?> Execute(IAsyncQueryRunner tx)
        {
            if (write && parameters.GetType().GetProperty("companyId")?.GetValue(parameters) is string cid)
                await OperationsDb.LockCompanyAsync(tx, cid);
            var rows = await (await tx.RunAsync(query, parameters)).ToListAsync();
            var result = rows.Count == 0 ? null : rows[0]["item"].As<Dictionary<string, object>>();
            if (result is not null && eventType is not null && result.GetValueOrDefault("changed") is not false)
                await OperationsDb.EventAsync(tx, (string)result["companyId"], actorUserId!, (string)result["id"], eventType,
                    new { productId = eventType.StartsWith("product_")?result["id"]:null, unit = result.GetValueOrDefault("unit") });
            return result;
        }
        return write ? await session.ExecuteWriteAsync(tx => Execute(tx))
            : await session.ExecuteReadAsync(tx => Execute(tx));
    }
}

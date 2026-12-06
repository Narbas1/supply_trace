using Neo4j.Driver;
using System.Text.Json;

namespace SupplyTrace.Infrastructure.Neo4j;

internal static class OperationsDb
{
    public static async Task AuthorizeAsync(IAsyncQueryRunner tx, string uid, string cid, string[]? roles = null, bool lockCompany = true)
    {
        // Check membership again AFTER acquiring the operation lock: role removal must win over queued writes.
        if (roles is not null && lockCompany) await LockCompanyAsync(tx, cid);
        var rows = await (await tx.RunAsync("""
            MATCH (:User {id:$uid})-[m:MEMBER_OF {active:true}]->(:Company {id:$cid}) RETURN coalesce(m.roles,[m.role]) AS roles
            """, new { uid, cid })).ToListAsync();
        if (rows.Count == 0) throw new InventoryException(404, "Company not found.");
        if (roles is not null)
        {
            if (!rows[0]["roles"].As<List<string>>().Any(roles.Contains)) throw new InventoryException(403, "Permission denied.");
        }
    }

    public static async Task LockCompanyAsync(IAsyncQueryRunner tx, string cid)
        => await (await tx.RunAsync("MATCH (c:Company {id:$cid}) SET c._operationLock=true REMOVE c._operationLock", new { cid })).ConsumeAsync();

    public static async Task InvalidateAsync(IAsyncQueryRunner tx,string cid)
        => await(await tx.RunAsync("MATCH (c:Company {id:$cid}) SET c.graphVersion=coalesce(c.graphVersion,0)+1",new {cid})).ConsumeAsync();

    public static async Task<Dictionary<string, object>> NodeAsync(IAsyncQueryRunner tx, string cid, string id, string label)
    {
        var rows = await (await tx.RunAsync($$"""
            MATCH (n:{{label}} {id:$id, companyId:$cid}) RETURN properties(n) AS item
            """, new { cid, id })).ToListAsync();
        if (rows.Count == 0) throw new InventoryException(404, $"{label} not found.");
        return rows[0]["item"].As<Dictionary<string, object>>();
    }

    public static void Active(Dictionary<string, object> node)
    { if (node.GetValueOrDefault("status") as string != "Active") throw new InventoryException(409, "Referenced object is archived."); }

    public static long Micros(decimal quantity)
    {
        if (quantity <= 0 || quantity > 1_000_000_000 || decimal.Round(quantity, 6) != quantity)
            throw new InventoryException(422, "Quantity must be positive, at most 1000000000, with at most six decimal places.");
        return (long)(quantity * InventoryStore.QuantityScale);
    }

    public static void Whole(long quantity, string unit)
    { if (unit == "pcs" && quantity % InventoryStore.QuantityScale != 0) throw new InventoryException(422, "pcs quantities must be whole numbers."); }

    public static async Task EventAsync(IAsyncQueryRunner tx, string cid, string uid, string entityId, string action, object payload)
    {
        if(action!="impact_analysis_requested")await InvalidateAsync(tx,cid);
        await (await tx.RunAsync("""
            CREATE (:AuditEntry {id:randomUUID(), companyId:$cid, actorUserId:$uid, entityId:$entityId, action:$action, createdAt:datetime()})
            CREATE (:OutboxEvent {id:randomUUID(), companyId:$cid, actorUserId:$uid, entityId:$entityId, eventType:$action,
                occurredAt:datetime(), status:'Pending', metadataJson:$json})
            """, new { cid, uid, entityId, action, json = EventMetadata(payload) })).ConsumeAsync();
    }

    // New events always have an object payload. Readers retain support for legacy receipts (arrays).
    public static string EventMetadata(object payload)
    {
        var metadata = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(payload))!;
        metadata["schemaVersion"] = JsonSerializer.SerializeToElement(1);
        return JsonSerializer.Serialize(metadata);
    }
}

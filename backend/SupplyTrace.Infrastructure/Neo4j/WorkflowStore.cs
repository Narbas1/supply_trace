using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed record BomInput(Guid ProductId, decimal Quantity);
public sealed record AllocationInput(Guid BatchId, Guid WarehouseId, decimal Quantity);
public sealed record ShipmentInput(Guid BatchId, decimal Quantity);

public sealed partial class WorkflowStore(IDriver driver, IOptions<Neo4jOptions> options)
{
    private static readonly string[] ProductionRoles = ["Owner", "Admin", "ProductionWorker"];
    private static readonly string[] LogisticsRoles = ["Owner", "Admin", "LogisticsWorker"];
    private static readonly string[] QualityRoles = ["Owner", "Admin", "QualityManager"];
    private IAsyncSession Session() => driver.AsyncSession(c => c.WithDatabase(options.Value.Database));

    public async Task EnsureSchemaAsync()
    {
        await using var session = Session();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "migrations", "005_workflows.cypher"));
        foreach (var statement in script.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(s => !string.IsNullOrWhiteSpace(s)))
            await (await session.RunAsync(statement)).ConsumeAsync();
    }

    private async Task<T> RunAsync<T>(string uid, Guid companyId, string[]? roles, Func<IAsyncQueryRunner, string, Task<T>> action, bool readOnly = false)
    {
        var cid = companyId.ToString();
        await using var session = Session();
        async Task<T> Execute(IAsyncQueryRunner tx) { await OperationsDb.AuthorizeAsync(tx, uid, cid, roles, !readOnly); return await action(tx, cid); }
        try { return roles is null || readOnly ? await session.ExecuteReadAsync(tx => Execute(tx)) : await session.ExecuteWriteAsync(tx => Execute(tx)); }
        catch (ClientException ex) when (ex.Code == "Neo.ClientError.Schema.ConstraintValidationFailed")
        { throw new InventoryException(409, "A unique business key (for example batch code) already exists. The operation was rolled back."); }
    }

    private static async Task<Dictionary<string, object>> DocumentAsync(IAsyncQueryRunner tx, string cid, string id, string label)
    {
        var consumptionQuery = label == "ProductionOrder" ? """
            CALL { WITH n OPTIONAL MATCH (n)-[used:CONSUMED]->(b:Batch {companyId:$cid})
                RETURN collect(CASE WHEN b IS NULL THEN null ELSE {batchId:b.id, productId:b.productId,
                    warehouseId:used.warehouseId, quantity:used.quantityMicros/1000000.0, unit:b.unit} END) AS consumptions }
            """ : "";
        var consumptionProjection = label == "ProductionOrder" ? ", consumptions:consumptions" : "";
        var rows = await (await tx.RunAsync($$"""
            MATCH (n:{{label}} {id:$id, companyId:$cid})
            CALL { WITH n OPTIONAL MATCH (n)-[:HAS_LINE]->(l {companyId:$cid})
                WITH l ORDER BY l.lineNumber
                RETURN collect(CASE WHEN l IS NULL THEN null ELSE l {.*, quantityMicros:null, quantity:l.quantityMicros/1000000.0} END) AS lines }
            {{consumptionQuery}}
            RETURN n {.*, quantityMicros:null, quantity:n.quantityMicros/1000000.0,
                createdAt:toString(n.createdAt), updatedAt:toString(n.updatedAt), completedAt:toString(n.completedAt),
                dispatchedAt:toString(n.dispatchedAt), deliveredAt:toString(n.deliveredAt), lines:lines {{consumptionProjection}}} AS item
            """, new { cid, id })).ToListAsync();
        if (rows.Count == 0) throw new InventoryException(404, $"{label} not found.");
        return rows[0]["item"].As<Dictionary<string, object>>();
    }

    public Task<Dictionary<string, object>> GetAsync(string uid, Guid cid, Guid id, string kind)
        => RunAsync(uid, cid, null, (tx, c) => DocumentAsync(tx, c, id.ToString(), Label(kind)));

    private static string Label(string kind) => kind switch { "production" => "ProductionOrder", "shipments" => "Shipment", "incidents" => "QualityIncident", _ => throw new ArgumentOutOfRangeException(nameof(kind)) };

    public Task<Dictionary<string, object>> ListAsync(string uid, Guid cid, string kind, int page, int pageSize, string? status,
        string? search=null,Guid? productId=null,Guid? warehouseId=null,Guid? recipientId=null)
        => RunAsync(uid, cid, null, async (tx, c) =>
        {
            var label = Label(kind);
            var match = $$"""
                MATCH (n:{{label}} {companyId:$c}) WHERE ($status IS NULL OR n.status=$status)
                  AND ($warehouse IS NULL OR n.warehouseId=$warehouse)
                  AND ($recipient IS NULL OR n.recipientId=$recipient)
                  AND ($product IS NULL OR n.productId=$product OR EXISTS {
                    MATCH (n)-[:HAS_LINE]->(l {companyId:$c,productId:$product}) } OR EXISTS {
                    MATCH (b:Batch {id:n.batchId,companyId:$c,productId:$product}) })
                  AND ($search IS NULL OR toLower(coalesce(n.recipientName,'')) CONTAINS toLower($search)
                    OR toLower(n.id) CONTAINS toLower($search) OR toLower(coalesce(n.reason,'')) CONTAINS toLower($search)
                    OR EXISTS { MATCH (n)-[:HAS_LINE]->(:ShipmentLine {companyId:$c})-[:FOR_BATCH]->(b:Batch {companyId:$c})
                        WHERE toLower(b.batchCode) CONTAINS toLower($search) })
                """;
            var rows = await (await tx.RunAsync($$"""
                CALL { {{match}} RETURN count(n) AS total }
                CALL { {{match}} WITH n ORDER BY n.createdAt DESC, n.id SKIP $skip LIMIT $pageSize
                    RETURN collect(n {.*, quantityMicros:null, quantity:n.quantityMicros/1000000.0,
                        createdAt:toString(n.createdAt), updatedAt:toString(n.updatedAt), completedAt:toString(n.completedAt),
                        dispatchedAt:toString(n.dispatchedAt), deliveredAt:toString(n.deliveredAt)}) AS items }
                RETURN {items:items, totalCount:total, page:$page, pageSize:$pageSize} AS item
                """, new { c, status,search,product=productId?.ToString(),warehouse=warehouseId?.ToString(),recipient=recipientId?.ToString(),page, pageSize, skip = (page - 1) * pageSize })).ToListAsync();
            return rows[0]["item"].As<Dictionary<string, object>>();
        });

    private static async Task MoveAsync(IAsyncQueryRunner tx, string cid, string uid, string documentId,
        string warehouseId, string batchId, long quantity, string type)
    {
        var batch = await OperationsDb.NodeAsync(tx, cid, batchId, "Batch");
        if ((string)batch["qualityStatus"] != "Approved") throw new InventoryException(409, "Batch is defective or blocked.");
        var product = await OperationsDb.NodeAsync(tx, cid, (string)batch["productId"], "Product");
        OperationsDb.Active(product);
        var warehouse = await OperationsDb.NodeAsync(tx, cid, warehouseId, "Warehouse");
        OperationsDb.Active(warehouse);
        OperationsDb.Whole(quantity, (string)batch["unit"]);
        var rows = await (await tx.RunAsync("""
            MATCH (s:StockBalance {companyId:$cid, warehouseId:$warehouseId, batchId:$batchId})
            WHERE s.availableMicros >= $quantity
            SET s.availableMicros=s.availableMicros-$quantity, s.updatedAt=datetime()
            RETURN s.batchId
            """, new { cid, warehouseId, batchId, quantity })).ToListAsync();
        if (rows.Count != 1) throw new InventoryException(409, "Insufficient available stock in the selected warehouse.");
        await (await tx.RunAsync("""
            MATCH (b:Batch {id:$batchId, companyId:$cid})
            CREATE (m:StockMovement {id:randomUUID(), companyId:$cid, warehouseId:$warehouseId, batchId:$batchId,
                productId:b.productId, documentId:$documentId, type:$type, quantityMicros:-$quantity,
                unit:b.unit, actorUserId:$uid, createdAt:datetime()})
            CREATE (m)-[:FOR_BATCH]->(b)
            """, new { cid, uid, documentId, warehouseId, batchId, quantity, type })).ConsumeAsync();
    }

    public Task<Dictionary<string, object>> CancelAsync(string uid, Guid cid, Guid id, string kind)
        => RunAsync(uid, cid, kind == "production" ? ProductionRoles : LogisticsRoles, async (tx, c) =>
        {
            var label = Label(kind);
            var node = await OperationsDb.NodeAsync(tx, c, id.ToString(), label);
            if ((string)node["status"] == "Cancelled") return await DocumentAsync(tx, c, id.ToString(), label);
            if ((string)node["status"] != "Draft") throw new InventoryException(409, "Only draft documents can be cancelled; completed stock changes cannot be reversed this way.");
            await (await tx.RunAsync($$"""
                MATCH (n:{{label}} {id:$id, companyId:$c}) SET n.status='Cancelled', n.updatedAt=datetime()
                """, new { c, id = id.ToString() })).ConsumeAsync();
            await OperationsDb.EventAsync(tx, c, uid, id.ToString(), kind+"_cancelled", new { id });
            return await DocumentAsync(tx, c, id.ToString(), label);
        });
}

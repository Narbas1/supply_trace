using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed class InventoryException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed record ReceiptLineInput(string ProductId, string BatchCode, string SourceBatchCode, long QuantityMicros);

public sealed class InventoryStore(IDriver driver, IOptions<Neo4jOptions> options)
{
    public const long QuantityScale = 1_000_000;
    private IAsyncSession Session() => driver.AsyncSession(c => c.WithDatabase(options.Value.Database));
    private static readonly string[] Writers = ["Owner", "Admin", "PurchasingManager", "WarehouseWorker"];

    public async Task EnsureSchemaAsync()
    {
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "migrations", "004_inventory.cypher"));
        await using var session = Session();
        foreach (var statement in script.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(s => !string.IsNullOrWhiteSpace(s)))
            await (await session.RunAsync(statement)).ConsumeAsync();
    }

    private static async Task AccessAsync(IAsyncQueryRunner tx, string userId, string companyId, bool write)
    {
        await OperationsDb.AuthorizeAsync(tx, userId, companyId, write ? Writers : null);
    }

    // Writing/removing a temporary property acquires a lock until transaction end.
    private static async Task<Dictionary<string, object>> LockReferenceAsync(IAsyncQueryRunner tx,
        string companyId, string id, string label, string relation)
    {
        var rows = await (await tx.RunAsync($$"""
            MATCH (:Company {id:$companyId})-[:{{relation}}]->(n:{{label}} {id:$id, companyId:$companyId})
            SET n._inventoryLock=true REMOVE n._inventoryLock
            RETURN properties(n) AS item
            """, new { companyId, id })).ToListAsync();
        if (rows.Count == 0) throw new InventoryException(404, $"{label} not found.");
        return rows[0]["item"].As<Dictionary<string, object>>();
    }

    private static async Task ValidateReferencesAsync(IAsyncQueryRunner tx, string companyId,
        string warehouseId, string supplierId, IReadOnlyList<Dictionary<string, object>> lines, bool draft)
    {
        var warehouse = await LockReferenceAsync(tx, companyId, warehouseId, "Warehouse", "HAS_WAREHOUSE");
        if ((string)warehouse["status"] != "Active") throw new InventoryException(409, "Warehouse is archived.");
        var supplier = await LockReferenceAsync(tx, companyId, supplierId, "ExternalPartner", "HAS_EXTERNAL_PARTNER");
        if ((string)supplier["status"] != "Active" || (string)supplier["partnerType"] is not ("Supplier" or "Both"))
            throw new InventoryException(409, "Partner must be an active supplier.");
        foreach (var productId in lines.Select(l => (string)l["productId"]).Distinct().Order())
        {
            var product = await LockReferenceAsync(tx, companyId, productId, "Product", "HAS_PRODUCT");
            if ((string)product["status"] != "Active") throw new InventoryException(409, "Product is archived.");
            foreach (var line in lines.Where(l => (string)l["productId"] == productId))
            {
                var unit = (string)product["unit"];
                if (!draft && (string)line["unit"] != unit)
                    throw new InventoryException(409, "Product unit changed since receipt creation.");
                if (unit == "pcs" && Convert.ToInt64(line["quantityMicros"]) % QuantityScale != 0)
                    throw new InventoryException(422, "pcs quantities must be whole numbers.");
                line["unit"] = unit;
            }
        }
    }

    public async Task<Dictionary<string, object>> CreateReceiptAsync(string userId, Guid companyId,
        Guid warehouseId, Guid supplierId, DateTimeOffset receivedAt, string? notes, IReadOnlyList<ReceiptLineInput> input)
    {
        var cid = companyId.ToString();
        var rid = Guid.NewGuid().ToString();
        var lines = input.Select((l, index) => new Dictionary<string, object>
        {
            ["id"] = Guid.NewGuid().ToString(), ["productId"] = l.ProductId,
            ["batchCode"] = l.BatchCode, ["sourceBatchCode"] = l.SourceBatchCode,
            ["quantityMicros"] = l.QuantityMicros, ["lineNumber"] = index + 1
        }).ToList();
        await using var session = Session();
        return await session.ExecuteWriteAsync(async tx =>
        {
            await AccessAsync(tx, userId, cid, true);
            await ValidateReferencesAsync(tx, cid, warehouseId.ToString(), supplierId.ToString(), lines, true);
            await (await tx.RunAsync("""
                MATCH (c:Company {id:$cid}), (w:Warehouse {id:$warehouseId, companyId:$cid}),
                    (s:ExternalPartner {id:$supplierId, companyId:$cid})
                CREATE (c)-[:HAS_GOODS_RECEIPT]->(r:GoodsReceipt {id:$rid, companyId:$cid,
                    warehouseId:$warehouseId, supplierId:$supplierId, receivedAt:datetime($receivedAt),
                    notes:$notes, status:'Draft', createdBy:$userId, createdAt:datetime(), updatedAt:datetime()})
                CREATE (r)-[:RECEIVED_AT]->(w), (r)-[:SUPPLIED_BY]->(s)
                WITH r UNWIND $lines AS line
                MATCH (p:Product {id:line.productId, companyId:$cid})
                CREATE (r)-[:HAS_LINE]->(l:GoodsReceiptLine)
                SET l=line, l.companyId=$cid
                CREATE (l)-[:FOR_PRODUCT]->(p)
                """, new { cid, rid, warehouseId = warehouseId.ToString(), supplierId = supplierId.ToString(),
                    receivedAt = receivedAt.ToUniversalTime().ToString("O"), notes, userId, lines })).ConsumeAsync();
            await OperationsDb.InvalidateAsync(tx,cid);
            return (await ReceiptAsync(tx, cid, rid))!;
        });
    }

    private static async Task<Dictionary<string, object>?> ReceiptAsync(IAsyncQueryRunner tx, string cid, string rid)
    {
        var rows = await (await tx.RunAsync("""
            MATCH (r:GoodsReceipt {id:$rid, companyId:$cid})
            CALL { WITH r MATCH (r)-[:HAS_LINE]->(l:GoodsReceiptLine {companyId:$cid})
                WITH l ORDER BY l.lineNumber
                RETURN collect(l {.*, quantityMicros:null, quantity:l.quantityMicros / 1000000.0}) AS lines }
            RETURN r {.*, receivedAt:toString(r.receivedAt), createdAt:toString(r.createdAt),
                updatedAt:toString(r.updatedAt), confirmedAt:toString(r.confirmedAt), lines:lines} AS item
            """, new { cid, rid })).ToListAsync();
        return rows.Count == 0 ? null : rows[0]["item"].As<Dictionary<string, object>>();
    }

    public async Task<Dictionary<string, object>?> GetReceiptAsync(string userId, Guid companyId, Guid receiptId)
    {
        await using var session = Session();
        return await session.ExecuteReadAsync(async tx =>
        {
            await AccessAsync(tx, userId, companyId.ToString(), false);
            return await ReceiptAsync(tx, companyId.ToString(), receiptId.ToString());
        });
    }

    public async Task<Dictionary<string, object>?> ConfirmReceiptAsync(string userId, Guid companyId, Guid receiptId)
    {
        var cid = companyId.ToString(); var rid = receiptId.ToString();
        await using var session = Session();
        try
        {
            return await session.ExecuteWriteAsync(async tx =>
            {
                await AccessAsync(tx, userId, cid, true);
                var receipts = await (await tx.RunAsync("""
                    MATCH (r:GoodsReceipt {id:$rid, companyId:$cid})
                    SET r._confirmLock=true REMOVE r._confirmLock
                    RETURN properties(r) AS item
                    """, new { rid, cid })).ToListAsync();
                if (receipts.Count == 0) return null;
                var receipt = receipts[0]["item"].As<Dictionary<string, object>>();
                if ((string)receipt["status"] == "Confirmed") return await ReceiptAsync(tx, cid, rid);
                if ((string)receipt["status"] != "Draft") throw new InventoryException(409, "Only draft receipts can be confirmed.");
                var lines = await (await tx.RunAsync("""
                    MATCH (:GoodsReceipt {id:$rid, companyId:$cid})-[:HAS_LINE]->(l:GoodsReceiptLine {companyId:$cid})
                    RETURN properties(l) AS item ORDER BY l.lineNumber
                    """, new { cid, rid })).ToListAsync(r => r["item"].As<Dictionary<string, object>>());
                if (lines.Count == 0) throw new InventoryException(409, "Receipt has no lines.");
                var warehouseId = (string)receipt["warehouseId"];
                await ValidateReferencesAsync(tx, cid, warehouseId, (string)receipt["supplierId"], lines, false);
                await (await tx.RunAsync("""
                    MATCH (c:Company {id:$cid}), (r:GoodsReceipt {id:$rid, companyId:$cid}),
                        (w:Warehouse {id:$warehouseId, companyId:$cid})
                    WITH c,r,w UNWIND $lines AS line
                    MATCH (p:Product {id:line.productId, companyId:$cid}),
                        (l:GoodsReceiptLine {id:line.id, companyId:$cid})
                    CREATE (b:Batch {id:randomUUID(), companyId:$cid, productId:p.id,
                        batchCode:line.batchCode, sourceBatchCode:line.sourceBatchCode,
                        tenantKey:$cid+':'+line.batchCode, quantityCreatedMicros:line.quantityMicros,
                        unit:line.unit, qualityStatus:'Approved', createdAt:datetime()})
                    CREATE (c)-[:HAS_BATCH]->(b), (b)-[:OF_PRODUCT]->(p), (l)-[:RECEIVED_BATCH]->(b)
                    SET l.batchId=b.id
                    CREATE (s:StockBalance {tenantKey:$cid+':'+w.id+':'+b.id, companyId:$cid,
                        warehouseId:w.id, batchId:b.id, productId:p.id, unit:line.unit,
                        availableMicros:line.quantityMicros, blockedMicros:0, updatedAt:datetime()})
                    CREATE (w)-[:HAS_BALANCE]->(s), (s)-[:FOR_BATCH]->(b)
                    CREATE (m:StockMovement {id:randomUUID(), companyId:$cid, warehouseId:w.id,
                        batchId:b.id, productId:p.id, receiptId:$rid, type:'GoodsReceipt',
                        quantityMicros:line.quantityMicros, unit:line.unit, actorUserId:$userId, createdAt:datetime()})
                    CREATE (r)-[:CREATED_MOVEMENT]->(m), (m)-[:FOR_BATCH]->(b)
                    """, new { cid, rid, warehouseId, lines, userId })).ConsumeAsync();
                await (await tx.RunAsync("""
                    MATCH (r:GoodsReceipt {id:$rid, companyId:$cid})
                    SET r.status='Confirmed', r.confirmedAt=datetime(), r.updatedAt=datetime(), r.confirmedBy=$userId
                    CREATE (:AuditEntry {id:randomUUID(), companyId:$cid, entityId:$rid,
                        actorUserId:$userId, action:'GoodsReceiptConfirmed', createdAt:datetime()})
                    CREATE (:OutboxEvent {id:randomUUID(), companyId:$cid, entityId:$rid,
                        eventType:'goods_received', actorUserId:$userId, occurredAt:datetime(), status:'Pending',
                        warehouseId:$warehouseId, supplierId:$supplierId, metadataJson:$metadataJson})
                    """, new { cid, rid, userId, warehouseId, supplierId = (string)receipt["supplierId"],
                        metadataJson = OperationsDb.EventMetadata(new { supplierId = receipt["supplierId"], warehouseId, lines }) })).ConsumeAsync();
                await OperationsDb.InvalidateAsync(tx,cid);
                return await ReceiptAsync(tx, cid, rid);
            });
        }
        catch (ClientException ex) when (ex.Code == "Neo.ClientError.Schema.ConstraintValidationFailed")
        { throw new InventoryException(409, "A batch code already exists in this company; receipt was not confirmed."); }
    }

    public async Task<Dictionary<string, object>?> GetBatchAsync(string userId, Guid companyId, Guid batchId)
    {
        await using var session = Session();
        return await session.ExecuteReadAsync(async tx =>
        {
            var cid = companyId.ToString();
            await AccessAsync(tx, userId, cid, false);
            var rows = await (await tx.RunAsync("""
                MATCH (:Company {id:$cid})-[:HAS_BATCH]->(b:Batch {id:$bid, companyId:$cid})
                CALL { WITH b MATCH (s:StockBalance {batchId:b.id, companyId:$cid})
                    RETURN collect(s {.*, availableMicros:null, blockedMicros:null,
                        availableQuantity:s.availableMicros/1000000.0, blockedQuantity:s.blockedMicros/1000000.0,
                        updatedAt:toString(s.updatedAt)}) AS balances }
                RETURN b {.*, quantityCreatedMicros:null, quantityCreated:b.quantityCreatedMicros/1000000.0,
                    createdAt:toString(b.createdAt), balances:balances} AS item
                """, new { cid, bid = batchId.ToString() })).ToListAsync();
            return rows.Count == 0 ? null : rows[0]["item"].As<Dictionary<string, object>>();
        });
    }

    public async Task<Dictionary<string, object>> ListAsync(string userId, Guid companyId, string resource,
        int page, int pageSize, Guid? warehouseId, Guid? productId, string? status, string? search)
    {
        var (label, projection, extraWhere, order) = resource switch
        {
            "receipts" => ("GoodsReceipt", "n {.*, receivedAt:toString(n.receivedAt), createdAt:toString(n.createdAt), updatedAt:toString(n.updatedAt), confirmedAt:toString(n.confirmedAt)}",
                "AND ($status IS NULL OR n.status=$status)", "n.createdAt DESC, n.id"),
            "batches" => ("Batch", "n {.*, quantityCreatedMicros:null, quantityCreated:n.quantityCreatedMicros/1000000.0, createdAt:toString(n.createdAt)}",
                "AND ($search IS NULL OR toLower(n.batchCode) CONTAINS toLower($search) OR toLower(n.sourceBatchCode) CONTAINS toLower($search)) AND ($status IS NULL OR n.qualityStatus=$status)", "n.createdAt DESC, n.id"),
            "balances" => ("StockBalance", "n {.*, availableMicros:null, blockedMicros:null, availableQuantity:n.availableMicros/1000000.0, blockedQuantity:n.blockedMicros/1000000.0, updatedAt:toString(n.updatedAt)}", "", "n.warehouseId, n.batchId"),
            "movements" => ("StockMovement", "n {.*, quantityMicros:null, quantity:n.quantityMicros/1000000.0, createdAt:toString(n.createdAt)}", "", "n.createdAt DESC, n.id"),
            _ => throw new ArgumentOutOfRangeException(nameof(resource))
        };
        var warehouseFilter=resource=="batches"?"EXISTS { MATCH (:StockBalance {companyId:$cid,warehouseId:$warehouseId,batchId:n.id}) }":"n.warehouseId=$warehouseId";
        var match = $$"""
            MATCH (n:{{label}} {companyId:$cid})
            WHERE ($warehouseId IS NULL OR {{warehouseFilter}})
                AND ($productId IS NULL OR n.productId=$productId) {{extraWhere}}
            """;
        await using var session = Session();
        return await session.ExecuteReadAsync(async tx =>
        {
            var cid = companyId.ToString();
            await AccessAsync(tx, userId, cid, false);
            var rows = await (await tx.RunAsync($$"""
                CALL { {{match}} RETURN count(n) AS total }
                CALL { {{match}} WITH n ORDER BY {{order}} SKIP $skip LIMIT $pageSize
                    RETURN collect({{projection}}) AS items }
                RETURN {items:items, totalCount:total, page:$page, pageSize:$pageSize} AS item
                """, new { cid, page, pageSize, skip = (page - 1) * pageSize,
                    warehouseId = warehouseId?.ToString(), productId = productId?.ToString(), status, search })).ToListAsync();
            return rows[0]["item"].As<Dictionary<string, object>>();
        });
    }
}

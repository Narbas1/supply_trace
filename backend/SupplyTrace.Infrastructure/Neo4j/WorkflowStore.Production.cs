using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    public Task<Dictionary<string, object>> CreateBomAsync(string uid, Guid cid, Guid productId, IReadOnlyList<BomInput> input)
        => RunAsync(uid, cid, ProductionRoles, async (tx, c) =>
        {
            var product = await OperationsDb.NodeAsync(tx, c, productId.ToString(), "Product");
            OperationsDb.Active(product);
            if ((string)product["productType"] == "RawMaterial") throw new InventoryException(422, "Raw materials cannot have a production BOM.");
            if (input.Count is < 1 or > 100 || input.Select(l => l.ProductId).Distinct().Count() != input.Count || input.Any(l => l.ProductId == productId))
                throw new InventoryException(422, "BOM needs 1–100 distinct components and cannot include its own output product.");
            var lines = new List<Dictionary<string, object>>();
            foreach (var line in input)
            {
                var component = await OperationsDb.NodeAsync(tx, c, line.ProductId.ToString(), "Product");
                OperationsDb.Active(component);
                var q = OperationsDb.Micros(line.Quantity);
                OperationsDb.Whole(q, (string)component["unit"]);
                lines.Add(new() { ["productId"] = line.ProductId.ToString(), ["quantityMicros"] = q, ["unit"] = component["unit"], ["lineNumber"] = lines.Count + 1 });
            }
            var id = Guid.NewGuid().ToString();
            await (await tx.RunAsync("""
                MATCH (p:Product {id:$pid, companyId:$c}) SET p.bomCounter=coalesce(p.bomCounter,0)+1
                CREATE (p)-[:HAS_BOM]->(b:BomVersion {id:$id, companyId:$c, productId:p.id, version:p.bomCounter,
                    tenantKey:$c+':'+p.id+':'+toString(p.bomCounter), unit:p.unit, createdAt:datetime(), updatedAt:datetime()})
                WITH b UNWIND $lines AS line MATCH (component:Product {id:line.productId, companyId:$c})
                CREATE (b)-[:HAS_LINE]->(l:BomLine) SET l=line, l.companyId=$c
                CREATE (l)-[:FOR_PRODUCT]->(component)
                """, new { c, pid = productId.ToString(), id, lines })).ConsumeAsync();
            await OperationsDb.EventAsync(tx, c, uid, id, "bom_created", new { productId, lines });
            return await DocumentAsync(tx, c, id, "BomVersion");
        });

    public Task<Dictionary<string, object>> GetBomAsync(string uid, Guid cid, Guid productId, Guid versionId)
        => RunAsync(uid, cid, null, async (tx, c) =>
        {
            var b = await OperationsDb.NodeAsync(tx, c, versionId.ToString(), "BomVersion");
            if ((string)b["productId"] != productId.ToString()) throw new InventoryException(404, "BOM version not found for this product.");
            return await DocumentAsync(tx, c, versionId.ToString(), "BomVersion");
        });

    public Task<Dictionary<string, object>> ListBomsAsync(string uid, Guid cid, Guid productId, int page, int pageSize)
        => RunAsync(uid, cid, null, async (tx, c) =>
        {
            await OperationsDb.NodeAsync(tx, c, productId.ToString(), "Product");
            var rows = await (await tx.RunAsync("""
                CALL { MATCH (b:BomVersion {companyId:$c, productId:$pid}) RETURN count(b) AS total }
                CALL { MATCH (b:BomVersion {companyId:$c, productId:$pid})
                    WITH b ORDER BY b.version DESC SKIP $skip LIMIT $pageSize
                    RETURN collect(b {.*, createdAt:toString(b.createdAt), updatedAt:toString(b.updatedAt)}) AS items }
                RETURN {items:items, totalCount:total, page:$page, pageSize:$pageSize} AS item
                """, new { c, pid = productId.ToString(), page, pageSize, skip = (page - 1) * pageSize })).ToListAsync();
            return rows[0]["item"].As<Dictionary<string, object>>();
        });

    public Task<Dictionary<string, object>> CreateProductionAsync(string uid, Guid cid, Guid productId, Guid bomVersionId, decimal quantity)
        => RunAsync(uid, cid, ProductionRoles, async (tx, c) =>
        {
            var product = await OperationsDb.NodeAsync(tx, c, productId.ToString(), "Product"); OperationsDb.Active(product);
            var bom = await OperationsDb.NodeAsync(tx, c, bomVersionId.ToString(), "BomVersion");
            if ((string)bom["productId"] != productId.ToString() || (string)bom["unit"] != (string)product["unit"])
                throw new InventoryException(422, "BOM must belong to the selected product and match its unit.");
            var q = OperationsDb.Micros(quantity); OperationsDb.Whole(q, (string)product["unit"]);
            var id = Guid.NewGuid().ToString();
            await (await tx.RunAsync("""
                MATCH (c:Company {id:$c}), (b:BomVersion {id:$bom, companyId:$c})
                CREATE (c)-[:HAS_PRODUCTION_ORDER]->(o:ProductionOrder {id:$id, companyId:$c, productId:$pid,
                    bomVersionId:$bom, quantityMicros:$q, unit:b.unit, status:'Draft', createdBy:$uid, createdAt:datetime(), updatedAt:datetime()})
                CREATE (o)-[:USES_BOM]->(b)
                """, new { c, id, pid = productId.ToString(), bom = bomVersionId.ToString(), q, uid })).ConsumeAsync();
            await OperationsDb.InvalidateAsync(tx,c);
            return await DocumentAsync(tx, c, id, "ProductionOrder");
        });

    public Task<Dictionary<string, object>> CompleteProductionAsync(string uid, Guid cid, Guid orderId, Guid warehouseId,
        string batchCode, IReadOnlyList<AllocationInput> allocations)
        => RunAsync(uid, cid, ProductionRoles, async (tx, c) =>
        {
            var id = orderId.ToString();
            var order = await OperationsDb.NodeAsync(tx, c, id, "ProductionOrder");
            if ((string)order["status"] == "Completed") return await DocumentAsync(tx, c, id, "ProductionOrder");
            if ((string)order["status"] != "Draft") throw new InventoryException(409, "Only draft production can be completed.");
            var warehouse = await OperationsDb.NodeAsync(tx, c, warehouseId.ToString(), "Warehouse"); OperationsDb.Active(warehouse);
            var product = await OperationsDb.NodeAsync(tx, c, (string)order["productId"], "Product"); OperationsDb.Active(product);
            if (allocations.Count is < 1 or > 100 || allocations.Select(a => (a.BatchId, a.WarehouseId)).Distinct().Count() != allocations.Count)
                throw new InventoryException(422, "Provide 1–100 unique batch/warehouse allocations.");
            var requirements = await (await tx.RunAsync("""
                MATCH (:BomVersion {id:$bom, companyId:$c})-[:HAS_LINE]->(l:BomLine {companyId:$c}) RETURN properties(l) AS item
                """, new { c, bom = (string)order["bomVersionId"] })).ToListAsync(r => r["item"].As<Dictionary<string, object>>());
            var expected = new Dictionary<string, long>();
            foreach (var requirement in requirements)
            {
                decimal amount = Convert.ToInt64(requirement["quantityMicros"]) / (decimal)InventoryStore.QuantityScale * Convert.ToInt64(order["quantityMicros"]);
                if (amount > long.MaxValue || amount != decimal.Truncate(amount)) throw new InventoryException(422, "BOM quantity cannot be represented exactly at this production quantity.");
                expected[(string)requirement["productId"]] = (long)amount;
            }
            if (expected.Count == 0) throw new InventoryException(409, "BOM has no components.");
            var totals = new Dictionary<string, decimal>();
            var lines = new List<Dictionary<string, object>>();
            foreach (var allocation in allocations)
            {
                var batch = await OperationsDb.NodeAsync(tx, c, allocation.BatchId.ToString(), "Batch");
                var pid = (string)batch["productId"];
                if (!expected.ContainsKey(pid)) throw new InventoryException(422, "Allocation contains a component not required by the BOM.");
                var requirement = requirements.Single(l => (string)l["productId"] == pid);
                if ((string)batch["unit"] != (string)requirement["unit"]) throw new InventoryException(422, "Component unit does not match the BOM snapshot.");
                var q = OperationsDb.Micros(allocation.Quantity);
                totals[pid] = totals.GetValueOrDefault(pid) + q;
                lines.Add(new() { ["batchId"] = allocation.BatchId.ToString(), ["warehouseId"] = allocation.WarehouseId.ToString(), ["quantityMicros"] = q });
            }
            if (expected.Any(e => totals.GetValueOrDefault(e.Key) != e.Value)) throw new InventoryException(422, "All BOM components must be supplied in exactly the required quantities.");
            foreach (var line in lines)
                await MoveAsync(tx, c, uid, id, (string)line["warehouseId"], (string)line["batchId"], (long)line["quantityMicros"], "ProductionConsumption");
            var outputId = Guid.NewGuid().ToString();
            await (await tx.RunAsync("""
                MATCH (c:Company {id:$c}), (o:ProductionOrder {id:$id, companyId:$c}),
                    (p:Product {id:o.productId, companyId:$c}), (w:Warehouse {id:$wid, companyId:$c})
                CREATE (c)-[:HAS_BATCH]->(b:Batch {id:$bid, companyId:$c, productId:p.id, batchCode:$code,
                    tenantKey:$c+':'+$code, quantityCreatedMicros:o.quantityMicros, unit:o.unit, qualityStatus:'Approved', createdAt:datetime()})
                CREATE (b)-[:OF_PRODUCT]->(p), (o)-[:PRODUCED]->(b)
                CREATE (w)-[:HAS_BALANCE]->(s:StockBalance {tenantKey:$c+':'+w.id+':'+b.id, companyId:$c, warehouseId:w.id,
                    batchId:b.id, productId:p.id, unit:o.unit, availableMicros:o.quantityMicros, blockedMicros:0, updatedAt:datetime()})
                CREATE (s)-[:FOR_BATCH]->(b)
                CREATE (m:StockMovement {id:randomUUID(), companyId:$c, warehouseId:w.id, batchId:b.id, productId:p.id,
                    documentId:$id, type:'ProductionOutput', quantityMicros:o.quantityMicros, unit:o.unit, actorUserId:$uid, createdAt:datetime()})
                CREATE (m)-[:FOR_BATCH]->(b)
                SET o.status='Completed', o.completedAt=datetime(), o.updatedAt=datetime(), o.outputBatchId=b.id, o.destinationWarehouseId=w.id
                WITH o,b UNWIND $lines AS line MATCH (input:Batch {id:line.batchId, companyId:$c})
                CREATE (o)-[:CONSUMED {quantityMicros:line.quantityMicros, warehouseId:line.warehouseId}]->(input)
                MERGE (b)-[d:DERIVED_FROM]->(input) SET d.quantityMicros=coalesce(d.quantityMicros,0)+line.quantityMicros
                """, new { c, id, wid = warehouseId.ToString(), bid = outputId, code = batchCode.Trim().ToUpperInvariant(), uid, lines })).ConsumeAsync();
            await OperationsDb.EventAsync(tx, c, uid, id, "production_completed", new { outputBatchId = outputId, consumptions = lines, quantityMicros = order["quantityMicros"], productId = order["productId"], unit=order["unit"] });
            return await DocumentAsync(tx, c, id, "ProductionOrder");
        });
}

using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    public Task<long> TraceVersionAsync(string uid, Guid cid, Guid batchId)
        => RunAsync(uid, cid, null, async (tx, c) =>
        {
            await OperationsDb.NodeAsync(tx, c, batchId.ToString(), "Batch");
            var rows = await (await tx.RunAsync("MATCH (c:Company {id:$c}) RETURN coalesce(c.graphVersion,0) AS version", new { c })).ToListAsync();
            return rows[0]["version"].As<long>();
        });

    public Task<Dictionary<string, object>> TraceAsync(string uid, Guid cid, Guid rootId, bool upstream, int maxDepth, int maxNodes)
        => RunAsync(uid, cid, null, (tx, c) => TraceCoreAsync(tx, c, rootId.ToString(), upstream, maxDepth, maxNodes));

    private static async Task<Dictionary<string, object>> TraceCoreAsync(IAsyncQueryRunner tx, string c, string rootId,
        bool upstream, int maxDepth, int maxNodes)
    {
        var root = await OperationsDb.NodeAsync(tx, c, rootId, "Batch");
        static Dictionary<string, object> Node(Dictionary<string, object> raw) => new()
        {
            ["id"] = raw["id"], ["batchCode"] = raw["batchCode"], ["productId"] = raw["productId"],
            ["unit"] = raw["unit"], ["qualityStatus"] = raw["qualityStatus"],
            ["potentiallyImpactedQuantity"] = Convert.ToInt64(raw["quantityCreatedMicros"]) / (decimal)InventoryStore.QuantityScale
        };
        var nodes = new Dictionary<string, Dictionary<string, object>> { [rootId] = Node(root) };
        var edges = new Dictionary<string, object>();
        var frontier = new List<string> { rootId }; var truncated = false;
        for (var depth = 0; frontier.Count > 0; depth++)
        {
            var filter = upstream ? "output.id IN $frontier" : "input.id IN $frontier";
            var next = upstream ? "input" : "output";
            var rows = await (await tx.RunAsync($$"""
                MATCH (output:Batch {companyId:$c})-[:DERIVED_FROM]->(input:Batch {companyId:$c})
                WHERE {{filter}}
                RETURN DISTINCT output.id AS source, input.id AS target, properties({{next}}) AS item
                ORDER BY source, target LIMIT 4001
                """, new { c, frontier })).ToListAsync();
            if (rows.Count > 4000) { truncated = true; rows = rows.Take(4000).ToList(); }
            var nextFrontier = new List<string>();
            foreach (var row in rows)
            {
                var raw = row["item"].As<Dictionary<string, object>>(); var id = (string)raw["id"];
                if (!nodes.ContainsKey(id))
                {
                    if (depth >= maxDepth || nodes.Count >= maxNodes) { truncated = true; continue; }
                    nodes[id] = Node(raw); nextFrontier.Add(id);
                }
                var source = row["source"].As<string>(); var target = row["target"].As<string>();
                if (edges.Count >= 4000 && !edges.ContainsKey(source+target)) { truncated = true; continue; }
                edges[source+target] = new { source, target, type = "DERIVED_FROM" };
            }
            frontier = nextFrontier;
        }
        var ids = nodes.Keys.ToList();
        var balances = await (await tx.RunAsync("""
            MATCH (s:StockBalance {companyId:$c}) WHERE s.batchId IN $ids
            MATCH (w:Warehouse {id:s.warehouseId, companyId:$c})
            RETURN {warehouseId:w.id, warehouseName:w.name, batchId:s.batchId, unit:s.unit,
                availableQuantity:s.availableMicros/1000000.0, blockedQuantity:s.blockedMicros/1000000.0} AS item
            ORDER BY w.id, s.batchId
            """, new { c, ids })).ToListAsync(r => r["item"].As<Dictionary<string, object>>());
        var shipments = await (await tx.RunAsync("""
            MATCH (s:Shipment {companyId:$c})-[:HAS_LINE]->(l:ShipmentLine {companyId:$c})
            WHERE l.batchId IN $ids AND s.status IN ['Dispatched','Delivered']
            RETURN {shipmentId:s.id, batchId:l.batchId, quantity:l.quantityMicros/1000000.0,
                unit:l.unit, status:s.status, recipientId:s.recipientId, recipientName:s.recipientName} AS item
            ORDER BY s.id, l.id
            """, new { c, ids })).ToListAsync(r => r["item"].As<Dictionary<string, object>>());
        return new()
        {
            ["rootBatchId"] = rootId, ["rootBatch"] = nodes[rootId], ["scope"] = "CurrentCompany", ["isPotentialImpact"] = true,
            ["direction"] = upstream ? "Upstream" : "Downstream", ["truncated"] = truncated,
            ["maxDepth"] = maxDepth, ["maxNodes"] = maxNodes,
            ["impactedBatches"] = nodes.Where(n => n.Key != rootId).Select(n => n.Value).ToList(),
            ["inventory"] = balances, ["shipments"] = shipments,
            ["graph"] = new { nodes = nodes.Values.ToList(), edges = edges.Values.ToList() }
        };
    }

    public Task<Dictionary<string, object>> CreateIncidentAsync(string uid, Guid cid, Guid batchId, string reason)
        => RunAsync(uid, cid, QualityRoles, async (tx, c) =>
        {
            await OperationsDb.NodeAsync(tx, c, batchId.ToString(), "Batch");
            var duplicate=await(await tx.RunAsync("""
                MATCH (i:QualityIncident {companyId:$c,batchId:$bid,status:'Open',reason:$reason})
                RETURN i.id AS id ORDER BY i.createdAt,i.id LIMIT 1
                """,new {c,bid=batchId.ToString(),reason})).ToListAsync();
            if(duplicate.Count>0) return await DocumentAsync(tx,c,duplicate[0]["id"].As<string>(),"QualityIncident");
            var id = Guid.NewGuid().ToString();
            await (await tx.RunAsync("""
                MATCH (b:Batch {id:$bid, companyId:$c}) SET b.qualityStatus='Defective'
                CREATE (i:QualityIncident {id:$id, companyId:$c, batchId:$bid, reason:$reason,
                    status:'Open', createdAt:datetime(), updatedAt:datetime(), createdBy:$uid})
                CREATE (i)-[:AFFECTS]->(b)
                """, new { c, id, bid = batchId.ToString(), reason, uid })).ConsumeAsync();
            var metadata = await BatchMetadataAsync(tx,c,batchId.ToString());
            metadata["reason"] = reason;
            await OperationsDb.EventAsync(tx, c, uid, id, "quality_incident_created", metadata);
            await PropagateQualityAsync(tx,c,batchId.ToString(),id);
            return await DocumentAsync(tx, c, id, "QualityIncident");
        });

    public Task<Dictionary<string, object>> BlockImpactAsync(string uid, Guid cid, Guid batchId)
        => RunAsync(uid, cid, QualityRoles, async (tx, c) =>
        {
            // Never use cached/limited results to decide which stock must be blocked.
            var result = await TraceCoreAsync(tx, c, batchId.ToString(), false, 10, 1000);
            if ((bool)result["truncated"]) throw new InventoryException(409, "Impact exceeds safety limits; no stock was blocked. Review the full graph first.");
            var affected = ((List<Dictionary<string, object>>)result["impactedBatches"]).Select(n => (string)n["id"])
                .Prepend(batchId.ToString()).ToList();
            var changes=await(await tx.RunAsync("""
                MATCH (b:Batch {companyId:$c}) WHERE b.id IN $affected
                RETURN count(CASE WHEN b.qualityStatus='Approved' OR EXISTS {
                    MATCH (s:StockBalance {companyId:$c,batchId:b.id}) WHERE s.availableMicros>0 } THEN 1 END) AS count
                """,new {c,affected})).ToListAsync();
            if(changes[0]["count"].As<long>()==0)return new Dictionary<string,object>
                {{"rootBatchId",batchId.ToString()},{"affectedBatchIds",affected},{"blockedBalances",0L}};
            var rows = await (await tx.RunAsync("""
                MATCH (b:Batch {companyId:$c}) WHERE b.id IN $affected
                SET b.qualityStatus=CASE WHEN b.qualityStatus='Defective' THEN 'Defective' ELSE 'Blocked' END
                WITH b MATCH (s:StockBalance {companyId:$c, batchId:b.id}) WHERE s.availableMicros > 0
                WITH b,s,s.availableMicros AS quantity
                SET s.availableMicros=0, s.blockedMicros=s.blockedMicros+quantity, s.updatedAt=datetime()
                CREATE (m:StockMovement {id:randomUUID(), companyId:$c, warehouseId:s.warehouseId, batchId:b.id,
                    productId:b.productId, type:'BlockInventory', quantityMicros:-quantity, blockedChangeMicros:quantity,
                    unit:b.unit, actorUserId:$uid, createdAt:datetime()})
                CREATE (m)-[:FOR_BATCH]->(b)
                RETURN count(m) AS blockedBalances
                """, new { c, uid, affected })).ToListAsync();
            await OperationsDb.EventAsync(tx, c, uid, batchId.ToString(), "inventory_blocked", new { affected });
            return new Dictionary<string, object> { ["rootBatchId"] = batchId.ToString(), ["affectedBatchIds"] = affected,
                ["blockedBalances"] = rows[0]["blockedBalances"].As<long>() };
        });

    public Task<Dictionary<string, object>> DashboardAsync(string uid, Guid cid)
        => RunAsync(uid, cid, null, async (tx, c) =>
        {
            var rows = await (await tx.RunAsync("""
                CALL { MATCH (n:Warehouse {companyId:$c, status:'Active'}) RETURN count(n) AS warehouses }
                CALL { MATCH (n:Batch {companyId:$c}) RETURN count(n) AS batches }
                CALL { MATCH (n:ProductionOrder {companyId:$c, status:'Draft'}) RETURN count(n) AS draftProduction }
                CALL { MATCH (n:Shipment {companyId:$c, status:'Dispatched'}) RETURN count(n) AS dispatchedShipments }
                CALL { MATCH (n:QualityIncident {companyId:$c, status:'Open'}) RETURN count(n) AS openIncidents }
                RETURN {warehouses:warehouses, batches:batches, draftProduction:draftProduction,
                    dispatchedShipments:dispatchedShipments, openIncidents:openIncidents} AS item
                """, new { c })).ToListAsync();
            return rows[0]["item"].As<Dictionary<string, object>>();
        });

    public Task<long> CompanyVersionAsync(string uid, Guid cid) => RunAsync(uid, cid, null, async (tx,c) =>
    {
        var rows = await (await tx.RunAsync("MATCH (n:Company {id:$c}) RETURN coalesce(n.graphVersion,0) AS version",new { c })).ToListAsync();
        return rows[0]["version"].As<long>();
    });
}

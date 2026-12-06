using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    public Task<Dictionary<string, object>> CreateShipmentAsync(string uid, Guid cid, Guid warehouseId, Guid recipientId, IReadOnlyList<ShipmentInput> input)
        => RunAsync(uid, cid, LogisticsRoles, async (tx, c) =>
        {
            var warehouse = await OperationsDb.NodeAsync(tx, c, warehouseId.ToString(), "Warehouse"); OperationsDb.Active(warehouse);
            var recipient = await OperationsDb.NodeAsync(tx, c, recipientId.ToString(), "ExternalPartner"); OperationsDb.Active(recipient);
            if ((string)recipient["partnerType"] is not ("Customer" or "Both")) throw new InventoryException(422, "Recipient must be a customer.");
            if (input.Count is < 1 or > 100 || input.Select(l => l.BatchId).Distinct().Count() != input.Count)
                throw new InventoryException(422, "Provide 1–100 unique batch lines.");
            var lines = new List<Dictionary<string, object>>();
            foreach (var line in input)
            {
                var batch = await OperationsDb.NodeAsync(tx, c, line.BatchId.ToString(), "Batch");
                var q = OperationsDb.Micros(line.Quantity); OperationsDb.Whole(q, (string)batch["unit"]);
                lines.Add(new() { ["id"] = Guid.NewGuid().ToString(), ["batchId"] = line.BatchId.ToString(), ["productId"] = batch["productId"],
                    ["quantityMicros"] = q, ["unit"] = batch["unit"], ["lineNumber"] = lines.Count+1 });
            }
            var id = Guid.NewGuid().ToString();
            await (await tx.RunAsync("""
                MATCH (c:Company {id:$c}), (w:Warehouse {id:$wid, companyId:$c}), (recipient:ExternalPartner {id:$recipientId, companyId:$c})
                CREATE (c)-[:HAS_SHIPMENT]->(s:Shipment {id:$id, companyId:$c, warehouseId:$wid, recipientId:$recipientId,
                    recipientName:recipient.name, status:'Draft', createdAt:datetime(), updatedAt:datetime(), createdBy:$uid})
                CREATE (s)-[:SENT_FROM]->(w), (s)-[:SENT_TO]->(recipient)
                WITH s UNWIND $lines AS line MATCH (b:Batch {id:line.batchId, companyId:$c})
                CREATE (s)-[:HAS_LINE]->(l:ShipmentLine) SET l=line, l.companyId=$c
                CREATE (l)-[:FOR_BATCH]->(b)
                """, new { c, id, wid = warehouseId.ToString(), recipientId = recipientId.ToString(), uid, lines })).ConsumeAsync();
            await OperationsDb.InvalidateAsync(tx,c);
            return await DocumentAsync(tx, c, id, "Shipment");
        });

    public Task<Dictionary<string, object>> AdvanceShipmentAsync(string uid, Guid cid, Guid shipmentId, bool deliver)
        => RunAsync(uid, cid, LogisticsRoles, async (tx, c) =>
        {
            var id = shipmentId.ToString();
            var shipment = await OperationsDb.NodeAsync(tx, c, id, "Shipment");
            var status = (string)shipment["status"];
            if (deliver ? status == "Delivered" : status is "Dispatched" or "Delivered") return await DocumentAsync(tx, c, id, "Shipment");
            if (deliver ? status != "Dispatched" : status != "Draft") throw new InventoryException(409, "Invalid shipment status transition.");
            var lines = await (await tx.RunAsync("""
                MATCH (:Shipment {id:$id, companyId:$c})-[:HAS_LINE]->(l:ShipmentLine {companyId:$c})
                RETURN properties(l) AS item ORDER BY l.lineNumber
                """, new { c, id })).ToListAsync(r => r["item"].As<Dictionary<string, object>>());
            if (lines.Count == 0) throw new InventoryException(409, "Shipment has no lines.");
            if (!deliver)
            {
                var recipient = await OperationsDb.NodeAsync(tx, c, (string)shipment["recipientId"], "ExternalPartner"); OperationsDb.Active(recipient);
                if ((string)recipient["partnerType"] is not ("Customer" or "Both")) throw new InventoryException(409, "Recipient is no longer a customer.");
                foreach (var line in lines)
                    await MoveAsync(tx, c, uid, id, (string)shipment["warehouseId"], (string)line["batchId"], Convert.ToInt64(line["quantityMicros"]), "ShipmentDispatched");
            }
            var timeField = deliver ? "deliveredAt" : "dispatchedAt";
            await (await tx.RunAsync($$"""
                MATCH (s:Shipment {id:$id, companyId:$c}) SET s.status=$status, s.{{timeField}}=datetime(), s.updatedAt=datetime()
                """, new { c, id, status = deliver ? "Delivered" : "Dispatched" })).ConsumeAsync();
            foreach (var line in lines)
                line["supplierId"] = (await BatchMetadataAsync(tx,c,(string)line["batchId"]))["supplierId"];
            await OperationsDb.EventAsync(tx, c, uid, id, deliver ? "shipment_delivered" : "shipment_dispatched", new { shipmentId = id, warehouseId = shipment["warehouseId"], recipientId = shipment["recipientId"], lines });
            return await DocumentAsync(tx, c, id, "Shipment");
        });
}

using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    private static async Task<Dictionary<string, object>> BatchMetadataAsync(IAsyncQueryRunner tx, string c, string batchId)
    {
        var batch = await OperationsDb.NodeAsync(tx, c, batchId, "Batch");
        var sources = await (await tx.RunAsync("""
            MATCH (r:GoodsReceipt {companyId:$c})-[:HAS_LINE]->(:GoodsReceiptLine {companyId:$c})
                -[:RECEIVED_BATCH]->(:Batch {id:$batchId,companyId:$c})
            RETURN r.supplierId AS supplierId
            """, new { c, batchId })).ToListAsync();
        return new()
        {
            ["batchId"] = batchId, ["productId"] = batch["productId"], ["unit"] = batch["unit"],
            ["supplierId"] = sources.Count == 0 ? "" : sources[0]["supplierId"].As<string>()
        };
    }

    // Track successful public downstream requests, including cache hits, without advancing graphVersion.
    public async Task RecordImpactAsync(string uid, Guid cid, Guid batchId, int maxDepth, int maxNodes, string cacheStatus)
    {
        await using var session = Session();
        await session.ExecuteWriteAsync(async tx =>
        {
            var c = cid.ToString();
            await OperationsDb.AuthorizeAsync(tx, uid, c);
            var metadata = await BatchMetadataAsync(tx, c, batchId.ToString());
            metadata["maxDepth"] = maxDepth;
            metadata["maxNodes"] = maxNodes;
            metadata["cacheStatus"] = cacheStatus;
            await OperationsDb.EventAsync(tx, c, uid, batchId.ToString(), "impact_analysis_requested", metadata);
        });
    }
}

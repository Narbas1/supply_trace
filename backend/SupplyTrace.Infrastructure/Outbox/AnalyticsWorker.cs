using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Neo4j.Driver;
using SupplyTrace.Infrastructure.Neo4j;
using SupplyTrace.Infrastructure.ClickHouse;

namespace SupplyTrace.Infrastructure.Outbox;

public sealed class AnalyticsWorker(IDriver driver,IOptions<Neo4jOptions> options,AnalyticsClient analytics,
    IConfiguration config,ILogger<AnalyticsWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if(!config.GetValue("ClickHouse:WorkerEnabled",true))return;
        while(!ct.IsCancellationRequested)
        {
            try { await PumpAsync(ct); }
            catch(Exception ex) when(!ct.IsCancellationRequested) {logger.LogWarning("Analytics delivery delayed ({ErrorType}).",ex.GetType().Name);}
            try {await Task.Delay(1000,ct);}catch(OperationCanceledException){break;}
        }
    }
    public async Task PumpAsync(CancellationToken ct)
    {
        await analytics.EnsureSchemaAsync(ct);
        await using var session=driver.AsyncSession(c=>c.WithDatabase(options.Value.Database));
        var lease=Guid.NewGuid().ToString();
        var events=await session.ExecuteWriteAsync(async tx=>await(await tx.RunAsync("""
            MATCH (e:OutboxEvent)
            WHERE (e.status='Pending' AND (e.nextAttemptAt IS NULL OR e.nextAttemptAt<=datetime()))
                OR (e.status='Processing' AND e.leaseUntil<datetime())
            WITH e ORDER BY e.occurredAt,e.id LIMIT 100
            SET e._claim=true REMOVE e._claim
            WITH e WHERE (e.status='Pending' AND (e.nextAttemptAt IS NULL OR e.nextAttemptAt<=datetime()))
                OR (e.status='Processing' AND e.leaseUntil<datetime())
            SET e.status='Processing',e.lease=$lease,e.leaseUntil=datetime()+duration('PT30S'),e.attempts=coalesce(e.attempts,0)+1
            RETURN e.id AS id,e.companyId AS company,e.eventType AS type,toString(e.occurredAt) AS time,
                coalesce(e.entityId,'') AS entity,coalesce(e.actorUserId,'') AS actor,coalesce(e.metadataJson,'{}') AS metadata,
                coalesce(e.supplierId,'') AS supplier,coalesce(e.productId,'') AS product,e.attempts AS attempts
            """,new {lease})).ToListAsync());
        if(events.Count==0)return;
        var ids=events.Select(e=>e["id"].As<string>()).ToList();
        try
        {
            var rows=new List<Dictionary<string,object>>();
            foreach(var e in events)
            {
                var metadata=e["metadata"].As<string>();using var json=JsonDocument.Parse(metadata);var root=json.RootElement;
                string Str(string key)=>root.ValueKind==JsonValueKind.Object&&root.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()!:"";
                long quantity=root.ValueKind==JsonValueKind.Object&&root.TryGetProperty("quantityMicros",out var q)&&q.ValueKind==JsonValueKind.Number&&q.TryGetInt64(out var number)?number:0;
                var stamp=e["time"].As<string>().Split('[')[0];var time=DateTimeOffset.Parse(stamp,CultureInfo.InvariantCulture);
                rows.Add(new(){{"event_id",e["id"].As<string>()},{"company_id",e["company"].As<string>()},{"event_type",e["type"].As<string>()},
                    {"occurred_at",time.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture)},
                    {"entity_id",e["entity"].As<string>()},{"actor_user_id",e["actor"].As<string>()},{"metadata_json",metadata},
                    {"supplier_id",e["supplier"].As<string>() is {Length:>0} supplier?supplier:Str("supplierId")},
                    {"product_id",e["product"].As<string>() is {Length:>0} product?product:Str("productId")},{"quantity_micros",quantity},{"unit",Str("unit")}});
            }
            await analytics.InsertAsync(rows,ct);
            await session.ExecuteWriteAsync(async tx=>await(await tx.RunAsync("""
                MATCH (e:OutboxEvent) WHERE e.id IN $ids AND e.lease=$lease SET e.status='Delivered',e.deliveredAt=datetime()
                REMOVE e.lease,e.leaseUntil,e.lastError
                """,new {ids,lease})).ConsumeAsync());
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            var attempts=events.Max(e=>e["attempts"].As<long>());var delay=Math.Min(300,Math.Pow(2,Math.Min(8,attempts)));
            await session.ExecuteWriteAsync(async tx=>await(await tx.RunAsync("""
                MATCH (e:OutboxEvent) WHERE e.id IN $ids AND e.lease=$lease
                SET e.status='Pending',e.nextAttemptAt=datetime($next),e.lastError=$error REMOVE e.lease,e.leaseUntil
                """,new {ids,lease,next=DateTimeOffset.UtcNow.AddSeconds(delay).ToString("O"),error=ex.GetType().Name})).ConsumeAsync());
            throw;
        }
    }
}

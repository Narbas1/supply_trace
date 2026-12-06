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

public sealed record PumpResult(int Claimed,int Delivered,int DeadLettered);

public class AnalyticsWorker(IDriver driver,IOptions<Neo4jOptions> options,AnalyticsClient analytics,
    IConfiguration config,ILogger<AnalyticsWorker> logger):BackgroundService
{
    private readonly int leaseSeconds=Setting(config,"LeaseSeconds",30,2,300);
    private readonly int retryMax=Setting(config,"RetryMaxSeconds",300,1,3600);
    private readonly int pollMilliseconds=Setting(config,"PollMilliseconds",1000,50,30000);
    private static int Setting(IConfiguration config,string name,int fallback,int min,int max)
    {
        var value=config.GetValue("ClickHouse:"+name,fallback);
        return value>=min&&value<=max?value:throw new InvalidOperationException($"ClickHouse:{name} must be {min}–{max}.");
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if(!config.GetValue("ClickHouse:WorkerEnabled",true))return;
        while(!ct.IsCancellationRequested)
        {
            try {await PumpAsync(ct);}
            catch(Exception ex) when(!ct.IsCancellationRequested)
            {logger.LogWarning("Analytics delivery delayed ({ErrorType}).",ex.GetType().Name);}
            try {await Task.Delay(pollMilliseconds,ct);}catch(OperationCanceledException){break;}
        }
    }

    // A test harness can terminate its OWN process here to verify the INSERT -> acknowledgement crash window.
    // The production worker has no fault-injection configuration or HTTP endpoint.
    protected virtual Task AfterInsertAsync(IReadOnlyList<string> ids,CancellationToken ct)=>Task.CompletedTask;

    public async Task<PumpResult> PumpAsync(CancellationToken ct)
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
            SET e.status='Processing',e.lease=$lease,e.leaseUntil=datetime()+duration({seconds:$leaseSeconds}),
                e.attempts=coalesce(e.attempts,0)+1
            RETURN e.id AS id,e.companyId AS company,e.eventType AS type,toString(e.occurredAt) AS time,
                coalesce(e.entityId,'') AS entity,coalesce(e.actorUserId,'') AS actor,coalesce(e.metadataJson,'{}') AS metadata,
                coalesce(e.supplierId,'') AS supplier,coalesce(e.productId,'') AS product,e.attempts AS attempts
            """,new {lease,leaseSeconds})).ToListAsync());
        if(events.Count==0)return new(0,0,0);
        var rows=new List<Dictionary<string,object>>();var ids=new List<string>();var deadLetters=0;
        foreach(var e in events)
        {
            try {rows.Add(Row(e));ids.Add(e["id"].As<string>());}
            catch(Exception ex) when(ex is JsonException or FormatException or InvalidDataException or InvalidCastException or OverflowException)
            {
                await session.ExecuteWriteAsync(async tx=>await(await tx.RunAsync("""
                    MATCH (e:OutboxEvent {id:$id,status:'Processing',lease:$lease})
                    SET e.status='DeadLetter',e.deadLetteredAt=datetime(),e.lastError=$error
                    REMOVE e.lease,e.leaseUntil,e.nextAttemptAt
                    """,new {id=e["id"].As<string>(),lease,error=ex.GetType().Name})).ConsumeAsync());
                deadLetters++;
                logger.LogWarning("One analytics event quarantined ({ErrorType}); the remaining batch continues.",ex.GetType().Name);
            }
        }
        if(rows.Count==0)return new(events.Count,0,deadLetters);
        try
        {
            await analytics.InsertAsync(rows,ct);
            await AfterInsertAsync(ids,ct);
            await session.ExecuteWriteAsync(async tx=>await(await tx.RunAsync("""
                MATCH (e:OutboxEvent) WHERE e.id IN $ids AND e.status='Processing' AND e.lease=$lease
                SET e.status='Delivered',e.deliveredAt=datetime()
                REMOVE e.lease,e.leaseUntil,e.lastError,e.nextAttemptAt
                """,new {ids,lease})).ConsumeAsync());
            return new(events.Count,ids.Count,deadLetters);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            var attempts=events.Max(e=>e["attempts"].As<long>());
            var delay=Math.Min(retryMax,Math.Pow(2,Math.Min(16,attempts)));
            await session.ExecuteWriteAsync(async tx=>await(await tx.RunAsync("""
                MATCH (e:OutboxEvent) WHERE e.id IN $ids AND e.status='Processing' AND e.lease=$lease
                SET e.status='Pending',e.nextAttemptAt=datetime($next),e.lastError=$error REMOVE e.lease,e.leaseUntil
                """,new {ids,lease,next=DateTimeOffset.UtcNow.AddSeconds(delay).ToString("O"),error=ex.GetType().Name})).ConsumeAsync());
            throw;
        }
    }

    private static Dictionary<string,object> Row(IRecord e)
    {
        var id=Guid.Parse(e["id"].As<string>());var company=Guid.Parse(e["company"].As<string>());
        var metadata=e["metadata"].As<string>();using var json=JsonDocument.Parse(metadata);var root=json.RootElement;
        var eventType=e["type"].As<string>();
        if(root.ValueKind!=JsonValueKind.Object && !(root.ValueKind==JsonValueKind.Array&&eventType=="goods_received"))
            throw new InvalidDataException("Event metadata must be an object or a legacy receipt array.");
        if(root.ValueKind==JsonValueKind.Object && root.TryGetProperty("schemaVersion",out var version) &&
            (version.ValueKind!=JsonValueKind.Number || !version.TryGetInt32(out var schema) || schema!=1))
            throw new InvalidDataException("Unsupported event schema version.");
        string Str(string key)
        {
            if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty(key,out var value)||value.ValueKind==JsonValueKind.Null)return "";
            return value.ValueKind==JsonValueKind.String?value.GetString()!:throw new InvalidDataException("Invalid text field.");
        }
        long quantity=0;
        if(root.ValueKind==JsonValueKind.Object&&root.TryGetProperty("quantityMicros",out var q)&&
            (q.ValueKind!=JsonValueKind.Number||!q.TryGetInt64(out quantity)))throw new InvalidDataException("Invalid fixed-point quantity.");
        static void QuantityLine(JsonElement line)
        {
            if(line.ValueKind!=JsonValueKind.Object || !line.TryGetProperty("productId",out var product) || product.ValueKind!=JsonValueKind.String ||
                !Guid.TryParse(product.GetString(),out _) || !line.TryGetProperty("unit",out var unit) || unit.ValueKind!=JsonValueKind.String ||
                string.IsNullOrWhiteSpace(unit.GetString()) || !line.TryGetProperty("quantityMicros",out var amount) || amount.ValueKind!=JsonValueKind.Number ||
                !amount.TryGetInt64(out var number) || number<=0)throw new InvalidDataException("Incomplete analytical quantity line.");
        }
        if(eventType=="production_completed")QuantityLine(root);
        if(eventType=="goods_received")
        {
            var lines=root.ValueKind==JsonValueKind.Array?root:
                root.TryGetProperty("lines",out var receiptLines)?receiptLines:throw new InvalidDataException("Receipt lines are missing.");
            if(lines.ValueKind!=JsonValueKind.Array || lines.GetArrayLength()==0)throw new InvalidDataException("Receipt lines are empty.");
            foreach(var line in lines.EnumerateArray())QuantityLine(line);
        }
        var time=DateTimeOffset.Parse(e["time"].As<string>().Split('[')[0],CultureInfo.InvariantCulture);
        return new()
        {
            ["event_id"]=id.ToString(),["company_id"]=company.ToString(),["event_type"]=eventType,
            ["occurred_at"]=time.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture),
            ["entity_id"]=e["entity"].As<string>(),["actor_user_id"]=e["actor"].As<string>(),["metadata_json"]=metadata,
            ["supplier_id"]=e["supplier"].As<string>() is {Length:>0} supplier?supplier:Str("supplierId"),
            ["product_id"]=e["product"].As<string>() is {Length:>0} product?product:Str("productId"),
            ["quantity_micros"]=quantity,["unit"]=Str("unit")
        };
    }
}

using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace SupplyTrace.Infrastructure.ClickHouse;

public sealed class AnalyticsUnavailableException(string message):Exception(message);

public sealed class AnalyticsClient : IDisposable
{
    public const int ReportLimit=10000;
    public static string[] Columns(string report)=>report switch
    {
        "overview"=>["event_type","events"],
        "receipts"=>["day","product_id","unit","quantity"],
        "production"=>["day","product_id","unit","orders","quantity"],
        "shipments"=>["day","event_type","shipments"],
        "quality"=>["day","supplier_id","product_id","event_type","events"],
        "delivery-times" or "recall-times"=>["entity_id","duration_seconds","average_duration_seconds"],
        "dashboard"=>["companiesRegistered","warehousesCreated","productsCreated","receipts","productionOrders","shipmentsDispatched",
            "shipmentsDelivered","qualityIncidents","impactAnalyses","recallsStarted","recallsResolved"],
        _=>throw new ArgumentException("Unknown analytics report.")
    };
    private readonly HttpClient http;
    private readonly string url;
    private readonly string database;
    private readonly SemaphoreSlim schemaLock=new(1,1);
    private bool initialized;
    public AnalyticsClient(IConfiguration config)
    {
        url=(config["ClickHouse:Url"]??"http://localhost:8123").TrimEnd('/');
        database=config["ClickHouse:Database"]??"supplytrace";
        if(!Regex.IsMatch(database,"^[A-Za-z_][A-Za-z0-9_]*$")) throw new InvalidOperationException("Invalid ClickHouse database name.");
        http=new HttpClient {Timeout=TimeSpan.FromSeconds(10)};
        var user=config["ClickHouse:Username"]??"default";var pass=config["ClickHouse:Password"]??"";
        http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(user+":"+pass)));
    }
    private async Task<string> ExecuteAsync(string sql,Dictionary<string,string>? parameters=null,CancellationToken ct=default)
    {
        var endpoint=url+"/?"+string.Join('&',(parameters??new()).Select(p=>"param_"+p.Key+"="+Uri.EscapeDataString(p.Value)));
        try
        {
            using var response=await http.PostAsync(endpoint,new StringContent(sql,Encoding.UTF8,"text/plain"),ct);
            if(!response.IsSuccessStatusCode)throw new AnalyticsUnavailableException("ClickHouse query failed (HTTP "+(int)response.StatusCode+").");
            return await response.Content.ReadAsStringAsync(ct);
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException)
        {throw new AnalyticsUnavailableException("ClickHouse is unavailable; operational data is unaffected.");}
    }
    public async Task EnsureSchemaAsync(CancellationToken ct=default)
    {
        if(initialized)return;
        await schemaLock.WaitAsync(ct);
        try
        {
            if(initialized)return;
            var script=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"clickhouse","001_events.sql"),ct);
            foreach(var sql in script.Replace("{database}",database).Split(';',StringSplitOptions.RemoveEmptyEntries).Where(s=>!string.IsNullOrWhiteSpace(s)))
                await ExecuteAsync(sql,ct:ct);
            initialized=true;
        }
        finally {schemaLock.Release();}
    }
    public async Task InsertAsync(IReadOnlyList<Dictionary<string,object>> rows,CancellationToken ct)
    {
        await EnsureSchemaAsync(ct);
        await ExecuteAsync($"INSERT INTO {database}.analytics_events FORMAT JSONEachRow\n"+string.Join('\n',rows.Select(row=>JsonSerializer.Serialize(row))),ct:ct);
    }
    public async Task<bool> PingAsync(CancellationToken ct=default)
    {try {await EnsureSchemaAsync(ct);return (await ExecuteAsync("SELECT 1",ct:ct)).Trim()=="1";}catch(AnalyticsUnavailableException){return false;}}

    public async Task<JsonElement> ReportAsync(Guid companyId,string report,DateTimeOffset from,DateTimeOffset to,
        string? productId=null,string? supplierId=null,string? eventType=null,string granularity="day",bool includeSynthetic=false)
    {
        if(to<=from || (to-from).TotalDays>366)throw new ArgumentException("Choose a positive interval no longer than 366 days.");
        var bucket=granularity switch
        {
            "day"=>"toDate(occurred_at)","week"=>"toStartOfWeek(occurred_at,1)","month"=>"toStartOfMonth(occurred_at)",
            _=>throw new ArgumentException("Granularity must be day, week or month.")
        };
        var scope="company_id={company:UUID} AND occurred_at>={from:DateTime64(3)} AND occurred_at<{to:DateTime64(3)} AND ({event:String}='' OR event_type={event:String}) AND ({synthetic:UInt8}=1 OR NOT JSONExtractBool(metadata_json,'isSynthetic'))";
        static string Match(string product,string supplier)=>
            $"({{product:String}}='' OR {product}={{product:String}}) AND ({{supplier:String}}='' OR {supplier}={{supplier:String}})";
        var lineSupplier="if(JSONExtractString(line,'supplierId')='',supplier_id,JSONExtractString(line,'supplierId'))";
        var lineMatch=Match("JSONExtractString(line,'productId')",lineSupplier);
        // A document counts once. Product and supplier must match the SAME line in multi-product documents.
        var filter=scope+$" AND (({Match("product_id","supplier_id")}) OR arrayExists(line -> ({lineMatch}),event_lines))";
        var lines="if(startsWith(trimLeft(metadata_json),'['),JSONExtractArrayRaw(metadata_json),JSONExtractArrayRaw(metadata_json,'lines'))";
        var table=$"{database}.analytics_events FINAL";
        var query=report switch
        {
            "overview"=>$"SELECT event_type,count() AS events FROM {table} WHERE {filter} GROUP BY event_type ORDER BY event_type",
            "receipts"=>$"SELECT {bucket} AS day, JSONExtractString(line,'productId') AS product_id, JSONExtractString(line,'unit') AS unit, sum(JSONExtractInt(line,'quantityMicros'))/1000000.0 AS quantity FROM {table} ARRAY JOIN event_lines AS line WHERE {scope} AND ({lineMatch}) AND event_type='goods_received' GROUP BY day,product_id,unit ORDER BY day,product_id,unit",
            "production"=>$"SELECT {bucket} AS day,product_id,unit,count() AS orders,sum(quantity_micros)/1000000.0 AS quantity FROM {table} WHERE {filter} AND event_type='production_completed' GROUP BY day,product_id,unit ORDER BY day,product_id,unit",
            "shipments"=>$"SELECT {bucket} AS day,event_type,count() AS shipments FROM {table} WHERE {filter} AND event_type IN ('shipment_dispatched','shipment_delivered') GROUP BY day,event_type ORDER BY day,event_type",
            "quality"=>$"SELECT {bucket} AS day,supplier_id,product_id,event_type,count() AS events FROM {table} WHERE {filter} AND event_type IN ('quality_incident_created','recall_started','recall_resolved','impact_analysis_requested') GROUP BY day,supplier_id,product_id,event_type ORDER BY day,supplier_id,product_id,event_type",
            "delivery-times"=>$"SELECT entity_id, dateDiff('second',minIf(occurred_at,event_type='shipment_dispatched'),maxIf(occurred_at,event_type='shipment_delivered')) AS duration_seconds,avg(duration_seconds) OVER () AS average_duration_seconds FROM {table} WHERE {filter} AND event_type IN ('shipment_dispatched','shipment_delivered') GROUP BY entity_id HAVING countIf(event_type='shipment_dispatched')>0 AND countIf(event_type='shipment_delivered')>0 ORDER BY entity_id",
            "recall-times"=>$"SELECT entity_id,dateDiff('second',minIf(occurred_at,event_type='recall_started'),maxIf(occurred_at,event_type='recall_resolved')) AS duration_seconds,avg(duration_seconds) OVER () AS average_duration_seconds FROM {table} WHERE {filter} AND event_type IN ('recall_started','recall_resolved') GROUP BY entity_id HAVING countIf(event_type='recall_started')>0 AND countIf(event_type='recall_resolved')>0 ORDER BY entity_id",
            "dashboard"=>$"""
                SELECT countIf(event_type='company_registered') AS companiesRegistered,
                    countIf(event_type='warehouse_created') AS warehousesCreated,
                    countIf(event_type='product_created') AS productsCreated,
                    countIf(event_type='goods_received') AS receipts,
                    countIf(event_type='production_completed') AS productionOrders,
                    countIf(event_type='shipment_dispatched') AS shipmentsDispatched,
                    countIf(event_type='shipment_delivered') AS shipmentsDelivered,
                    countIf(event_type='quality_incident_created') AS qualityIncidents,
                    countIf(event_type='impact_analysis_requested') AS impactAnalyses,
                    countIf(event_type='recall_started') AS recallsStarted,
                    countIf(event_type='recall_resolved') AS recallsResolved
                FROM {table} WHERE {filter}
                """,
            _=>throw new ArgumentException("Unknown analytics report.")
        };
        await EnsureSchemaAsync();
        query="WITH "+lines+" AS event_lines "+query+$" LIMIT {ReportLimit+1} FORMAT JSONEachRow";
        var data=await ExecuteAsync(query,new(){{"company",companyId.ToString()},{"from",from.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture)},
            {"to",to.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture)},{"product",productId??""},{"supplier",supplierId??""},{"event",eventType??""},{"synthetic",includeSynthetic?"1":"0"}});
        var integerColumns=new HashSet<string>{"events","orders","shipments","duration_seconds","companiesRegistered","warehousesCreated","productsCreated",
            "receipts","productionOrders","shipmentsDispatched","shipmentsDelivered","qualityIncidents","impactAnalyses","recallsStarted","recallsResolved"};
        var rows=data.Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(line=>
        {
            var row=JsonNode.Parse(line)!.AsObject();
            foreach(var name in integerColumns)
                if(row[name] is JsonValue value && value.TryGetValue<string>(out var text) && long.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out var number))row[name]=number;
            return JsonSerializer.SerializeToElement(row);
        }).ToList();
        return JsonSerializer.SerializeToElement(new {report,from,to,companyId,granularity,productId,supplierId,eventType,includeSynthetic,
            items=rows.Take(ReportLimit),limit=ReportLimit,truncated=rows.Count>ReportLimit,isEventuallyConsistent=true});
    }
    public void Dispose(){http.Dispose();schemaLock.Dispose();}
}

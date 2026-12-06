using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using SupplyTrace.Infrastructure.Neo4j;

namespace SupplyTrace.Infrastructure.Redis;

public sealed class QueryCache : IDisposable
{
    private readonly Lazy<Task<ConnectionMultiplexer>> connection;
    private readonly bool enabled;
    private readonly int ttl;
    private readonly ILogger<QueryCache> logger;
    public QueryCache(IConfiguration configuration, ILogger<QueryCache> logger)
    {
        this.logger = logger;
        enabled = configuration.GetValue("Redis:Enabled", true);
        ttl = configuration.GetValue("Redis:TtlSeconds", 60);
        if (ttl is < 1 or > 300) throw new InvalidOperationException("Redis:TtlSeconds must be 1–300.");
        var config = ConfigurationOptions.Parse(configuration["Redis:Configuration"] ?? "localhost:6379");
        config.AbortOnConnectFail = false; config.ConnectTimeout = 750; config.ConnectRetry = 0;
        config.AsyncTimeout = 750; config.BacklogPolicy = BacklogPolicy.FailFast;
        connection = new(() => ConnectionMultiplexer.ConnectAsync(config));
    }

    public async Task<(JsonObject Data, string Status)> ReadAsync(string key, Func<Task<Dictionary<string, object>>> factory)
    {
        IDatabase? db = null;
        if (enabled)
        {
            try
            {
                var mux = await connection.Value;
                if (mux.IsConnected)
                {
                    db = mux.GetDatabase();
                    var cached = await db.StringGetAsync(key);
                    if (cached.HasValue && JsonNode.Parse(cached.ToString()) is JsonObject hit)
                        return Decorate(hit, "HIT");
                }
            }
            catch (Exception ex) when (ex is RedisException or JsonException)
            { logger.LogWarning("Redis cache read unavailable ({ErrorType}); using Neo4j.", ex.GetType().Name); }
        }
        var data = JsonSerializer.SerializeToNode(await factory(),PublicJson.Options)!.AsObject();
        var status = db is null ? "BYPASS" : "MISS";
        if (db is not null)
        {
            try { await db.StringSetAsync(key, data.ToJsonString(), TimeSpan.FromSeconds(ttl)); }
            catch (RedisException) { status = "BYPASS"; logger.LogWarning("Redis cache write unavailable; returning Neo4j result."); }
        }
        return Decorate(data, status);
    }

    private static (JsonObject, string) Decorate(JsonObject data, string status)
    { data["cache"] = new JsonObject { ["status"] = status }; return (data, status); }

    public async Task<bool> PingAsync()
    {
        if(!enabled)return false;
        try {var mux=await connection.Value;if(!mux.IsConnected)return false;await mux.GetDatabase().PingAsync();return true;}
        catch(RedisException){return false;}
    }
    public void Dispose()
    {
        if (connection.IsValueCreated)
            _ = connection.Value.ContinueWith(task => { if (task.IsCompletedSuccessfully) task.Result.Dispose(); }, TaskScheduler.Default);
    }
}

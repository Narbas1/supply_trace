using System.Text.Json;
using System.Text.Json.Serialization;

namespace SupplyTrace.Infrastructure.Neo4j;

// Storage keys and fixed-point quantities never form part of the HTTP contract.
public sealed class PublicDictionaryConverter : JsonConverter<Dictionary<string, object>>
{
    private static readonly HashSet<string> Internal = ["tenantKey","normalizedEmail","passwordHash","tokenHash","dedupKey",
        "graphVersion","bomCounter","senderReservationKey","receiverReservationKey","lease","leaseUntil","metadataJson"];
    public override Dictionary<string, object>? Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        => throw new NotSupportedException("Public dictionaries are response-only.");
    public override void Write(Utf8JsonWriter writer,Dictionary<string, object> value,JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach(var (key,item) in value)
        {
            if(Internal.Contains(key)||key.StartsWith('_'))continue;
            if(key=="quantity" && item is null)continue;
            if(key.EndsWith("Micros",StringComparison.Ordinal))
            {
                var name=key switch {"availableMicros"=>"availableQuantity","blockedMicros"=>"blockedQuantity",_=>key[..^6]};
                if(item is not null && !value.ContainsKey(name))writer.WriteNumber(name,Convert.ToDecimal(item)/InventoryStore.QuantityScale);
                continue;
            }
            writer.WritePropertyName(key);
            JsonSerializer.Serialize(writer,item,options);
        }
        writer.WriteEndObject();
    }
}

public static class PublicJson
{
    public static readonly JsonSerializerOptions Options = Create();
    private static JsonSerializerOptions Create()
    {
        var options=new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new PublicDictionaryConverter());
        return options;
    }
}

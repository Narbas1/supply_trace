using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Neo4j.Driver;
using SupplyTrace.Infrastructure.ClickHouse;
using SupplyTrace.Infrastructure.Neo4j;
using SupplyTrace.Infrastructure.Outbox;

// Test-only executable. No production fault flags or debug HTTP routes are added to the API.
try
{
if(Environment.GetEnvironmentVariable("TEST_ISOLATED_DATABASE")!="1")throw new InvalidOperationException("Requires an isolated test database.");
var config=new ConfigurationBuilder().AddEnvironmentVariables().Build();
await using var driver=GraphDatabase.Driver(config["Neo4j:Uri"],AuthTokens.Basic(config["Neo4j:Username"],config["Neo4j:Password"]));
var options=Options.Create(new Neo4jOptions {Uri=config["Neo4j:Uri"]!,Username=config["Neo4j:Username"]!,Password=config["Neo4j:Password"]!,Database=config["Neo4j:Database"]!});
if(args.FirstOrDefault()=="migrate")
{
    await new SchemaMigrator(driver,options).ApplyAsync(args.Length>1?args[1]:null);
    Console.WriteLine("Migrations verified.");return;
}
using var analytics=new AnalyticsClient(config);
var worker=new CheckWorker(driver,options,analytics,config,args.FirstOrDefault()=="crash-after-insert");
Console.WriteLine(JsonSerializer.Serialize(await worker.PumpAsync(CancellationToken.None)));
}
catch(Exception error)
{
    Console.Error.WriteLine(error.Message);
    Environment.ExitCode=1;
}

sealed class CheckWorker(IDriver driver,IOptions<Neo4jOptions> options,AnalyticsClient client,IConfiguration config,bool crash)
    :AnalyticsWorker(driver,options,client,config,NullLogger<AnalyticsWorker>.Instance)
{
    protected override Task AfterInsertAsync(IReadOnlyList<string> ids,CancellationToken ct)
    {
        if(crash){Console.WriteLine("INSERT committed; terminating test worker before acknowledgement.");Environment.Exit(23);}
        return Task.CompletedTask;
    }
}

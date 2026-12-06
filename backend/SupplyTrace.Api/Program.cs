using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SupplyTrace.Infrastructure.Neo4j;
using SupplyTrace.Api.Endpoints;
using SupplyTrace.Api.Authentication;
using Microsoft.OpenApi;
using SupplyTrace.Infrastructure.ClickHouse;
using SupplyTrace.Infrastructure.Outbox;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SupplyTrace.Infrastructure.Redis;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNeo4j(builder.Configuration);
builder.Services.AddSingleton<CompanyWarehouseStore>();
builder.Services.AddSingleton<AuthStore>();
builder.Services.AddSingleton<CatalogStore>();
builder.Services.AddSingleton<InventoryStore>();
builder.Services.AddSingleton<WorkflowStore>();
builder.Services.AddSingleton<QueryCache>();
builder.Services.AddSingleton<SchemaMigrator>();
builder.Services.AddSingleton<AnalyticsClient>();
builder.Services.AddHostedService<AnalyticsWorker>();
builder.Services.AddCors(options=>options.AddDefaultPolicy(policy=>policy.WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>()??["http://localhost:5173"]).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddSupplyTraceAuthentication(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "SupplyTrace API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Įklijuokite prisijungimo metu gautą accessToken be Bearer prefikso."
    });
    options.OperationFilter<SupplyTrace.Api.Configuration.JwtSecurityOperationFilter>();
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});

var app = builder.Build();
app.UseExceptionHandler();
app.Use(async(context,next)=>
{
    try {await next(context);}
    catch(InventoryException ex){await Results.Problem(statusCode:ex.StatusCode,title:ex.Message).ExecuteAsync(context);}
    catch(AnalyticsUnavailableException ex){await Results.Problem(statusCode:503,title:ex.Message).ExecuteAsync(context);}
    catch(ArgumentException ex){await Results.Problem(statusCode:400,title:ex.Message).ExecuteAsync(context);}
});
app.UseCors();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "SupplyTrace API v1"));
}
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

await app.Services.GetRequiredService<SchemaMigrator>().ApplyAsync();
app.MapAuthEndpoints();
app.MapCompanyWarehouseEndpoints();
app.MapCatalogEndpoints();
app.MapInventoryEndpoints();
app.MapWorkflowEndpoints();
app.MapCompletionEndpoints();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapHealthChecks("/health/neo4j");
app.MapGet("/health/ready",async(HealthCheckService health,AnalyticsClient analytics,QueryCache cache)=>
{
    var neo=(await health.CheckHealthAsync()).Status==HealthStatus.Healthy;
    var clickhouse=await analytics.PingAsync();var redis=await cache.PingAsync();
    return Results.Json(new {status=neo&&clickhouse?"ready":"not-ready",neo4j=neo,clickhouse,redis,redisOptional=true},statusCode:neo&&clickhouse?200:503);
});
app.Run();

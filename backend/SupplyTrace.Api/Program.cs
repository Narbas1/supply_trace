using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SupplyTrace.Infrastructure.Neo4j;
using SupplyTrace.Api.Endpoints;
using SupplyTrace.Api.Authentication;
using Microsoft.OpenApi;
using SupplyTrace.Infrastructure.Redis;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNeo4j(builder.Configuration);
builder.Services.AddSingleton<CompanyWarehouseStore>();
builder.Services.AddSingleton<AuthStore>();
builder.Services.AddSingleton<CatalogStore>();
builder.Services.AddSingleton<InventoryStore>();
builder.Services.AddSingleton<WorkflowStore>();
builder.Services.AddSingleton<QueryCache>();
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
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "SupplyTrace API v1"));
}
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Apply the idempotent 002_auth schema before accepting registrations.
await app.Services.GetRequiredService<AuthStore>().EnsureSchemaAsync();
await app.Services.GetRequiredService<CatalogStore>().EnsureSchemaAsync();
await app.Services.GetRequiredService<InventoryStore>().EnsureSchemaAsync();
await app.Services.GetRequiredService<WorkflowStore>().EnsureSchemaAsync();
app.MapAuthEndpoints();
app.MapCompanyWarehouseEndpoints();
app.MapCatalogEndpoints();
app.MapInventoryEndpoints();
app.MapWorkflowEndpoints();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapHealthChecks("/health/neo4j");
app.Run();

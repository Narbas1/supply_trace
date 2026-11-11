using SupplyTrace.Infrastructure.Neo4j;
using SupplyTrace.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNeo4j(builder.Configuration);
builder.Services.AddSingleton<CompanyWarehouseStore>();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.MapCompanyWarehouseEndpoints();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
// Returns 200 when the configured database answers, otherwise 503.
app.MapHealthChecks("/health/neo4j");

app.Run();

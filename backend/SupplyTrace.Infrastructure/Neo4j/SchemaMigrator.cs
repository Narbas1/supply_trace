using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed class SchemaMigrator(IDriver driver, IOptions<Neo4jOptions> options)
{
    public async Task ApplyAsync()
    {
        await using var session = driver.AsyncSession(c => c.WithDatabase(options.Value.Database));
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "migrations"), "*.cypher").Order())
        {
            var script = string.Join("\n", (await File.ReadAllLinesAsync(file)).Where(line => !line.TrimStart().StartsWith("//")));
            foreach (var statement in script.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(s => !string.IsNullOrWhiteSpace(s)))
                await (await session.RunAsync(statement)).ConsumeAsync();
        }
    }
}

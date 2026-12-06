using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed class SchemaMigrator(IDriver driver,IOptions<Neo4jOptions> options)
{
    public async Task ApplyAsync(string? directory=null)
    {
        await using var session=driver.AsyncSession(c=>c.WithDatabase(options.Value.Database));
        await(await session.RunAsync("CREATE CONSTRAINT schema_migration_name IF NOT EXISTS FOR (m:SchemaMigration) REQUIRE m.name IS UNIQUE")).ConsumeAsync();
        foreach(var file in Directory.GetFiles(directory??Path.Combine(AppContext.BaseDirectory,"migrations"),"*.cypher").Order())
        {
            var script=string.Join('\n',(await File.ReadAllLinesAsync(file)).Where(line=>!line.TrimStart().StartsWith("//")).Select(line=>line.TrimEnd())).Trim();
            var checksum=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(script)));
            var name=Path.GetFileName(file);
            var existing=await(await session.RunAsync("MATCH (m:SchemaMigration {name:$name}) WHERE m.appliedAt IS NOT NULL RETURN m.checksum AS checksum",new {name})).ToListAsync();
            if(existing.Count>0){Verify(name,checksum,existing[0]["checksum"].As<string>());continue;}
            var statements=script.Split(';',StringSplitOptions.RemoveEmptyEntries).Where(s=>!string.IsNullOrWhiteSpace(s)).ToList();
            static bool Schema(string sql)=>Regex.IsMatch(sql.TrimStart(),"^(CREATE|DROP) (CONSTRAINT|INDEX)\\b",RegexOptions.IgnoreCase);
            // Neo4j does not allow schema and data changes in one transaction. Schema statements are idempotent.
            foreach(var sql in statements.Where(Schema))await(await session.RunAsync(sql)).ConsumeAsync();
            await session.ExecuteWriteAsync(async tx=>
            {
                var journal=await(await tx.RunAsync("""
                    MERGE (m:SchemaMigration {name:$name}) SET m._lock=true REMOVE m._lock
                    RETURN m.checksum AS checksum,m.appliedAt IS NOT NULL AS applied
                    """,new {name})).ToListAsync();
                if(journal[0]["applied"].As<bool>()){Verify(name,checksum,journal[0]["checksum"].As<string>());return;}
                foreach(var sql in statements.Where(s=>!Schema(s)))await(await tx.RunAsync(sql)).ConsumeAsync();
                await(await tx.RunAsync("""
                    MATCH (m:SchemaMigration {name:$name}) SET m.checksum=$checksum,m.appliedAt=datetime(),m.statementCount=$count
                    """,new {name,checksum,count=statements.Count})).ConsumeAsync();
            });
        }
    }
    private static void Verify(string name,string expected,string actual)
    {if(expected!=actual)throw new InvalidOperationException($"Applied migration {name} has changed. Restore it and add a new migration file.");}
}

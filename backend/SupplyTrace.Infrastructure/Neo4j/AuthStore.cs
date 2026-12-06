using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed class AuthStore(IDriver driver, IOptions<Neo4jOptions> options)
{
    private IAsyncSession Session() => driver.AsyncSession(c => c.WithDatabase(options.Value.Database));

    public async Task EnsureSchemaAsync()
    {
        await using var session = Session();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,
            "migrations", "002_auth.cypher"));
        foreach (var statement in script.Split(';', StringSplitOptions.RemoveEmptyEntries)
                     .Where(statement => !string.IsNullOrWhiteSpace(statement)))
            await (await session.RunAsync(statement)).ConsumeAsync();
    }

    public async Task<bool> RegisterAsync(string id, string email, string name, string passwordHash)
    {
        await using var session = Session();
        try
        {
            await session.ExecuteWriteAsync(async tx =>
                await (await tx.RunAsync("""
                    CREATE (:User {id:$id, email:$email, normalizedEmail:$normalizedEmail,
                        name:$name, passwordHash:$passwordHash, createdAt:datetime()})
                    """, new { id, email, normalizedEmail = email.ToUpperInvariant(), name, passwordHash })).ConsumeAsync());
            return true;
        }
        catch (ClientException ex) when (ex.Code == "Neo.ClientError.Schema.ConstraintValidationFailed")
        { return false; }
    }

    public async Task<Dictionary<string, object>?> FindUserAsync(string value, bool byEmail = false)
    {
        await using var session = Session();
        var result = await session.ExecuteReadAsync(async tx =>
            await (await tx.RunAsync(byEmail
                ? "MATCH (u:User {normalizedEmail:$value}) RETURN properties(u) AS item"
                : "MATCH (u:User {id:$value}) RETURN properties(u) AS item",
                new { value = byEmail ? value.ToUpperInvariant() : value })).ToListAsync());
        return result.Count == 0 ? null : result[0]["item"].As<Dictionary<string, object>>();
    }

    public async Task CreateSessionAsync(string id, string userId, DateTimeOffset expires)
    {
        await using var session = Session();
        await session.ExecuteWriteAsync(async tx => await (await tx.RunAsync("""
            MATCH (u:User {id:$userId})
            CREATE (u)-[:HAS_SESSION]->(:AuthSession {id:$id, revoked:false, expiresAt:datetime($expires)})
            """, new { id, userId, expires = expires.ToString("O") })).ConsumeAsync());
    }

    public async Task<bool> IsSessionActiveAsync(string id, string userId)
    {
        await using var session = Session();
        var rows = await session.ExecuteReadAsync(async tx => await (await tx.RunAsync("""
            MATCH (:User {id:$userId})-[:HAS_SESSION]->(s:AuthSession {id:$id, revoked:false})
            WHERE s.expiresAt > datetime() RETURN s.id
            """, new { id, userId })).ToListAsync());
        return rows.Count == 1;
    }

    public async Task RevokeSessionAsync(string id, string userId)
    {
        await using var session = Session();
        await session.ExecuteWriteAsync(async tx => await (await tx.RunAsync("""
            MATCH (:User {id:$userId})-[:HAS_SESSION]->(s:AuthSession {id:$id})
            SET s.revoked=true
            """, new { id, userId })).ConsumeAsync());
    }

    public async Task<string?> GetRoleAsync(string userId, Guid companyId)
    {
        await using var session = Session();
        var rows = await session.ExecuteReadAsync(async tx => await (await tx.RunAsync("""
            MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(:Company {id:$companyId})
            RETURN coalesce(m.roles,[m.role]) AS roles
            """, new { userId, companyId = companyId.ToString() })).ToListAsync());
        return rows.Count == 0 ? null : WorkflowStore.Roles.FirstOrDefault(rows[0]["roles"].As<List<string>>().Contains);
    }

    public async Task<List<Dictionary<string, object>>> GetCompaniesAsync(string userId)
    {
        await using var session = Session();
        return await session.ExecuteReadAsync(async tx => await (await tx.RunAsync("""
            MATCH (:User {id:$userId})-[m:MEMBER_OF {active:true}]->(c:Company)
            RETURN c { .id, .name, role:m.role,roles:coalesce(m.roles,[m.role]) } AS item ORDER BY c.name, c.id
            """, new { userId })).ToListAsync(r => r["item"].As<Dictionary<string, object>>()));
    }
}

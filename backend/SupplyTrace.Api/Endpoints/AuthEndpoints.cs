using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using SupplyTrace.Api.Authentication;
using SupplyTrace.Infrastructure.Neo4j;

namespace SupplyTrace.Api.Endpoints;

public sealed record RegisterRequest(
    [property: Required, EmailAddress, StringLength(254)] string Email,
    [property: Required, StringLength(128, MinimumLength = 12)] string Password,
    [property: Required, StringLength(200)] string Name);

public sealed record LoginRequest(
    [property: Required, EmailAddress, StringLength(254)] string Email,
    [property: Required, StringLength(128)] string Password);

public static class AuthEndpoints
{
    // Verify a dummy hash for unknown emails to avoid a cheap timing distinction.
    private static readonly PasswordHasher<string> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword("dummy", Guid.NewGuid().ToString());

    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/auth");
        group.MapPost("/register", async (RegisterRequest request, AuthStore store) =>
        {
            var errors = RequestValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var id = Guid.NewGuid().ToString();
            var email = request.Email.Trim();
            if (!await store.RegisterAsync(id, email, request.Name.Trim(), Hasher.HashPassword(id, request.Password)))
                return Results.Problem(statusCode:409, title:"Email is already registered.");
            return Results.Created("/api/v1/auth/me", new { id, email, name = request.Name.Trim() });
        }).RequireRateLimiting("auth");

        group.MapPost("/login", async (LoginRequest request, AuthStore store, TokenService tokens, HttpContext context) =>
        {
            var errors = RequestValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var user = await store.FindUserAsync(request.Email.Trim(), byEmail:true);
            var result = Hasher.VerifyHashedPassword(user?["id"].ToString() ?? "dummy",
                user?["passwordHash"].ToString() ?? DummyHash, request.Password);
            if (user is null || result == PasswordVerificationResult.Failed)
                return Results.Problem(statusCode:401, title:"Invalid email or password.");
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await tokens.IssueAsync((string)user["id"]));
        }).RequireRateLimiting("auth");

        group.MapGet("/me", async (ClaimsPrincipal principal, AuthStore store) =>
        {
            var id = principal.FindFirstValue("sub")!;
            var user = await store.FindUserAsync(id);
            if (user is null) return Results.Unauthorized();
            return Results.Ok(new { id, email = user["email"], name = user["name"],
                companies = await store.GetCompaniesAsync(id) });
        }).RequireAuthorization();

        group.MapPost("/logout", async (ClaimsPrincipal principal, AuthStore store) =>
        {
            await store.RevokeSessionAsync(principal.FindFirstValue("jti")!, principal.FindFirstValue("sub")!);
            return Results.NoContent();
        }).RequireAuthorization();
    }
}

public static class RequestValidation
{
    public static Dictionary<string, string[]> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, true);
        return results.SelectMany(r => r.MemberNames.Select(m => new { Member = m, Message = r.ErrorMessage! }))
            .GroupBy(e => e.Member).ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());
    }
}

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using SupplyTrace.Infrastructure.Neo4j;

namespace SupplyTrace.Api.Authentication;

public sealed class JwtSettings
{
    public string Issuer { get; set; } = "SupplyTrace";
    public string Audience { get; set; } = "SupplyTrace.Client";
    public string SigningKey { get; set; } = "";
    public int LifetimeMinutes { get; set; } = 30;
}

public static class JwtAuthentication
{
    public static void AddSupplyTraceAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection("Jwt").Get<JwtSettings>() ?? new();
        if (Encoding.UTF8.GetByteCount(settings.SigningKey) < 32
            || string.IsNullOrWhiteSpace(settings.Issuer) || string.IsNullOrWhiteSpace(settings.Audience)
            || settings.LifetimeMinutes is < 1 or > 120)
            throw new InvalidOperationException("Configure Jwt:SigningKey (at least 32 UTF-8 bytes), Issuer, Audience and LifetimeMinutes (1–120).");
        services.AddSingleton(settings);
        services.AddSingleton<TokenService>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = settings.Issuer,
                ValidateAudience = true, ValidAudience = settings.Audience,
                ValidateLifetime = true, RequireExpirationTime = true,
                ValidateIssuerSigningKey = true, RequireSignedTokens = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.Zero, NameClaimType = "sub"
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var id = context.Principal?.FindFirstValue("jti");
                    var userId = context.Principal?.FindFirstValue("sub");
                    if (id is null || userId is null || !await context.HttpContext.RequestServices
                        .GetRequiredService<AuthStore>().IsSessionActiveAsync(id, userId))
                        context.Fail("Session is no longer active.");
                }
            };
        });
        services.AddAuthorization();
    }
}

public sealed class TokenService(JwtSettings settings, AuthStore store)
{
    public async Task<object> IssueAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(settings.LifetimeMinutes);
        var sessionId = Guid.NewGuid().ToString();
        await store.CreateSessionAsync(sessionId, userId, expires);
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience,
            [new Claim("sub", userId), new Claim("jti", sessionId)],
            now.UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
                SecurityAlgorithms.HmacSha256));
        return new { accessToken = new JwtSecurityTokenHandler().WriteToken(token),
            tokenType = "Bearer", expiresAt = expires };
    }
}

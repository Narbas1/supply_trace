using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public static class Neo4jServiceExtensions
{
    public static IServiceCollection AddNeo4j(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<Neo4jOptions>()
            .Bind(configuration.GetSection(Neo4jOptions.SectionName))
            .Validate(options => System.Uri.TryCreate(options.Uri, UriKind.Absolute, out var uri)
                && new[] { "neo4j", "neo4j+s", "neo4j+ssc", "bolt", "bolt+s", "bolt+ssc" }
                    .Contains(uri.Scheme), "Neo4j:Uri must be a valid Neo4j connection URI.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Username),
                "Neo4j:Username is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Password),
                "Set Neo4j:Password using user secrets or Neo4j__Password.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Database),
                "Neo4j:Database is required.")
            .ValidateOnStart();

        // One thread-safe driver per application; DI disposes it on shutdown.
        services.AddSingleton<IDriver>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<Neo4jOptions>>().Value;
            return GraphDatabase.Driver(options.Uri,
                AuthTokens.Basic(options.Username, options.Password),
                config => config.WithConnectionTimeout(TimeSpan.FromSeconds(5)));
        });

        services.AddHealthChecks().AddCheck<Neo4jHealthCheck>("neo4j");
        return services;
    }
}

using System.Reflection;
using LedgerApi.Domain;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.System;

public static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", async (AppDbContext dbContext, CancellationToken cancellationToken) =>
        {
            var databaseConnected = await dbContext.Database.CanConnectAsync(cancellationToken);
            return Results.Json(
                new
                {
                    status = databaseConnected ? "Healthy" : "Unhealthy",
                    timestampUtc = DateTime.UtcNow,
                    database = databaseConnected ? "Connected" : "Unavailable"
                },
                statusCode: databaseConnected ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        })
        .WithMetadata(new EndpointCatalogMetadata("Checks API and SQLite database health.", false, true))
        .ExcludeFromDescription();

        endpoints.MapGet("/version", () => Results.Ok(new
        {
            version = "1.0.0",
            commitHash = ResolveCommitHash()
        }))
        .WithMetadata(new EndpointCatalogMetadata("Returns application version and build commit.", false, true))
        .ExcludeFromDescription();

        endpoints.MapGet("/endpoints", (EndpointDataSource endpointDataSource, IWebHostEnvironment environment) =>
        {
            var routes = endpointDataSource.Endpoints
                .OfType<RouteEndpoint>()
                .Where(endpoint => endpoint.RoutePattern.RawText is not null)
                .Where(endpoint => !environment.IsProduction()
                    || endpoint.Metadata.GetMetadata<EndpointCatalogMetadata>()?.IsSystemEndpoint != true)
                .Select(endpoint =>
                {
                    var path = endpoint.RoutePattern.RawText!;
                    var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                        ?? Array.Empty<string>();
                    var metadata = endpoint.Metadata.GetMetadata<EndpointCatalogMetadata>();

                    return new
                    {
                        path,
                        methods,
                        authentication = metadata?.RequiresApiKey == true || path.StartsWith("/api/", StringComparison.Ordinal)
                            ? "X-API-Key"
                            : "Public",
                        description = metadata?.Description
                            ?? endpoint.Metadata.GetMetadata<IEndpointDescriptionMetadata>()?.Description
                            ?? string.Empty
                    };
                })
                .OrderBy(route => route.path, StringComparer.Ordinal)
                .ThenBy(route => string.Join(",", route.methods), StringComparer.Ordinal)
                .ToArray();

            return Results.Ok(routes);
        })
        .WithMetadata(new EndpointCatalogMetadata(
            "Lists registered routes, methods, access requirements, and descriptions.",
            false,
            true))
        .ExcludeFromDescription();

        return endpoints;
    }

    private static string? ResolveCommitHash()
    {
        var environmentCommit = Environment.GetEnvironmentVariable("GIT_COMMIT");
        if (!string.IsNullOrWhiteSpace(environmentCommit))
        {
            return environmentCommit.Trim();
        }

        var informationalVersion = typeof(SystemEndpoints).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (string.IsNullOrWhiteSpace(informationalVersion))
        {
            return null;
        }

        var separator = informationalVersion.IndexOf('+');
        return separator >= 0 && separator < informationalVersion.Length - 1
            ? informationalVersion[(separator + 1)..]
            : null;
    }
}

public sealed record EndpointCatalogMetadata(
    string Description,
    bool RequiresApiKey,
    bool IsSystemEndpoint = false);

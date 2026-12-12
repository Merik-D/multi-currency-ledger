using System.Reflection;
using LedgerApi.Domain;
using LedgerApi.Infrastructure;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.System;

[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class SystemController(AppDbContext dbContext) : ControllerBase
{
    [HttpGet("/health")]
    [EndpointCatalogMetadata("Checks API and SQLite database health.", false, true)]
    public async Task<IActionResult> Health(CancellationToken cancellationToken)
    {
        var databaseConnected = await dbContext.Database.CanConnectAsync(cancellationToken);
        return StatusCode(
            databaseConnected ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable,
            new
            {
                status = databaseConnected ? "Healthy" : "Unhealthy",
                timestampUtc = DateTime.UtcNow,
                database = databaseConnected ? "Connected" : "Unavailable"
            });
    }

    [HttpGet("/version")]
    [EndpointCatalogMetadata("Returns application version and build commit.", false, true)]
    public IActionResult Version()
    {
        return Ok(new
        {
            version = "1.0.0",
            commitHash = ResolveCommitHash()
        });
    }

    [HttpGet("/about")]
    [EndpointCatalogMetadata("Returns project and student information.", false)]
    public IActionResult About()
    {
        return Ok(new
        {
            student = "Myroslav Diakunchak",
            group = "КІСК-12",
            course = "Network Information Technologies",
            project = "Multi-Currency Ledger API"
        });
    }

    [HttpGet("/endpoints")]
    [EndpointCatalogMetadata(
        "Lists registered routes, methods, access requirements, and descriptions.",
        false,
        true)]
    public IActionResult Endpoints(
        [FromServices] EndpointDataSource endpointDataSource,
        [FromServices] IWebHostEnvironment environment)
    {
        var routes = endpointDataSource.Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText is not null)
            .Where(endpoint => !environment.IsProduction()
                || endpoint.Metadata.GetMetadata<EndpointCatalogMetadataAttribute>()?.IsSystemEndpoint != true)
            .Select(endpoint =>
            {
                var routePattern = endpoint.RoutePattern.RawText!;
                var path = routePattern.StartsWith("/", StringComparison.Ordinal)
                    ? routePattern
                    : "/" + routePattern;
                var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                    ?? Array.Empty<string>();
                var metadata = endpoint.Metadata.GetMetadata<EndpointCatalogMetadataAttribute>();

                return new
                {
                    path,
                    methods,
                    authentication = metadata?.RequiresApiKey == true
                        || path.StartsWith("/api/", StringComparison.Ordinal)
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

        return Ok(routes);
    }

    private static string? ResolveCommitHash()
    {
        var environmentCommit = Environment.GetEnvironmentVariable("GIT_COMMIT");
        if (!string.IsNullOrWhiteSpace(environmentCommit))
        {
            return environmentCommit.Trim();
        }

        var informationalVersion = typeof(SystemController).Assembly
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

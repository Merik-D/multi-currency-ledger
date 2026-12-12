using LedgerApi.Domain;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.Audit;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/audit/logs", async (
            AppDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var logs = await dbContext.RequestLogs
                .AsNoTracking()
                .OrderByDescending(log => log.TimestampUtc)
                .ThenByDescending(log => log.Id)
                .Take(50)
                .Select(log => new
                {
                    log.Id,
                    log.ApiKeyId,
                    log.ClientName,
                    log.Method,
                    log.Path,
                    log.StatusCode,
                    log.DurationMs,
                    log.TimestampUtc
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(logs);
        })
        .WithName("GetAuditLogs")
        .WithTags("Audit")
        .WithDescription("Returns the latest 50 request audit log entries.");

        return endpoints;
    }
}

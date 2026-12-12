using LedgerApi.Domain;
using LedgerApi.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.Audit;

[ApiController]
[Route("api/audit")]
public sealed class AuditController(AppDbContext dbContext) : ControllerBase
{
    [HttpGet("logs")]
    [EndpointCatalogMetadata("Returns the latest 50 request audit log entries.", true)]
    public async Task<IActionResult> GetLogs(CancellationToken cancellationToken)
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

        return Ok(logs);
    }
}

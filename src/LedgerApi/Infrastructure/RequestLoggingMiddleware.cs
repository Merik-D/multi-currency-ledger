using System.Diagnostics;
using LedgerApi.Domain;

namespace LedgerApi.Infrastructure;

public sealed class RequestLoggingMiddleware(AppDbContext dbContext) : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var stopwatch = Stopwatch.StartNew();
        var timestampUtc = DateTime.UtcNow;

        try
        {
            await next(context);
        }
        finally
        {
            stopwatch.Stop();
            var apiKey = context.Items.TryGetValue(ApiKeyAuthenticationMiddleware.ApiKeyItemKey, out var value)
                ? value as ApiKey
                : null;

            dbContext.RequestLogs.Add(new RequestLog
            {
                ApiKeyId = apiKey?.Id,
                ClientName = apiKey?.ClientName,
                Method = context.Request.Method,
                Path = context.Request.Path.Value ?? string.Empty,
                StatusCode = context.Response.StatusCode,
                DurationMs = stopwatch.ElapsedMilliseconds,
                TimestampUtc = timestampUtc
            });

            await dbContext.SaveChangesAsync(CancellationToken.None);
        }
    }
}

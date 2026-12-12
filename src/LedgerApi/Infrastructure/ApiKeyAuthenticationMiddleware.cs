using LedgerApi.Domain;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Infrastructure;

public sealed class ApiKeyAuthenticationMiddleware(AppDbContext dbContext) : IMiddleware
{
    public const string ApiKeyItemKey = "LedgerApi.ApiKey";
    private const string InvalidApiKeyMessage = "Invalid or missing API key";

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var providedKey = context.Request.Headers["X-API-Key"].ToString();
        if (string.IsNullOrWhiteSpace(providedKey))
        {
            await WriteUnauthorizedResponseAsync(context);
            return;
        }

        var apiKey = await dbContext.ApiKeys
            .AsNoTracking()
            .SingleOrDefaultAsync(
                key => key.Key == providedKey && key.IsActive,
                context.RequestAborted);

        if (apiKey is null)
        {
            await WriteUnauthorizedResponseAsync(context);
            return;
        }

        context.Items[ApiKeyItemKey] = apiKey;
        await next(context);
    }

    private static async Task WriteUnauthorizedResponseAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(
            new { error = InvalidApiKeyMessage },
            context.RequestAborted);
    }
}

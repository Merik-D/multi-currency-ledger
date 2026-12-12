using System.Globalization;
using System.Threading.RateLimiting;
using LedgerApi.Domain;
using Microsoft.AspNetCore.RateLimiting;

namespace LedgerApi.Infrastructure;

public static class ApiKeyRateLimiting
{
    public static IServiceCollection AddApiKeyRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!context.Items.TryGetValue(ApiKeyAuthenticationMiddleware.ApiKeyItemKey, out var value)
                    || value is not ApiKey apiKey)
                {
                    return RateLimitPartition.GetNoLimiter("unlimited");
                }

                if (apiKey.RequestsPerMinute < 1)
                {
                    throw new InvalidOperationException(
                        $"API key '{apiKey.Key}' must have a positive RequestsPerMinute value.");
                }

                return RateLimitPartition.GetFixedWindowLimiter(
                    apiKey.Key,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = apiKey.RequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });

            options.OnRejected = async (rejection, cancellationToken) =>
            {
                var retryAfterSeconds = rejection.Lease.TryGetMetadata(
                    MetadataName.RetryAfter,
                    out TimeSpan retryAfter)
                    ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                    : 60;

                rejection.HttpContext.Response.Headers["Retry-After"] =
                    retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
                await rejection.HttpContext.Response.WriteAsJsonAsync(
                    new { error = "Rate limit exceeded. Try again later." },
                    cancellationToken);
            };
        });

        return services;
    }
}

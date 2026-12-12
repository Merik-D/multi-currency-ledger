using LedgerApi.Domain;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Infrastructure;

public static class DatabaseInitializer
{
    private static readonly (string CurrencyCode, decimal RateToUah)[] FallbackRates =
    [
        ("UAH", 1.0m),
        ("USD", 41.50m),
        ("EUR", 44.80m),
        ("PLN", 10.35m),
        ("GBP", 52.60m),
        ("CHF", 47.10m)
    ];

    public static void Initialize(AppDbContext dbContext)
    {
        dbContext.Database.EnsureCreated();

        if (!dbContext.ApiKeys.Any())
        {
            dbContext.ApiKeys.AddRange(
                new ApiKey
                {
                    Key = "dev-frontend-key-2026",
                    ClientName = "web-frontend",
                    RequestsPerMinute = 120,
                    IsActive = true
                },
                new ApiKey
                {
                    Key = "test-limited-key-2026",
                    ClientName = "rate-limit-tester",
                    RequestsPerMinute = 5,
                    IsActive = true
                });
        }

        if (!dbContext.CachedRates.Any())
        {
            dbContext.CachedRates.AddRange(FallbackRates.Select(rate => new CachedRate
            {
                CurrencyCode = rate.CurrencyCode,
                RateToUah = rate.RateToUah,
                Source = "DB_CACHE"
            }));
        }

        if (!dbContext.Wallets.Any())
        {
            var wallets = new[]
            {
                new Wallet { Name = "Основний UAH", CurrencyCode = "UAH", Balance = 10000m },
                new Wallet { Name = "ФОП Рахунок USD", CurrencyCode = "USD", Balance = 250m },
                new Wallet { Name = "Євро Картка EUR", CurrencyCode = "EUR", Balance = 150m }
            };

            dbContext.Wallets.AddRange(wallets);
            dbContext.SpendingLimits.Add(new SpendingLimit
            {
                Wallet = wallets[0],
                MonthlyLimit = 5000m,
                IsActive = true
            });
        }

        dbContext.SaveChanges();
    }
}

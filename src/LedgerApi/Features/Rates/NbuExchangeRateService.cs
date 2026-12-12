using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using LedgerApi.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LedgerApi.Features.Rates;

public sealed class NbuExchangeRateService(
    IHttpClientFactory httpClientFactory,
    IMemoryCache memoryCache,
    AppDbContext dbContext)
{
    public const string HttpClientName = "NbuExchangeRateService";
    private const string MemoryCacheKey = "NbuExchangeRateService.Rates";
    private const string NbuRatesUrl = "https://bank.gov.ua/NBUStatService/v1/statdirectory/exchange?json";
    private static readonly TimeSpan MemoryCacheDuration = TimeSpan.FromMinutes(15);
    private static readonly SemaphoreSlim RefreshLock = new(1, 1);
    private static readonly string[] SupportedCurrencies = ["UAH", "USD", "EUR", "PLN", "GBP", "CHF"];

    public async Task<ExchangeRatesResponse> GetRatesAsync(CancellationToken cancellationToken = default)
    {
        if (memoryCache.TryGetValue(MemoryCacheKey, out ExchangeRatesResponse? cachedRates)
            && cachedRates is not null)
        {
            return cachedRates;
        }

        await RefreshLock.WaitAsync(cancellationToken);
        try
        {
            if (memoryCache.TryGetValue(MemoryCacheKey, out cachedRates) && cachedRates is not null)
            {
                return cachedRates;
            }

            try
            {
                var liveRates = await FetchLiveRatesAsync(cancellationToken);
                await UpsertLiveRatesAsync(liveRates, cancellationToken);

                var response = new ExchangeRatesResponse("NBU_LIVE", liveRates);
                memoryCache.Set(MemoryCacheKey, response, MemoryCacheDuration);
                return response;
            }
            catch (HttpRequestException)
            {
                return await GetDatabaseRatesAsync(cancellationToken);
            }
            catch (JsonException)
            {
                return await GetDatabaseRatesAsync(cancellationToken);
            }
            catch (InvalidDataException)
            {
                return await GetDatabaseRatesAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return await GetDatabaseRatesAsync(cancellationToken);
            }
        }
        finally
        {
            RefreshLock.Release();
        }
    }

    public async Task<decimal> ConvertAsync(
        decimal amount,
        string fromCurrency,
        string toCurrency,
        CancellationToken cancellationToken = default)
    {
        var sourceCurrency = NormalizeCurrency(fromCurrency, nameof(fromCurrency));
        var targetCurrency = NormalizeCurrency(toCurrency, nameof(toCurrency));
        var rates = await GetRatesAsync(cancellationToken);
        var ratesByCurrency = rates.Rates.ToDictionary(
            rate => rate.CurrencyCode,
            rate => rate.RateToUah,
            StringComparer.OrdinalIgnoreCase);

        return amount * ratesByCurrency[sourceCurrency] / ratesByCurrency[targetCurrency];
    }

    private async Task<IReadOnlyList<ExchangeRate>> FetchLiveRatesAsync(CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.GetAsync(
            NbuRatesUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var records = await response.Content.ReadFromJsonAsync<List<NbuRateRecord>>(
            cancellationToken: cancellationToken);
        if (records is null)
        {
            throw new InvalidDataException("NBU returned an empty exchange-rate response.");
        }

        var ratesByCurrency = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["UAH"] = 1.0m
        };

        foreach (var record in records)
        {
            if (record.CurrencyCode is null
                || !SupportedCurrencies.Contains(record.CurrencyCode, StringComparer.OrdinalIgnoreCase)
                || string.Equals(record.CurrencyCode, "UAH", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (record.RateToUah <= 0m)
            {
                throw new InvalidDataException($"NBU returned an invalid rate for {record.CurrencyCode}.");
            }

            ratesByCurrency[record.CurrencyCode] = record.RateToUah;
        }

        var missingCurrencies = SupportedCurrencies.Where(currency => !ratesByCurrency.ContainsKey(currency)).ToArray();
        if (missingCurrencies.Length > 0)
        {
            throw new InvalidDataException(
                $"NBU response omitted required currencies: {string.Join(", ", missingCurrencies)}.");
        }

        var updatedAtUtc = DateTime.UtcNow;
        return SupportedCurrencies
            .Select(currency => new ExchangeRate(currency, ratesByCurrency[currency], updatedAtUtc))
            .ToArray();
    }

    private async Task UpsertLiveRatesAsync(
        IReadOnlyList<ExchangeRate> liveRates,
        CancellationToken cancellationToken)
    {
        var existingRates = await dbContext.CachedRates
            .ToDictionaryAsync(rate => rate.CurrencyCode, StringComparer.OrdinalIgnoreCase, cancellationToken);

        foreach (var liveRate in liveRates)
        {
            if (existingRates.TryGetValue(liveRate.CurrencyCode, out var existingRate))
            {
                existingRate.RateToUah = liveRate.RateToUah;
                existingRate.UpdatedAtUtc = liveRate.UpdatedAtUtc;
                existingRate.Source = "NBU_LIVE";
                continue;
            }

            dbContext.CachedRates.Add(new CachedRate
            {
                CurrencyCode = liveRate.CurrencyCode,
                RateToUah = liveRate.RateToUah,
                UpdatedAtUtc = liveRate.UpdatedAtUtc,
                Source = "NBU_LIVE"
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<ExchangeRatesResponse> GetDatabaseRatesAsync(CancellationToken cancellationToken)
    {
        var cachedRates = await dbContext.CachedRates
            .AsNoTracking()
            .Where(rate => SupportedCurrencies.Contains(rate.CurrencyCode))
            .ToListAsync(cancellationToken);
        var ratesByCurrency = cachedRates.ToDictionary(
            rate => rate.CurrencyCode,
            StringComparer.OrdinalIgnoreCase);
        var missingCurrencies = SupportedCurrencies.Where(currency => !ratesByCurrency.ContainsKey(currency)).ToArray();
        if (missingCurrencies.Length > 0)
        {
            throw new InvalidOperationException(
                $"Cached exchange rates are missing required currencies: {string.Join(", ", missingCurrencies)}.");
        }

        var rates = SupportedCurrencies
            .Select(currency =>
            {
                var rate = ratesByCurrency[currency];
                if (rate.RateToUah <= 0m)
                {
                    throw new InvalidOperationException($"Cached rate for {currency} must be positive.");
                }

                return new ExchangeRate(currency, rate.RateToUah, rate.UpdatedAtUtc);
            })
            .ToArray();

        return new ExchangeRatesResponse("DB_CACHE", rates);
    }

    private static string NormalizeCurrency(string currency, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            throw new ArgumentException("Currency code is required.", parameterName);
        }

        var normalizedCurrency = currency.Trim().ToUpperInvariant();
        if (!SupportedCurrencies.Contains(normalizedCurrency, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Unsupported currency '{currency}'.", parameterName);
        }

        return normalizedCurrency;
    }

    private sealed class NbuRateRecord
    {
        [JsonPropertyName("cc")]
        public string? CurrencyCode { get; init; }

        [JsonPropertyName("rate")]
        public decimal RateToUah { get; init; }
    }
}

public sealed record ExchangeRate(string CurrencyCode, decimal RateToUah, DateTime UpdatedAtUtc);

public sealed record ExchangeRatesResponse(string Source, IReadOnlyList<ExchangeRate> Rates);

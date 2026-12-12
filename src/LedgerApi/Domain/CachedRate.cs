namespace LedgerApi.Domain;

public sealed class CachedRate
{
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal RateToUah { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Source { get; set; } = "DB_CACHE";
}

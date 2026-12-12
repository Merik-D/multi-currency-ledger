namespace LedgerApi.Domain;

public static class CurrencyCodes
{
    private static readonly string[] SupportedCodes = ["UAH", "USD", "EUR", "PLN", "GBP", "CHF"];

    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(SupportedCodes);

    public static bool TryNormalize(string? currencyCode, out string normalizedCurrencyCode)
    {
        normalizedCurrencyCode = currencyCode?.Trim().ToUpperInvariant() ?? string.Empty;
        return SupportedCodes.Contains(normalizedCurrencyCode, StringComparer.Ordinal);
    }
}

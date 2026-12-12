using LedgerApi.Domain;

namespace LedgerApi.Features.Operations;

internal static class LedgerOperationConventions
{
    internal static readonly string[] OutgoingOperationTypes =
    [
        LedgerOperationTypes.Withdrawal,
        LedgerOperationTypes.ExchangeOut,
        LedgerOperationTypes.ExchangeDebit
    ];

    internal static (DateTime MonthStartUtc, DateTime NextMonthStartUtc) GetCurrentUtcMonthBounds()
    {
        var now = DateTime.UtcNow;
        var monthStartUtc = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return (monthStartUtc, monthStartUtc.AddMonths(1));
    }
}

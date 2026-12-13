namespace LedgerApi.Domain;

public static class LedgerOperationTypes
{
    public const string WalletCreated = "WALLET_CREATED";
    public const string WalletClosed = "WALLET_CLOSED";
    public const string Deposit = "DEPOSIT";
    public const string Withdrawal = "WITHDRAW";
    public const string ExchangeDebit = "EXCHANGE_DEBIT";
    public const string ExchangeOut = "EXCHANGE_OUT";
    public const string ExchangeIn = "EXCHANGE_IN";
}

public sealed class LedgerOperation
{
    public long Id { get; set; }
    public int WalletId { get; set; }
    public string OperationType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? IdempotencyKey { get; set; }
    public Guid? CorrelationId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Wallet Wallet { get; set; } = null!;
}

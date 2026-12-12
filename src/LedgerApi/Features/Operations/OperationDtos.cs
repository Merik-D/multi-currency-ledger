namespace LedgerApi.Features.Operations;

public sealed class DepositRequest
{
    public int WalletId { get; init; }
    public decimal Amount { get; init; }
    public string? Description { get; init; }
}

public sealed class WithdrawRequest
{
    public int WalletId { get; init; }
    public decimal Amount { get; init; }
    public string? Description { get; init; }
}

public sealed class ExchangeRequest
{
    public int FromWalletId { get; init; }
    public int ToWalletId { get; init; }
    public decimal Amount { get; init; }
    public string? Description { get; init; }
}

public sealed record LedgerOperationDto(
    long Id,
    int WalletId,
    string WalletName,
    string OperationType,
    decimal Amount,
    string CurrencyCode,
    string? Description,
    Guid? CorrelationId,
    DateTime CreatedAtUtc);

public sealed record ExchangeOperationsResponseDto(
    Guid CorrelationId,
    LedgerOperationDto ExchangeOut,
    LedgerOperationDto ExchangeIn);

public sealed record PortfolioWalletDto(
    int WalletId,
    string WalletName,
    decimal Balance,
    string CurrencyCode,
    decimal ValueInBaseCurrency);

public sealed record PortfolioSummaryDto(
    string BaseCurrency,
    decimal TotalValue,
    IReadOnlyList<PortfolioWalletDto> Wallets);

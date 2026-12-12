using System.ComponentModel.DataAnnotations;

namespace LedgerApi.Features.Wallets;

public sealed class CreateWalletRequest
{
    [Required]
    [StringLength(100)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string CurrencyCode { get; init; } = string.Empty;
}

public sealed class UpdateWalletRequest
{
    [Required]
    [StringLength(100)]
    public string Name { get; init; } = string.Empty;

    [Required]
    public bool? IsActive { get; init; }
}

public sealed record ActiveSpendingLimitDto(
    int Id,
    decimal MonthlyLimit,
    DateTime CreatedAtUtc);

public sealed record WalletResponseDto(
    int Id,
    string Name,
    string CurrencyCode,
    decimal Balance,
    bool IsActive,
    DateTime CreatedAtUtc,
    decimal CurrentMonthOutgoingTotal,
    IReadOnlyList<ActiveSpendingLimitDto> ActiveSpendingLimits);

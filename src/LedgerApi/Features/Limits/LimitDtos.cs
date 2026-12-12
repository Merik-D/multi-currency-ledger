using System.ComponentModel.DataAnnotations;

namespace LedgerApi.Features.Limits;

public sealed class CreateLimitRequest
{
    [Range(1, int.MaxValue)]
    public int WalletId { get; init; }

    public decimal MonthlyLimit { get; init; }
}

public sealed class UpdateLimitRequest
{
    [Range(1, int.MaxValue)]
    public int WalletId { get; init; }

    public decimal MonthlyLimit { get; init; }

    [Required]
    public bool? IsActive { get; init; }
}

public sealed record LimitResponseDto(
    int Id,
    int WalletId,
    string WalletName,
    string CurrencyCode,
    decimal MonthlyLimit,
    bool IsActive,
    DateTime CreatedAtUtc);

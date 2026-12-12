namespace LedgerApi.Domain;

public sealed class SpendingLimit
{
    public int Id { get; set; }
    public int WalletId { get; set; }
    public decimal MonthlyLimit { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Wallet Wallet { get; set; } = null!;
}

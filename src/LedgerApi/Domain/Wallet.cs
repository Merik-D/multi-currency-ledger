namespace LedgerApi.Domain;

public sealed class Wallet
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<SpendingLimit> SpendingLimits { get; set; } = new List<SpendingLimit>();
    public ICollection<LedgerOperation> Operations { get; set; } = new List<LedgerOperation>();
}

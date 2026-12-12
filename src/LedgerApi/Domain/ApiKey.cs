namespace LedgerApi.Domain;

public sealed class ApiKey
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public int RequestsPerMinute { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<RequestLog> RequestLogs { get; set; } = new List<RequestLog>();
}

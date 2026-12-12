namespace LedgerApi.Domain;

public sealed class RequestLog
{
    public long Id { get; set; }
    public int? ApiKeyId { get; set; }
    public string? ClientName { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public long DurationMs { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;

    public ApiKey? ApiKey { get; set; }
}

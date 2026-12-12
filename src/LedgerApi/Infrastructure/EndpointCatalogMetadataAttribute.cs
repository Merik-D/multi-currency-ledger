namespace LedgerApi.Infrastructure;

[AttributeUsage(AttributeTargets.Method, Inherited = true)]
public sealed class EndpointCatalogMetadataAttribute(
    string description,
    bool requiresApiKey,
    bool isSystemEndpoint = false) : Attribute
{
    public string Description { get; } = description;
    public bool RequiresApiKey { get; } = requiresApiKey;
    public bool IsSystemEndpoint { get; } = isSystemEndpoint;
}

using System.Text.Json.Serialization;

namespace Themis.Common.Requests;

/// <summary>Wraps a decision request with the provider registration that should handle it.</summary>
public sealed record RouteRequest
{
    /// <summary>Creates a routed request.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="providerKey">Optional keyed provider registration; null selects the unkeyed provider.</param>
    public RouteRequest(DecisionRequest request, string? providerKey = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (providerKey is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);
        Request = request;
        ProviderKey = providerKey;
    }

    /// <summary>Gets the decision request to evaluate.</summary>
    [JsonPropertyName("request")]
    public DecisionRequest Request { get; init; }

    /// <summary>Gets the keyed provider registration, or null for the unkeyed provider.</summary>
    [JsonPropertyName("providerKey")]
    public string? ProviderKey { get; init; }
}

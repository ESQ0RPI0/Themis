using System.Text.Json;
using System.Text.Json.Serialization;
using Themis.Common.Exceptions;

namespace Themis.Core.Configuration;

/// <summary>Contains shared application settings for Themis providers and model artifacts.</summary>
public class ThemisConfiguration
{
    /// <summary>Gets provider-independent extension values.</summary>
    [JsonPropertyName("extras")]
    public Dictionary<string, string> Extras { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets configuration entries indexed by provider registration key.</summary>
    [JsonPropertyName("providers")]
    public Dictionary<string, ThemisProviderConfiguration> Providers { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets configuration for a registered provider key, or an empty configuration when it is absent.</summary>
    /// <param name="providerKey">The key used to register the provider.</param>
    /// <returns>The provider configuration or an empty configuration.</returns>
    public ThemisProviderConfiguration GetProviderConfiguration(string providerKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);
        return Providers.TryGetValue(providerKey, out var configuration)
            ? configuration
            : new ThemisProviderConfiguration();
    }
}

/// <summary>Stores flexible, provider-specific configuration values.</summary>
public sealed class ThemisProviderConfiguration
{
    /// <summary>Gets provider-specific values indexed by setting name.</summary>
    [JsonPropertyName("properties")]
    public Dictionary<string, string> Properties { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads a configured value as its requested JSON type.</summary>
    /// <typeparam name="T">The type of the configured value.</typeparam>
    /// <param name="name">The setting name.</param>
    /// <returns>The deserialized value, or <see langword="null"/> when it is not configured.</returns>
    public T? GetProperty<T>(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!Properties.TryGetValue(name, out var value))
            return default;

        try
        {
            if (typeof(T) == typeof(string))
                return (T)(object)value;
            return JsonSerializer.Deserialize<T>(value);
        }
        catch (JsonException exception)
        {
            throw new ThemisConfigurationException(
                $"Provider configuration property '{name}' is not a valid {typeof(T).Name} value.",
                exception);
        }
    }
}

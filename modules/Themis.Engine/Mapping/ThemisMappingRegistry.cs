using System.Collections.Concurrent;
using Themis.Common.Exceptions;

namespace Themis.Engine.Mapping;

/// <summary>Stores completed member mappings keyed by input type and scenario.</summary>
internal sealed class ThemisMappingRegistry
{
    private readonly ConcurrentDictionary<(Type InputType, string Key), IThemisMappingProfile> _profiles = new();

    internal void Register<TInput>(string? key, ThemisMemberMapping<TInput> mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        var profileKey = (typeof(TInput), NormalizeKey(key));
        var profile = _profiles.GetOrAdd(profileKey, static _ => new ThemisMappingProfile<TInput>());
        if (profile is not ThemisMappingProfile<TInput> typedProfile)
            throw new ThemisMappingException(
                $"Mapping registry entry for '{typeof(TInput).FullName}' has an incompatible input type.");

        typedProfile.Register(mapping);
    }

    internal ThemisMappingProfile<TInput> Get<TInput>(string? key)
        => GetForExecution<TInput>(key, allowUnregisteredScenario: false).Profile;

    /// <summary>Gets a registered profile or creates an empty profile for an explicitly named external scenario.</summary>
    /// <typeparam name="TInput">Input model type.</typeparam>
    /// <param name="key">Scenario key, or null to infer a unique code-defined profile.</param>
    /// <param name="allowUnregisteredScenario">Whether a missing explicit key may be resolved by external definitions.</param>
    /// <returns>The selected profile and its normalized scenario key.</returns>
    internal (ThemisMappingProfile<TInput> Profile, string Key) GetForExecution<TInput>(
        string? key,
        bool allowUnregisteredScenario)
    {
        var normalizedKey = NormalizeKey(key);
        if (_profiles.TryGetValue((typeof(TInput), normalizedKey), out var profile))
            return (GetTypedProfile<TInput>(profile), normalizedKey);

        if (normalizedKey.Length > 0 && allowUnregisteredScenario)
            return (new ThemisMappingProfile<TInput>(), normalizedKey);

        if (normalizedKey.Length == 0)
        {
            var candidates = _profiles
                .Where(entry => entry.Key.InputType == typeof(TInput))
                .Select(static entry => (Key: entry.Key.Key, Profile: entry.Value))
                .ToArray();
            if (candidates.Length == 1)
                return (GetTypedProfile<TInput>(candidates[0].Profile), candidates[0].Key);
            if (candidates.Length > 1)
                throw new ThemisMappingException(
                    $"Input type '{typeof(TInput).FullName}' has multiple keyed mappings; supply a mapping key.");
        }

        throw new ThemisMappingException(
            $"No mapping for '{typeof(TInput).FullName}' is registered with key '{normalizedKey}'.");
    }

    private static string NormalizeKey(string? key) =>
        string.IsNullOrWhiteSpace(key) ? string.Empty : key.Trim();

    private static ThemisMappingProfile<TInput> GetTypedProfile<TInput>(IThemisMappingProfile profile) =>
        profile as ThemisMappingProfile<TInput>
        ?? throw new ThemisMappingException(
            $"Mapping registry entry for '{typeof(TInput).FullName}' has an incompatible input type.");
}

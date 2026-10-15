using System.Collections.Concurrent;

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
            throw new InvalidOperationException(
                $"Mapping registry entry for '{typeof(TInput).FullName}' has an incompatible input type.");

        typedProfile.Register(mapping);
    }

    internal ThemisMappingProfile<TInput> Get<TInput>(string? key)
    {
        var normalizedKey = NormalizeKey(key);
        if (_profiles.TryGetValue((typeof(TInput), normalizedKey), out var profile))
            return GetTypedProfile<TInput>(profile);

        if (normalizedKey.Length == 0)
        {
            var candidates = _profiles
                .Where(entry => entry.Key.InputType == typeof(TInput))
                .Select(static entry => entry.Value)
                .ToArray();
            if (candidates.Length == 1)
                return GetTypedProfile<TInput>(candidates[0]);
            if (candidates.Length > 1)
                throw new InvalidOperationException(
                    $"Input type '{typeof(TInput).FullName}' has multiple keyed mappings; supply a mapping key.");
        }

        throw new InvalidOperationException(
            $"No mapping for '{typeof(TInput).FullName}' is registered with key '{normalizedKey}'.");
    }

    private static string NormalizeKey(string? key) =>
        string.IsNullOrWhiteSpace(key) ? string.Empty : key.Trim();

    private static ThemisMappingProfile<TInput> GetTypedProfile<TInput>(IThemisMappingProfile profile) =>
        profile as ThemisMappingProfile<TInput>
        ?? throw new InvalidOperationException(
            $"Mapping registry entry for '{typeof(TInput).FullName}' has an incompatible input type.");
}

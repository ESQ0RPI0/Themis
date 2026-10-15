using System.Collections.Concurrent;

namespace Rldc.Engine.Mapping;

/// <summary>Stores completed member mappings keyed by input type and scenario.</summary>
internal sealed class RldcMappingRegistry
{
    private readonly ConcurrentDictionary<(Type InputType, string Key), IRldcMappingProfile> _profiles = new();

    internal void Register<TInput>(string? key, RldcMemberMapping<TInput> mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        var profileKey = (typeof(TInput), NormalizeKey(key));
        var profile = _profiles.GetOrAdd(profileKey, static _ => new RldcMappingProfile<TInput>());
        if (profile is not RldcMappingProfile<TInput> typedProfile)
            throw new InvalidOperationException(
                $"Mapping registry entry for '{typeof(TInput).FullName}' has an incompatible input type.");

        typedProfile.Register(mapping);
    }

    internal RldcMappingProfile<TInput> Get<TInput>(string? key)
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

    private static RldcMappingProfile<TInput> GetTypedProfile<TInput>(IRldcMappingProfile profile) =>
        profile as RldcMappingProfile<TInput>
        ?? throw new InvalidOperationException(
            $"Mapping registry entry for '{typeof(TInput).FullName}' has an incompatible input type.");
}

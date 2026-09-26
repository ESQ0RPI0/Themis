using System.Collections.Concurrent;

namespace Rldc.Engine.Mapping;

/// <summary>Stores immutable mapping profiles keyed by input type and scenario.</summary>
public sealed class RldcMappingRegistry
{
    private readonly ConcurrentDictionary<(Type InputType, string Key), IRldcMappingProfile> _profiles = new();
    private readonly SemaphoreSlim _registrationSemaphore = new(1, 1);

    internal void Register<TInput>(string key, RldcMemberMapping<TInput> mapping)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(mapping);
        var normalizedKey = NormalizeKey(key);

        _registrationSemaphore.Wait();
        try
        {
            var registryKey = (typeof(TInput), normalizedKey);
            if (_profiles.TryGetValue(registryKey, out var registered))
            {
                var profile = GetTypedProfile<TInput>(registered);
                if (profile.Mappings.Any(existing => existing.Member == mapping.Member))
                    throw new InvalidOperationException(
                        $"Member '{mapping.Member.Name}' for input '{typeof(TInput).FullName}' and key '{normalizedKey}' is already completed.");

                _profiles[registryKey] = profile with
                {
                    Mappings = profile.Mappings.Append(mapping).ToArray()
                };
            }
            else
            {
                _profiles.TryAdd(registryKey, new RldcMappingProfile<TInput>([mapping]));
            }
        }
        finally
        {
            _registrationSemaphore.Release();
        }
    }

    internal RldcMappingProfile<TInput> Get<TInput>(string? key)
    {
        var normalizedKey = NormalizeKey(key);
        _registrationSemaphore.Wait();
        try
        {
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
        }
        finally
        {
            _registrationSemaphore.Release();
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

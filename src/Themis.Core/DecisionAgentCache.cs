using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Themis.Core;

/// <summary>Owns the bounded, least-recently-used cache of decision agents.</summary>
internal sealed class DecisionAgentCache
{
    private readonly Func<string?, Interfaces.IDecisionInferenceProvider> _resolveProvider;
    private readonly Func<string, string> _canonicalizeModel;
    private readonly bool _preserveModelIdentifier;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<AgentCacheKey, ThemisDecisionAgent> _agents =
        new(AgentCacheKeyComparer.Instance);
    private readonly List<AgentCacheKey> _usage = [];
    private readonly SemaphoreSlim _cacheSemaphore = new(1, 1);
    private int _maxLoaded;

    /// <summary>Creates a cache with provider resolution and model canonicalization delegates.</summary>
    /// <param name="resolveProvider">Resolves an unkeyed or keyed provider.</param>
    /// <param name="canonicalizeModel">Converts an alias to its canonical model identifier.</param>
    /// <param name="preserveModelIdentifier">Whether model identifiers bypass canonicalization.</param>
    /// <param name="maxLoaded">Initial maximum number of cached agents.</param>
    /// <param name="logger">Logger used for cache lifecycle events.</param>
    internal DecisionAgentCache(
        Func<string?, Interfaces.IDecisionInferenceProvider> resolveProvider,
        Func<string, string> canonicalizeModel,
        bool preserveModelIdentifier,
        int maxLoaded,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(resolveProvider);
        ArgumentNullException.ThrowIfNull(canonicalizeModel);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLoaded);
        ArgumentNullException.ThrowIfNull(logger);
        _resolveProvider = resolveProvider;
        _canonicalizeModel = canonicalizeModel;
        _preserveModelIdentifier = preserveModelIdentifier;
        _maxLoaded = maxLoaded;
        _logger = logger;
    }

    /// <summary>Gets cached model identifiers ordered from least to most recently used.</summary>
    internal IReadOnlyList<string> Loaded
    {
        get
        {
            _cacheSemaphore.Wait();
            try
            {
                return _usage.Select(static key => key.Model).ToArray();
            }
            finally
            {
                _cacheSemaphore.Release();
            }
        }
    }

    /// <summary>Loads or reuses the agent for a provider and model.</summary>
    /// <param name="providerKey">Optional keyed provider registration.</param>
    /// <param name="model">Model identifier or alias.</param>
    /// <returns>The cached or newly created decision agent.</returns>
    internal ThemisDecisionAgent Load(string? providerKey, string model)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var canonical = _preserveModelIdentifier ? model.Trim() : _canonicalizeModel(model);
        var cacheKey = new AgentCacheKey(providerKey, canonical);
        _cacheSemaphore.Wait();
        try
        {
            var isNewAgent = !_agents.ContainsKey(cacheKey);
            var agent = _agents.GetOrAdd(
                cacheKey,
                key => new ThemisDecisionAgent(key.Model, _resolveProvider(key.ProviderKey)));
            if (isNewAgent && _logger.IsEnabled(LogLevel.Information))
            {
                if (providerKey is null)
                    _logger.LogInformation("Loaded decision agent for model {ModelId}", canonical);
                else
                    _logger.LogInformation(
                        "Loaded decision agent for model {ModelId} using provider {ProviderKey}",
                        canonical,
                        providerKey);
            }

            Touch(cacheKey);
            Evict();
            return agent;
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>Loads the supplied models or the default model set.</summary>
    /// <param name="models">Optional model identifiers to preload.</param>
    /// <param name="defaultModels">Models to use when no explicit set is supplied.</param>
    /// <returns>The loaded agents in model order.</returns>
    internal IReadOnlyList<ThemisDecisionAgent> Preload(
        IEnumerable<string>? models,
        IEnumerable<string> defaultModels)
    {
        ArgumentNullException.ThrowIfNull(defaultModels);
        var selected = models?.ToArray() ?? defaultModels.ToArray();
        _cacheSemaphore.Wait();
        try
        {
            _maxLoaded = Math.Max(_maxLoaded, selected.Length);
        }
        finally
        {
            _cacheSemaphore.Release();
        }

        return selected.Select(model => Load(null, model)).ToArray();
    }

    /// <summary>Associates an agent with a canonicalized unkeyed model.</summary>
    /// <param name="model">Model identifier or alias.</param>
    /// <param name="agent">Agent to attach.</param>
    internal void Attach(string model, ThemisDecisionAgent agent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(agent);
        var canonical = _canonicalizeModel(model);
        Attach(new AgentCacheKey(null, canonical), agent, log: true);
    }

    /// <summary>Associates an agent with a routed provider and model.</summary>
    /// <param name="providerKey">Optional keyed provider registration.</param>
    /// <param name="model">Model identifier selected by routing.</param>
    /// <param name="agent">Agent to attach.</param>
    internal void AttachRouted(string? providerKey, string model, ThemisDecisionAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        Attach(new AgentCacheKey(providerKey, model), agent, log: false);
    }

    /// <summary>Unloads one unkeyed model or clears all cached agents.</summary>
    /// <param name="model">Model identifier to unload, or null to clear the cache.</param>
    internal void Unload(string? model)
    {
        _cacheSemaphore.Wait();
        try
        {
            if (model is null)
            {
                if (!_agents.IsEmpty && _logger.IsEnabled(LogLevel.Information))
                    _logger.LogInformation("Unloaded all decision agents ({ModelCount})", _agents.Count);
                _agents.Clear();
                _usage.Clear();
                return;
            }

            var key = new AgentCacheKey(null, _canonicalizeModel(model));
            if (_agents.TryRemove(key, out _) && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Unloaded decision agent for model {ModelId}", key.Model);
            RemoveUsage(key);
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>Unloads the agent associated with a routed provider and model.</summary>
    /// <param name="providerKey">Optional keyed provider registration.</param>
    /// <param name="model">Model identifier selected by routing.</param>
    internal void UnloadRouted(string? providerKey, string model)
    {
        var key = new AgentCacheKey(providerKey, model);
        _cacheSemaphore.Wait();
        try
        {
            if (_agents.TryRemove(key, out _) && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Unloaded decision agent for model {ModelId} using provider {ProviderKey}",
                    key.Model,
                    key.ProviderKey);
            RemoveUsage(key);
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    private void Attach(AgentCacheKey key, ThemisDecisionAgent agent, bool log)
    {
        _cacheSemaphore.Wait();
        try
        {
            _agents[key] = agent;
            _maxLoaded = Math.Max(_maxLoaded, _agents.Count);
            if (log && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Attached decision agent for model {ModelId}", key.Model);
            Touch(key);
            Evict();
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    private void Evict()
    {
        while (_agents.Count > _maxLoaded)
        {
            if (_usage.Count == 0)
                break;
            var old = _usage[0];
            RemoveUsage(old);
            if (_agents.TryRemove(old, out _) && _logger.IsEnabled(LogLevel.Information))
            {
                if (old.ProviderKey is null)
                    _logger.LogInformation(
                        "Evicted decision agent for model {ModelId} because the cache reached capacity {CacheCapacity}",
                        old.Model,
                        _maxLoaded);
                else
                    _logger.LogInformation(
                        "Evicted decision agent for model {ModelId} using provider {ProviderKey} because the cache reached capacity {CacheCapacity}",
                        old.Model,
                        old.ProviderKey,
                        _maxLoaded);
            }
        }
    }

    private void Touch(AgentCacheKey key)
    {
        RemoveUsage(key);
        _usage.Add(key);
    }

    private void RemoveUsage(AgentCacheKey key)
    {
        var index = _usage.FindIndex(existing => AgentCacheKeyComparer.Instance.Equals(existing, key));
        if (index >= 0)
            _usage.RemoveAt(index);
    }

    private readonly record struct AgentCacheKey(string? ProviderKey, string Model);

    private sealed class AgentCacheKeyComparer : IEqualityComparer<AgentCacheKey>
    {
        internal static AgentCacheKeyComparer Instance { get; } = new();

        public bool Equals(AgentCacheKey left, AgentCacheKey right) =>
            string.Equals(left.ProviderKey, right.ProviderKey, StringComparison.Ordinal) &&
            string.Equals(left.Model, right.Model, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(AgentCacheKey key) =>
            HashCode.Combine(
                key.ProviderKey is null ? 0 : StringComparer.Ordinal.GetHashCode(key.ProviderKey),
                StringComparer.OrdinalIgnoreCase.GetHashCode(key.Model));
    }
}

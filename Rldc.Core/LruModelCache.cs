using System.Collections.Concurrent;

namespace Rldc.Core;

/// <summary>Caches asynchronously created models with bounded usage.</summary>
/// <typeparam name="TModel">Type of model stored in the cache.</typeparam>
public sealed class LruModelCache<TModel> where TModel : class
{
    private readonly int _capacity;
    private readonly Func<string, CancellationToken, Task<TModel>> _factory;
    private readonly ConcurrentDictionary<string, Lazy<Task<TModel>>> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<string> _usage = new();

    /// <summary>Creates a cache with a maximum number of entries.</summary>
    /// <param name="capacity">Maximum number of cached entries.</param>
    /// <param name="factory">Factory used to create missing entries.</param>
    public LruModelCache(int capacity, Func<string, CancellationToken, Task<TModel>> factory)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    /// <summary>Gets a cached model or creates it through the factory.</summary>
    /// <param name="key">Cache key for the model.</param>
    /// <param name="cancellationToken">Token used to cancel creation or waiting.</param>
    /// <returns>The cached or newly created model.</returns>
    public async Task<TModel> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var lazy = _entries.GetOrAdd(
            key,
            value => new(
                () => _factory(value, cancellationToken),
                LazyThreadSafetyMode.ExecutionAndPublication));
        _usage.Enqueue(key);
        var model = await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        while (_entries.Count > _capacity && _usage.TryDequeue(out var old))
        {
            _entries.TryRemove(old, out _);
        }
        return model;
    }
}

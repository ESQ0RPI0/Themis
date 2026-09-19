using System.Collections.Concurrent;
namespace Rldc.Core;
public sealed class LruModelCache<TModel> where TModel:class
{
    private readonly int _capacity; private readonly Func<string,CancellationToken,Task<TModel>> _factory; private readonly ConcurrentDictionary<string,Lazy<Task<TModel>>> _entries=new(StringComparer.OrdinalIgnoreCase); private readonly ConcurrentQueue<string> _usage=new();
    public LruModelCache(int capacity,Func<string,CancellationToken,Task<TModel>> factory){if(capacity<=0)throw new ArgumentOutOfRangeException(nameof(capacity));_capacity=capacity;_factory=factory??throw new ArgumentNullException(nameof(factory));}
    public async Task<TModel> GetAsync(string key,CancellationToken cancellationToken=default){ArgumentException.ThrowIfNullOrWhiteSpace(key);var lazy=_entries.GetOrAdd(key,value=>new(()=>_factory(value,cancellationToken),LazyThreadSafetyMode.ExecutionAndPublication));_usage.Enqueue(key);var model=await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);while(_entries.Count>_capacity&&_usage.TryDequeue(out var old))_entries.TryRemove(old,out _);return model;}
}

using System.Collections.Concurrent;
using Themis.Common.Exceptions;

namespace Themis.Engine.Parameterless;

/// <summary>Stores named parameterless functions for Engine experiments.</summary>
public sealed class ParameterlessToolRegistry
{
    private readonly ConcurrentDictionary<string, Func<CancellationToken, ValueTask<object?>>> _tools =
        new(StringComparer.Ordinal);

    /// <summary>Registers a synchronous function that accepts no model-supplied arguments.</summary>
    /// <param name="name">Unique function name.</param>
    /// <param name="function">Function to invoke.</param>
    public void Register(string name, Func<object?> function)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(function);
        Add(name, _ => ValueTask.FromResult(function()));
    }

    /// <summary>Registers an asynchronous function that accepts no model-supplied arguments.</summary>
    /// <param name="name">Unique function name.</param>
    /// <param name="function">Asynchronous function to invoke.</param>
    public void RegisterAsync(string name, Func<CancellationToken, Task<object?>> function)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(function);
        Add(name, cancellationToken => new ValueTask<object?>(function(cancellationToken)));
    }

    /// <summary>Gets the registered function names in ordinal order.</summary>
    /// <returns>A snapshot of registered names.</returns>
    public IReadOnlyList<string> GetNames() =>
        _tools.Keys.Order(StringComparer.Ordinal).ToArray();

    /// <summary>Invokes a registered function without model-supplied arguments.</summary>
    /// <param name="name">Registered function name.</param>
    /// <param name="cancellationToken">Token used to cancel the function.</param>
    /// <returns>The value produced by the function.</returns>
    /// <exception cref="KeyNotFoundException">No function has the specified name.</exception>
    public async ValueTask<object?> InvokeAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!_tools.TryGetValue(name, out var function))
            throw new KeyNotFoundException($"No parameterless tool named '{name}' is registered.");

        cancellationToken.ThrowIfCancellationRequested();
        return await function(cancellationToken).ConfigureAwait(false);
    }

    private void Add(string name, Func<CancellationToken, ValueTask<object?>> function)
    {
        if (!_tools.TryAdd(name, function))
            throw new ThemisException($"A parameterless tool named '{name}' is already registered.");
    }
}

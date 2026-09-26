using System.Collections.Concurrent;
using Rldc.Engine.Interfaces;

namespace Rldc.Engine;

/// <summary>Stores commands in FIFO order for an Engine processor.</summary>
public sealed class RldcCommandQueue<TInput> : IRldcCommandQueue<TInput>
{
    private readonly ConcurrentQueue<IRldcExecutionCommand<TInput>> _commands = new();

    /// <inheritdoc />
    public Task EnqueueAsync(TInput command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new RldcExecutionCommand<TInput>([command]), cancellationToken);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(IEnumerable<TInput> requests, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new RldcExecutionCommand<TInput>(requests), cancellationToken);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(TInput request, string? key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new RldcExecutionCommand<TInput>([request], key), cancellationToken);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(IEnumerable<TInput> requests, string? key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new RldcExecutionCommand<TInput>(requests, key), cancellationToken);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(
        IRldcExecutionCommand<TInput> command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        _commands.Enqueue(command);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public bool TryDequeue(out IRldcExecutionCommand<TInput>? command)
    {
        return _commands.TryDequeue(out command);
    }
}

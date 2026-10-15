using System.Collections.Concurrent;
using Themis.Engine.Interfaces;

namespace Themis.Engine;

/// <summary>Stores commands in FIFO order for an Engine processor.</summary>
internal sealed class ThemisCommandQueue<TInput> : IThemisCommandQueue<TInput>
{
    private readonly ConcurrentQueue<IThemisExecutionCommand<TInput>> _commands = new();

    /// <inheritdoc />
    public Task EnqueueAsync(TInput command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new ThemisExecutionCommand<TInput>([command]), cancellationToken);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(IEnumerable<TInput> requests, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new ThemisExecutionCommand<TInput>(requests), cancellationToken);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(TInput request, string? key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new ThemisExecutionCommand<TInput>([request], key), cancellationToken);
    }

    /// <inheritdoc />
    public Task EnqueueAsync(IEnumerable<TInput> requests, string? key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return EnqueueAsync(new ThemisExecutionCommand<TInput>(requests, key), cancellationToken);
    }

    /// <summary>Enqueues an existing command.</summary>
    /// <param name="command">Command to add to the queue.</param>
    /// <param name="cancellationToken">Token used to cancel enqueueing.</param>
    /// <returns>A completed task after the command is queued.</returns>
    public Task EnqueueAsync(
        IThemisExecutionCommand<TInput> command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        _commands.Enqueue(command);
        return Task.CompletedTask;
    }

    internal bool TryDequeue(out IThemisExecutionCommand<TInput>? command)
    {
        return _commands.TryDequeue(out command);
    }

    bool IThemisCommandQueue<TInput>.TryDequeue(out IThemisExecutionCommand<TInput>? command) =>
        TryDequeue(out command);
}

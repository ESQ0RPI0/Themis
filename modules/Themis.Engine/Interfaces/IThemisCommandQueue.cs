namespace Themis.Engine.Interfaces;

/// <summary>Queues ordered input sequences for an Engine processor.</summary>
/// <typeparam name="TInput">Input object type.</typeparam>
internal interface IThemisCommandQueue<TInput>
{
    /// <summary>Queues one input object using the default mapping.</summary>
    /// <param name="command">Input object to process.</param>
    /// <param name="cancellationToken">Token used to cancel enqueueing.</param>
    /// <returns>A task that completes when the command is queued.</returns>
    Task EnqueueAsync(TInput command, CancellationToken cancellationToken = default);

    /// <summary>Queues an input sequence using the default mapping.</summary>
    /// <param name="requests">Input sequence to process.</param>
    /// <param name="cancellationToken">Token used to cancel enqueueing.</param>
    /// <returns>A task that completes when the command is queued.</returns>
    Task EnqueueAsync(IEnumerable<TInput> requests, CancellationToken cancellationToken = default);

    /// <summary>Queues one input object using a mapping key.</summary>
    /// <param name="request">Input object to process.</param>
    /// <param name="key">Mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel enqueueing.</param>
    /// <returns>A task that completes when the command is queued.</returns>
    Task EnqueueAsync(TInput request, string? key, CancellationToken cancellationToken = default);

    /// <summary>Queues an input sequence using a mapping key.</summary>
    /// <param name="requests">Input sequence to process.</param>
    /// <param name="key">Mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel enqueueing.</param>
    /// <returns>A task that completes when the command is queued.</returns>
    Task EnqueueAsync(IEnumerable<TInput> requests, string? key, CancellationToken cancellationToken = default);

    /// <summary>Removes the next queued command in FIFO order.</summary>
    /// <param name="command">Receives the command when one is available.</param>
    /// <returns><see langword="true"/> when a command was removed.</returns>
    bool TryDequeue(out IThemisExecutionCommand<TInput>? command);

    /// <summary>Queues an already configured command.</summary>
    /// <param name="command">Command to process.</param>
    /// <param name="cancellationToken">Token used to cancel enqueueing.</param>
    /// <returns>A task that completes when the command is queued.</returns>
    Task EnqueueAsync(IThemisExecutionCommand<TInput> command, CancellationToken cancellationToken = default);
}

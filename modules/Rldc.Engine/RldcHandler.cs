using Microsoft.Extensions.DependencyInjection;
using Rldc.Common;
using Rldc.Engine.Interfaces;

namespace Rldc.Engine;

/// <summary>Queues input data and coordinates its mapping and inference lifecycle.</summary>
/// <param name="scopeFactory">Factory used to create an isolated command-processing scope per call.</param>
internal sealed class RldcHandler(IServiceScopeFactory scopeFactory) : IRldcHandler
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    /// <inheritdoc />
    public Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(
        TInput request,
        CancellationToken cancellationToken = default) =>
        HandleOneAsync(request, cancellationToken: cancellationToken);

    /// <inheritdoc />
    public Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(
        IEnumerable<TInput> request,
        CancellationToken cancellationToken = default) =>
        HandleManyAsync(request, cancellationToken: cancellationToken);

    /// <inheritdoc />
    public Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(
        TInput request,
        string key,
        CancellationToken cancellationToken = default) =>
        HandleOneAsync(request, key, cancellationToken: cancellationToken);

    /// <inheritdoc />
    public Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(
        IEnumerable<TInput> request,
        string key,
        CancellationToken cancellationToken = default) =>
        HandleManyAsync(request, key, cancellationToken: cancellationToken);

    /// <inheritdoc />
    public async Task<IEnumerable<DecisionAnswer>> HandleOneAsync<TInput>(
        TInput request,
        string? key = null,
        CancellationToken cancellationToken = default)
    {
        var result = await HandleOneDetailedAsync(request, key, cancellationToken).ConfigureAwait(false);
        return result.Answers;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<DecisionAnswer>> HandleManyAsync<TInput>(
        IEnumerable<TInput> request,
        string? key = null,
        CancellationToken cancellationToken = default)
    {
        var result = await EnqueueAndProcessAsync(request, key, cancellationToken).ConfigureAwait(false);
        return result.Answers;
    }

    /// <inheritdoc />
    public Task<RldcHandlerResult<TInput>> HandleOneDetailedAsync<TInput>(
        TInput request,
        string? key = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return EnqueueAndProcessAsync([request], key, cancellationToken);
    }

    /// <inheritdoc />
    public Task<RldcHandlerResult<TInput>> HandleDetailedAsync<TInput>(
        IEnumerable<TInput> request,
        string? key = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return EnqueueAndProcessAsync(request, key, cancellationToken);
    }

    private async Task<RldcHandlerResult<TInput>> EnqueueAndProcessAsync<TInput>(
        IEnumerable<TInput> request,
        string? key,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IRldcCommandQueue<TInput>>();
        var processor = scope.ServiceProvider.GetRequiredService<IRldcProcessor<TInput>>();

        await queue.EnqueueAsync(request, key, cancellationToken).ConfigureAwait(false);
        return await processor.ProcessDetailedAsync(cancellationToken).ConfigureAwait(false);
    }
}

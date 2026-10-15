using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common;
using Themis.Engine.Interfaces;

namespace Themis.Engine;

/// <summary>Queues input data and coordinates its mapping and inference lifecycle.</summary>
/// <param name="scopeFactory">Factory used to create an isolated command-processing scope per call.</param>
internal sealed class ThemisHandler(
    IServiceScopeFactory scopeFactory,
    ILogger<ThemisHandler>? logger = null) : IThemisHandler
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    private readonly ILogger<ThemisHandler> _logger = logger ?? NullLogger<ThemisHandler>.Instance;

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
    public Task<ThemisHandlerResult<TInput>> HandleOneDetailedAsync<TInput>(
        TInput request,
        string? key = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return EnqueueAndProcessAsync([request], key, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ThemisHandlerResult<TInput>> HandleDetailedAsync<TInput>(
        IEnumerable<TInput> request,
        string? key = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return EnqueueAndProcessAsync(request, key, cancellationToken);
    }

    private async Task<ThemisHandlerResult<TInput>> EnqueueAndProcessAsync<TInput>(
        IEnumerable<TInput> request,
        string? key,
        CancellationToken cancellationToken)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Starting engine handling for input type {InputType}; has key: {HasKey}",
                typeof(TInput).Name,
                key is not null);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IThemisCommandQueue<TInput>>();
        var processor = scope.ServiceProvider.GetRequiredService<IThemisProcessor<TInput>>();

        try
        {
            await queue.EnqueueAsync(request, key, cancellationToken).ConfigureAwait(false);
            var result = await processor.ProcessDetailedAsync(cancellationToken).ConfigureAwait(false);
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Completed engine handling for input type {InputType} with {MappedDecisionCount} mapped decisions",
                    typeof(TInput).Name,
                    result.Mappings.Count);
            return result;
        }
        catch (OperationCanceledException)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug("Canceled engine handling for input type {InputType}", typeof(TInput).Name);
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Engine handling failed for input type {InputType}", typeof(TInput).Name);
            throw;
        }
    }
}

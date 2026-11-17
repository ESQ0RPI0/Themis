using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Core;

/// <summary>Provides host control over initialization, warmup, and retirement of an owned provider.</summary>
public interface IDecisionProviderLifecycle : IAsyncDisposable
{
    /// <summary>Initializes the owned provider, sharing concurrent initialization.</summary>
    /// <param name="cancellationToken">Token used to cancel this caller's wait.</param>
    /// <returns>A task that completes when initialization completes.</returns>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>Initializes a startup-activated provider before accepting requests.</summary>
    /// <param name="cancellationToken">Token used to cancel startup.</param>
    /// <returns>A task that completes after initialization.</returns>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Initializes the provider and runs a host-supplied request to warm its runtime.</summary>
    /// <param name="request">Host-owned warmup request.</param>
    /// <param name="model">Model identifier used for warmup.</param>
    /// <param name="cancellationToken">Token used to cancel warmup.</param>
    /// <returns>The warmup response.</returns>
    Task<DecisionResponse> WarmupAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default);

    /// <summary>Stops new inference, drains active calls, and disposes the owned provider.</summary>
    /// <param name="cancellationToken">Token used to cancel the drain wait.</param>
    /// <returns>A task that completes after the provider has been retired.</returns>
    Task RetireAsync(CancellationToken cancellationToken = default);
}

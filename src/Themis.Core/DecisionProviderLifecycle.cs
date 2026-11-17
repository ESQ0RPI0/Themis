using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;

namespace Themis.Core;

/// <summary>Creates, drains, and retires a provider without changing router or response contracts.</summary>
internal sealed class DecisionProviderLifecycle : IDecisionInferenceProvider, IDecisionProviderLifecycle
{
    private readonly Func<CancellationToken, Task<IDecisionInferenceProvider>> _providerFactory;
    private readonly DecisionProviderActivationMode _activationMode;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private Task<IDecisionInferenceProvider>? _initialization;
    private IDecisionInferenceProvider? _provider;
    private TaskCompletionSource _drained = CompletedSignal();
    private int _activeCalls;
    private bool _retiring;
    private bool _disposed;

    /// <summary>Creates a host-controlled provider lifecycle wrapper.</summary>
    /// <param name="providerFactory">Factory that creates the owned provider instance.</param>
    /// <param name="activationMode">Initialization mode; first-use remains the default behavior.</param>
    public DecisionProviderLifecycle(
        Func<CancellationToken, Task<IDecisionInferenceProvider>> providerFactory,
        DecisionProviderActivationMode activationMode = DecisionProviderActivationMode.FirstUse)
    {
        ArgumentNullException.ThrowIfNull(providerFactory);
        if (!Enum.IsDefined(activationMode))
            throw new ArgumentOutOfRangeException(nameof(activationMode));
        _providerFactory = providerFactory;
        _activationMode = activationMode;
    }

    /// <summary>Initializes the owned provider, coalescing concurrent requests into one operation.</summary>
    /// <param name="cancellationToken">Token used to cancel this caller's wait.</param>
    /// <returns>A task that completes when the shared initialization completes.</returns>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        using var activity = DecisionInferenceDiagnostics.ActivitySource.StartActivity("decision.provider.initialize");
        try
        {
            _ = await GetOrCreateAsync(explicitInitialization: true, cancellationToken).ConfigureAwait(false);
            activity?.SetTag("activation.mode", _activationMode.ToString());
            activity?.SetTag("outcome", "success");
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag("outcome", "canceled");
            activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, "canceled");
            throw;
        }
        catch (Exception)
        {
            activity?.SetTag("outcome", "failure");
            activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error);
            throw;
        }
    }

    /// <summary>Initializes a startup-activated provider before the host accepts requests.</summary>
    /// <param name="cancellationToken">Token used to cancel startup.</param>
    /// <returns>A task that completes after initialization.</returns>
    public Task StartAsync(CancellationToken cancellationToken = default) =>
        InitializeAsync(cancellationToken);

    /// <summary>Initializes the provider and runs a host-supplied request to warm its runtime.</summary>
    /// <param name="request">Host-owned warmup request.</param>
    /// <param name="model">Model identifier used for warmup.</param>
    /// <param name="cancellationToken">Token used to cancel warmup.</param>
    /// <returns>The warmup response.</returns>
    public async Task<DecisionResponse> WarmupAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        return await InferAsync(request, model, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs inference while holding a drain lease on the current provider.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Model identifier passed to the owned provider.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The provider response.</returns>
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var provider = await GetOrCreateAsync(
            explicitInitialization: false,
            cancellationToken).ConfigureAwait(false);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed || _retiring || !ReferenceEquals(provider, _provider))
                throw new ThemisException("The decision provider is retiring or unavailable.");
            if (_activeCalls++ == 0)
                _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            return await provider.InferAsync(request, model, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await ReleaseCallAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Stops new inference, waits for active calls to drain, and disposes the owned provider.</summary>
    /// <param name="cancellationToken">Token used to cancel the drain wait.</param>
    /// <returns>A task that completes after the provider has been retired.</returns>
    public async Task RetireAsync(CancellationToken cancellationToken = default)
    {
        using var activity = DecisionInferenceDiagnostics.ActivitySource.StartActivity("decision.provider.retire");
        Task<IDecisionInferenceProvider>? initialization;
        Task drained;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (_retiring)
                throw new ThemisException("A provider retirement is already in progress.");
            _retiring = true;
            initialization = _initialization;
            drained = _activeCalls == 0 ? Task.CompletedTask : _drained.Task;
        }
        finally
        {
            _gate.Release();
        }

        IDecisionInferenceProvider? provider = null;
        try
        {
            if (initialization is not null)
                _ = await initialization.WaitAsync(cancellationToken).ConfigureAwait(false);
            await drained.WaitAsync(cancellationToken).ConfigureAwait(false);
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                provider = _provider;
                _provider = null;
                _initialization = null;
            }
            finally
            {
                _gate.Release();
            }
        }
        catch
        {
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                _retiring = false;
            }
            finally
            {
                _gate.Release();
            }

            throw;
        }

        try
        {
            await DisposeProviderAsync(provider).ConfigureAwait(false);
            activity?.SetTag("outcome", "success");
        }
        finally
        {
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (!_disposed)
                    _retiring = false;
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    /// <summary>Cancels initialization, drains active calls, and disposes the owned provider.</summary>
    /// <returns>A task that completes after shutdown.</returns>
    public async ValueTask DisposeAsync()
    {
        Task<IDecisionInferenceProvider>? initialization;
        Task drained;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
                return;
            _disposed = true;
            _retiring = true;
            initialization = _initialization;
            drained = _activeCalls == 0 ? Task.CompletedTask : _drained.Task;
        }
        finally
        {
            _gate.Release();
        }

        _shutdown.Cancel();
        Exception? initializationFailure = null;
        if (initialization is not null)
        {
            try
            {
                _ = await initialization.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                initializationFailure = exception;
            }
        }
        await drained.ConfigureAwait(false);

        IDecisionInferenceProvider? provider;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            provider = _provider;
            _provider = null;
            _initialization = null;
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            await DisposeProviderAsync(provider).ConfigureAwait(false);
        }
        finally
        {
            _shutdown.Dispose();
        }
        if (initializationFailure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(initializationFailure).Throw();
    }

    private async Task<IDecisionInferenceProvider> GetOrCreateAsync(
        bool explicitInitialization,
        CancellationToken cancellationToken)
    {
        Task<IDecisionInferenceProvider> initialization;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (_retiring)
                throw new ThemisException("The decision provider is retiring.");
            if (_provider is not null)
                return _provider;
            if (!explicitInitialization && _activationMode is not DecisionProviderActivationMode.FirstUse)
                throw new ThemisException("The host must initialize the decision provider before inference.");
            _initialization ??= CreateProviderAsync();
            initialization = _initialization;
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            return await initialization.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (ReferenceEquals(_initialization, initialization) &&
                    (initialization.IsFaulted || initialization.IsCanceled))
                    _initialization = null;
            }
            finally
            {
                _gate.Release();
            }

            throw;
        }
    }

    private async Task<IDecisionInferenceProvider> CreateProviderAsync()
    {
        var provider = await _providerFactory(_shutdown.Token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The decision provider factory returned null.");
        var disposed = false;
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            disposed = _disposed;
            if (!disposed)
                _provider = provider;
        }
        finally
        {
            _gate.Release();
        }
        if (disposed)
        {
            await DisposeProviderAsync(provider).ConfigureAwait(false);
            throw new ObjectDisposedException(nameof(DecisionProviderLifecycle));
        }

        return provider;
    }

    private async Task ReleaseCallAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (--_activeCalls == 0)
                _drained.TrySetResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async ValueTask DisposeProviderAsync(IDecisionInferenceProvider? provider)
    {
        if (provider is IAsyncDisposable asyncDisposable)
            await asyncDisposable.DisposeAsync().ConfigureAwait(false);
        else if (provider is IDisposable disposable)
            disposable.Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(DecisionProviderLifecycle));
    }

    private static TaskCompletionSource CompletedSignal()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        completion.SetResult();
        return completion;
    }
}

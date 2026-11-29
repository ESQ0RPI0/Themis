using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Core.Configuration;
using Themis.Inference.Artifacts;
using Themis.Inference.Onnx;
using Themis.Common.Exceptions;

namespace Themis.Inference.Providers;

/// <summary>Resolves an ONNX bundle asynchronously and delegates inference to it.</summary>
internal sealed class RemoteModelDecisionInferenceProvider :
    IDecisionInferenceProvider,
    IDecisionInferenceBatchInitializer,
    IDisposable
{
    private readonly Func<CancellationToken, Task<string>> _resolveBundle;
    private readonly string _sourceName;
    private readonly string _sourceRevision;
    private readonly IInferenceRuntimeInitializer _runtimeInitializer;
    private readonly ILogger<RemoteModelDecisionInferenceProvider> _logger;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly IReadOnlyList<IOnnxExecutionProviderPolicy> _executionProviderPolicies;
    private readonly IReadOnlyList<IOnnxDecisionContractFactory> _contractFactories;
    private readonly RlcdInputOptions _rlcdInputOptions;
    private readonly ThemisProviderConfiguration? _providerConfiguration;
    private readonly CancellationTokenSource _disposeCancellation = new();
    private readonly object _lifecycleLock = new();
    private readonly InferenceArtifactBundleLoader _bundleLoader;
    private readonly Task _initializationTask;
    private IDecisionInferenceProvider? _provider;
    private string? _modelId;
    private int _activeOperationCount;
    private bool _disposed;

    /// <summary>Creates a remote ONNX model provider and starts acquisition.</summary>
    /// <param name="artifactSource">Source used to acquire the model bundle.</param>
    /// <param name="reference">Remote model reference.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the inference session is created.</param>
    /// <param name="loggerFactory">Optional factory for provider-specific loggers.</param>
    public RemoteModelDecisionInferenceProvider(
        IModelArtifactSource artifactSource,
        ModelArtifactReference reference,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory = null)
        : this(
            CreateBundleResolver(artifactSource, reference),
            reference.RepositoryId,
            reference.Revision,
            runtimeInitializer,
            loggerFactory,
            null,
            null)
    {
    }

    /// <summary>Creates a remote ONNX model provider with execution-provider policies.</summary>
    /// <param name="artifactSource">Source used to acquire the model bundle.</param>
    /// <param name="reference">Remote model reference.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the inference session is created.</param>
    /// <param name="loggerFactory">Optional factory for provider-specific loggers.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific selection, session, and run policies.</param>
    public RemoteModelDecisionInferenceProvider(
        IModelArtifactSource artifactSource,
        ModelArtifactReference reference,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies)
        : this(
            CreateBundleResolver(artifactSource, reference),
            reference.RepositoryId,
            reference.Revision,
            runtimeInitializer,
            loggerFactory,
            executionProviderPolicies,
            null)
    {
    }

    /// <summary>Creates a remote ONNX model provider with execution-provider policies and RLCD input limits.</summary>
    /// <param name="artifactSource">Source used to acquire the model bundle.</param>
    /// <param name="reference">Remote model reference.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the inference session is created.</param>
    /// <param name="loggerFactory">Optional factory for provider-specific loggers.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific selection, session, and run policies.</param>
    /// <param name="rlcdInputOptions">Optional token-budget policy for RLCD input preprocessing.</param>
    /// <param name="providerConfiguration">Optional provider-specific artifact path overrides.</param>
    /// <param name="contractFactories">Optional custom model-contract factories.</param>
    public RemoteModelDecisionInferenceProvider(
        IModelArtifactSource artifactSource,
        ModelArtifactReference reference,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies,
        RlcdInputOptions? rlcdInputOptions,
        ThemisProviderConfiguration? providerConfiguration = null,
        IEnumerable<IOnnxDecisionContractFactory>? contractFactories = null)
        : this(
            CreateBundleResolver(artifactSource, reference),
            reference.RepositoryId,
            reference.Revision,
            runtimeInitializer,
            loggerFactory,
            executionProviderPolicies,
            rlcdInputOptions,
            providerConfiguration,
            contractFactories)
    {
    }

    /// <summary>Creates a deferred ONNX provider using a custom asynchronous bundle resolver.</summary>
    /// <param name="resolveBundle">Resolves or packs the bundle directory.</param>
    /// <param name="sourceName">Source label used for diagnostics.</param>
    /// <param name="sourceRevision">Source revision used for diagnostics.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the inference session is created.</param>
    /// <param name="loggerFactory">Optional factory for provider-specific loggers.</param>
    /// <param name="executionProviderPolicies">Optional execution-provider policies.</param>
    /// <param name="rlcdInputOptions">Optional token-budget policy for RLCD input preprocessing.</param>
    /// <param name="providerConfiguration">Optional provider-specific artifact path overrides.</param>
    /// <param name="contractFactories">Optional custom model-contract factories.</param>
    public RemoteModelDecisionInferenceProvider(
        Func<CancellationToken, Task<string>> resolveBundle,
        string sourceName,
        string sourceRevision,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies,
        RlcdInputOptions? rlcdInputOptions,
        ThemisProviderConfiguration? providerConfiguration = null,
        IEnumerable<IOnnxDecisionContractFactory>? contractFactories = null)
    {
        _resolveBundle = resolveBundle ?? throw new ArgumentNullException(nameof(resolveBundle));
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRevision);
        _sourceName = sourceName;
        _sourceRevision = sourceRevision;
        _runtimeInitializer = runtimeInitializer ?? throw new ArgumentNullException(nameof(runtimeInitializer));
        _loggerFactory = loggerFactory;
        _executionProviderPolicies = executionProviderPolicies?.ToArray() ?? [];
        _contractFactories = contractFactories?.ToArray() ?? [];
        _rlcdInputOptions = rlcdInputOptions ?? new RlcdInputOptions();
        _providerConfiguration = providerConfiguration;
        _logger = loggerFactory?.CreateLogger<RemoteModelDecisionInferenceProvider>()
            ?? NullLogger<RemoteModelDecisionInferenceProvider>.Instance;
        _bundleLoader = new InferenceArtifactBundleLoader(
            manifest => OnnxDecisionContractHandlerFactory.HasMatchingFactory(
                manifest,
                _contractFactories),
            manifest => OnnxDecisionContractHandlerFactory.ValidateCustomManifest(
                manifest,
                _contractFactories));
        _initializationTask = EnsureInitializedAsync(_disposeCancellation.Token);
    }

    private static Func<CancellationToken, Task<string>> CreateBundleResolver(
        IModelArtifactSource artifactSource,
        ModelArtifactReference reference)
    {
        ArgumentNullException.ThrowIfNull(artifactSource);
        ArgumentNullException.ThrowIfNull(reference);
        return cancellationToken => artifactSource.ResolveAsync(reference, cancellationToken);
    }

    /// <summary>Waits for model acquisition and evaluates a decision request.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Router model identifier.</param>
    /// <param name="cancellationToken">Token used to cancel acquisition or inference.</param>
    /// <returns>The typed decision response.</returns>
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        request.ValidateEnvelope();
        var (provider, modelId) = await AcquireProviderAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var response = await provider.InferAsync(request, modelId, cancellationToken).ConfigureAwait(false);
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Remote ONNX inference completed for {ModelId} with {QuestionCount} questions",
                    modelId,
                    request.Questions.Count);
            return response;
        }
        finally
        {
            ReleaseProvider();
        }
    }

    /// <inheritdoc />
    public async Task PrepareBatchAsync(
        IReadOnlyList<string> models,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count == 0)
            return;

        var (provider, modelId) = await AcquireProviderAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (provider is IDecisionInferenceBatchInitializer initializer)
                await initializer.PrepareBatchAsync([modelId], cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ReleaseProvider();
        }
    }

    /// <summary>Releases the runtime provider and initialization resources.</summary>
    public void Dispose()
    {
        IDisposable? providerToDispose = null;
        lock (_lifecycleLock)
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_activeOperationCount == 0)
            {
                providerToDispose = _provider as IDisposable;
                _provider = null;
            }
        }

        try
        {
            _disposeCancellation.Cancel();
        }
        finally
        {
            providerToDispose?.Dispose();
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Disposed remote ONNX provider for {ModelId}", _modelId);
        }
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        InferenceArtifactBundle? bundle = null;
        IDecisionInferenceProvider? createdProvider = null;
        try
        {
            var bundlePath = await _resolveBundle(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Resolved ONNX bundle for {Source} at revision {Revision}",
                    _sourceName,
                    _sourceRevision);
            bundle = _bundleLoader.Load(bundlePath);
            createdProvider = new OnnxDecisionInferenceProvider(
                bundle,
                new Microsoft.ML.OnnxRuntime.RunOptions(),
                _runtimeInitializer,
                _loggerFactory,
                _executionProviderPolicies,
                _rlcdInputOptions,
                _providerConfiguration,
                _contractFactories);

            lock (_lifecycleLock)
            {
                if (_disposed)
                {
                    if (createdProvider is IDisposable disposable)
                        disposable.Dispose();
                    createdProvider = null;
                    throw new ObjectDisposedException(nameof(RemoteModelDecisionInferenceProvider));
                }

                _modelId = bundle.Manifest.ModelId;
                _provider = createdProvider;
                createdProvider = null;
            }
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Initialized remote ONNX provider for {ModelId}", _modelId);
        }
        catch (OperationCanceledException)
        {
            if (createdProvider is IDisposable disposable)
                disposable.Dispose();
            bundle?.Dispose();
            throw;
        }
        catch (ObjectDisposedException) when (_disposed)
        {
            if (createdProvider is IDisposable disposable)
                disposable.Dispose();
            bundle?.Dispose();
            throw;
        }
        catch (Exception exception)
        {
            if (createdProvider is IDisposable disposable)
                disposable.Dispose();
            bundle?.Dispose();
            _logger.LogError(
                exception,
                "Failed to initialize ONNX model from {Source} at revision {Revision}",
                _sourceName,
                _sourceRevision);
            throw;
        }
    }

    private async Task<(IDecisionInferenceProvider Provider, string ModelId)> AcquireProviderAsync(
        CancellationToken cancellationToken)
    {
        await _initializationTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        lock (_lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var provider = _provider
                ?? throw new ThemisException("The remote ONNX provider was not initialized.");
            var modelId = _modelId
                ?? throw new ThemisException("The remote ONNX model identifier was not initialized.");
            _activeOperationCount++;
            return (provider, modelId);
        }
    }

    private void ReleaseProvider()
    {
        IDisposable? providerToDispose = null;
        lock (_lifecycleLock)
        {
            if (--_activeOperationCount == 0 && _disposed)
            {
                providerToDispose = _provider as IDisposable;
                _provider = null;
            }
        }

        providerToDispose?.Dispose();
    }
}

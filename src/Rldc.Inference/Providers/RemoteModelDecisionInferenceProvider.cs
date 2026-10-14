using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core;
using Rldc.Core.Interfaces;
using Rldc.Inference.Artifacts;

namespace Rldc.Inference.Providers;

/// <summary>Acquires a remote ONNX model and delegates inference to it.</summary>
internal sealed class RemoteModelDecisionInferenceProvider :
    IDecisionInferenceProvider,
    IDecisionInferenceBatchInitializer,
    IDisposable
{
    private readonly IModelArtifactSource _artifactSource;
    private readonly ModelArtifactReference _reference;
    private readonly IInferenceRuntimeInitializer _runtimeInitializer;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly InferenceArtifactBundleLoader _bundleLoader = new();
    private readonly Task _initializationTask;
    private IDecisionInferenceProvider? _provider;
    private string? _modelId;
    private bool _disposed;

    /// <summary>Creates a remote ONNX model provider and starts acquisition.</summary>
    /// <param name="artifactSource">Source used to acquire the model bundle.</param>
    /// <param name="reference">Remote model reference.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the inference session is created.</param>
    public RemoteModelDecisionInferenceProvider(
        IModelArtifactSource artifactSource,
        ModelArtifactReference reference,
        IInferenceRuntimeInitializer runtimeInitializer)
    {
        _artifactSource = artifactSource ?? throw new ArgumentNullException(nameof(artifactSource));
        _reference = reference ?? throw new ArgumentNullException(nameof(reference));
        _runtimeInitializer = runtimeInitializer ?? throw new ArgumentNullException(nameof(runtimeInitializer));
        _initializationTask = EnsureInitializedAsync(CancellationToken.None);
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
        await _initializationTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        var provider = _provider
            ?? throw new InvalidOperationException("The remote ONNX provider was not initialized.");
        var modelId = _modelId
            ?? throw new InvalidOperationException("The remote ONNX model identifier was not initialized.");
        return await provider.InferAsync(request, modelId, cancellationToken).ConfigureAwait(false);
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

        await _initializationTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        var provider = _provider
            ?? throw new InvalidOperationException("The remote ONNX provider was not initialized.");
        var modelId = _modelId
            ?? throw new InvalidOperationException("The remote ONNX model identifier was not initialized.");
        if (provider is IDecisionInferenceBatchInitializer initializer)
            await initializer.PrepareBatchAsync([modelId], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Releases the runtime provider and initialization resources.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        if (_provider is IDisposable disposable)
            disposable.Dispose();
        _initializationGate.Dispose();
        _disposed = true;
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (_provider is not null)
            return;

        await _initializationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_provider is not null)
                return;

            var bundlePath = await _artifactSource.ResolveAsync(_reference, cancellationToken).ConfigureAwait(false);
            var bundle = _bundleLoader.Load(bundlePath);
            try
            {
                _modelId = bundle.Manifest.ModelId;
                _provider = new OnnxDecisionInferenceProvider(
                    bundle,
                    new Microsoft.ML.OnnxRuntime.RunOptions(),
                    _runtimeInitializer);
            }
            catch
            {
                bundle.Dispose();
                throw;
            }
        }
        finally
        {
            _initializationGate.Release();
        }
    }
}

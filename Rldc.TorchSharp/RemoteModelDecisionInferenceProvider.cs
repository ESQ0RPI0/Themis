using Rldc.Common;
using Rldc.Core;

namespace Rldc.TorchSharp;

/// <summary>Lazily acquires a remote model and delegates inference to its declared runtime.</summary>
public sealed class RemoteModelDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private readonly IModelArtifactSource _artifactSource;
    private readonly ModelArtifactReference _reference;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly TorchSharpArtifactBundleLoader _bundleLoader = new();
    private IDecisionInferenceProvider? _provider;
    private string? _modelId;
    private bool _disposed;

    /// <summary>Creates a lazy remote model provider.</summary>
    /// <param name="artifactSource">Source used to acquire the model bundle.</param>
    /// <param name="reference">Remote model reference.</param>
    public RemoteModelDecisionInferenceProvider(
        IModelArtifactSource artifactSource,
        ModelArtifactReference reference)
    {
        _artifactSource = artifactSource ?? throw new ArgumentNullException(nameof(artifactSource));
        _reference = reference ?? throw new ArgumentNullException(nameof(reference));
    }

    /// <summary>Acquires the configured model when the first inference request arrives.</summary>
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
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        return await _provider!.InferAsync(request, _modelId!, cancellationToken).ConfigureAwait(false);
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
                _provider = bundle.Manifest.Runtime.Equals("onnx", StringComparison.OrdinalIgnoreCase)
                    ? new OnnxDecisionInferenceProvider(bundle)
                    : new TorchSharpDecisionInferenceProvider(bundle);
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

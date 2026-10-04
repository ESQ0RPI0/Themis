using Microsoft.ML.OnnxRuntime;
using Rldc.Common.Responses;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Providers;
using Rldc.TestSupport;
using System.Diagnostics;

namespace Rldc.Tests.Fixtures;

internal sealed class OnnxIntegrationTestFixture : IDisposable
{
    private readonly SemaphoreSlim _inferenceGate = new(1, 1);
    private readonly OnnxDecisionInferenceProvider _provider;
    private bool _disposed;

    private OnnxIntegrationTestFixture(
        OnnxDecisionInferenceProvider provider,
        string modelId,
        LayaIntegrationModelVariant modelVariant,
        OnnxIntegrationMemorySnapshot beforeModelLoad,
        OnnxIntegrationMemorySnapshot afterProviderLoad)
    {
        _provider = provider;
        ModelId = modelId;
        ModelVariant = modelVariant;
        BeforeModelLoad = beforeModelLoad;
        AfterProviderLoad = afterProviderLoad;
    }

    /// <summary>Gets the model identifier loaded by this fixture's provider.</summary>
    public string ModelId { get; }

    /// <summary>Gets the precision variant loaded by this fixture's provider.</summary>
    public LayaIntegrationModelVariant ModelVariant { get; }

    /// <summary>Gets the memory snapshot captured immediately before loading the model.</summary>
    public OnnxIntegrationMemorySnapshot BeforeModelLoad { get; }

    /// <summary>Gets the memory snapshot captured immediately after creating this fixture's provider.</summary>
    public OnnxIntegrationMemorySnapshot AfterProviderLoad { get; }

    /// <summary>Downloads and loads a model fixture for the current test.</summary>
    /// <param name="modelVariant">Model precision variant to load.</param>
    /// <returns>A disposable integration fixture.</returns>
    public static Task<OnnxIntegrationTestFixture> SetUpAsync(
        LayaIntegrationModelVariant modelVariant = LayaIntegrationModelVariant.Default) =>
        CreateAsync(modelVariant);

    /// <summary>Runs inference through this fixture's provider without overlapping another request.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>The typed decision response produced by this fixture's provider.</returns>
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));

        await _inferenceGate.WaitAsync(cancellationToken);
        try
        {
            return await _provider.InferAsync(request, ModelId, cancellationToken);
        }
        finally
        {
            _inferenceGate.Release();
        }
    }

    private static async Task<OnnxIntegrationTestFixture> CreateAsync(
        LayaIntegrationModelVariant modelVariant)
    {
        var bundlePath = await LayaIntegrationModelBundles.EnsureBundleAsync(modelVariant)
            .ConfigureAwait(false);

        using var process = Process.GetCurrentProcess();
        var beforeModelLoad = OnnxIntegrationMemorySnapshot.Capture(process);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var modelId = bundle.Manifest.ModelId;
        var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var afterProviderLoad = OnnxIntegrationMemorySnapshot.Capture(process);
        return new OnnxIntegrationTestFixture(
            provider,
            modelId,
            modelVariant,
            beforeModelLoad,
            afterProviderLoad);
    }

    /// <summary>Releases the provider and inference gate owned by this test fixture.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        try
        {
            _provider.Dispose();
        }
        finally
        {
            _inferenceGate.Dispose();
            _disposed = true;
        }
    }
}

using Microsoft.ML.OnnxRuntime;
using Rldc.Common.Responses;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Providers;
using Rldc.TestSupport;
using System.Diagnostics;
using System.Collections.Concurrent;

namespace Rldc.Tests.Fixtures;

internal sealed class OnnxIntegrationTestFixture
{
    private static readonly ConcurrentDictionary<
        LayaIntegrationModelVariant,
        Lazy<Task<OnnxIntegrationTestFixture>>> Shared =
            new();

    private readonly SemaphoreSlim _inferenceGate = new(1, 1);
    private readonly OnnxDecisionInferenceProvider _provider;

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

    /// <summary>Gets the model identifier loaded by the shared provider.</summary>
    public string ModelId { get; }

    /// <summary>Gets the precision variant loaded by the shared provider.</summary>
    public LayaIntegrationModelVariant ModelVariant { get; }

    /// <summary>Gets the memory snapshot captured immediately before loading the shared model.</summary>
    public OnnxIntegrationMemorySnapshot BeforeModelLoad { get; }

    /// <summary>Gets the memory snapshot captured immediately after creating the shared provider.</summary>
    public OnnxIntegrationMemorySnapshot AfterProviderLoad { get; }

    /// <summary>Downloads and loads a shared model fixture on first use.</summary>
    /// <param name="modelVariant">Model precision variant to load.</param>
    /// <returns>The process-wide integration fixture.</returns>
    public static Task<OnnxIntegrationTestFixture> SetUpAsync(
        LayaIntegrationModelVariant modelVariant = LayaIntegrationModelVariant.Default) =>
        Shared.GetOrAdd(
            modelVariant,
            static variant => new Lazy<Task<OnnxIntegrationTestFixture>>(
                () => CreateAsync(variant),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;

    /// <summary>Runs inference through the shared provider without overlapping another integration request.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>The typed decision response produced by the shared provider.</returns>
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

    /// <summary>Disposes the shared provider after all tests in the assembly have completed.</summary>
    public static async Task TearDownAsync()
    {
        var createdFixtures = Shared.Values
            .Where(static fixture => fixture.IsValueCreated)
            .Select(static fixture => fixture.Value)
            .ToArray();
        foreach (var fixture in await Task.WhenAll(createdFixtures).ConfigureAwait(false))
            fixture.Dispose();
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

    private void Dispose()
    {
        try
        {
            _provider.Dispose();
        }
        finally
        {
            _inferenceGate.Dispose();
        }
    }
}

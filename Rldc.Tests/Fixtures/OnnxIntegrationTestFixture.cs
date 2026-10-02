using Microsoft.ML.OnnxRuntime;
using System.Diagnostics;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Providers;

namespace Rldc.Tests.Fixtures;

internal sealed class OnnxIntegrationTestFixture
{
    private const string ModelSourceEnvironmentVariable = "RLDC_LAYA_ONNX_SOURCE";
    private const string ModelRootEnvironmentVariable = "RLDC_MODEL_PATH";
    private const string DefaultModelSource = "https://huggingface.co/sevenreasons/laya-onnx-fp16";
    private const string BundleDirectoryName = "sevenreasons-laya-onnx-fp16";
    private static readonly Lazy<OnnxIntegrationTestFixture> Shared = new(Create);

    private readonly SemaphoreSlim _inferenceGate = new(1, 1);
    private readonly OnnxDecisionInferenceProvider _provider;

    private OnnxIntegrationTestFixture(
        OnnxDecisionInferenceProvider provider,
        string modelId,
        OnnxIntegrationMemorySnapshot beforeModelLoad,
        OnnxIntegrationMemorySnapshot afterProviderLoad)
    {
        _provider = provider;
        ModelId = modelId;
        BeforeModelLoad = beforeModelLoad;
        AfterProviderLoad = afterProviderLoad;
    }

    /// <summary>Gets the model identifier loaded by the shared provider.</summary>
    public string ModelId { get; }

    /// <summary>Gets the memory snapshot captured immediately before loading the shared model.</summary>
    public OnnxIntegrationMemorySnapshot BeforeModelLoad { get; }

    /// <summary>Gets the memory snapshot captured immediately after creating the shared provider.</summary>
    public OnnxIntegrationMemorySnapshot AfterProviderLoad { get; }

    /// <summary>Loads the shared model fixture on first use and returns it for the current test.</summary>
    /// <returns>The process-wide integration fixture.</returns>
    public static OnnxIntegrationTestFixture SetUp() => Shared.Value;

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
    public static void TearDown()
    {
        if (Shared.IsValueCreated)
            Shared.Value.Dispose();
    }

    private static OnnxIntegrationTestFixture Create()
    {
        var modelSource = GetEnvironmentValueOrDefault(ModelSourceEnvironmentVariable, DefaultModelSource);
        var modelRoot = Environment.GetEnvironmentVariable(ModelRootEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(modelRoot))
        {
            Assert.Inconclusive(
                $"Set {ModelRootEnvironmentVariable} to the absolute directory containing prepared model bundles.");
        }

        if (!Path.IsPathRooted(modelRoot))
            Assert.Fail($"{ModelRootEnvironmentVariable} must contain an absolute directory path.");

        var bundlePath = Path.Combine(modelRoot, BundleDirectoryName);
        if (!Directory.Exists(bundlePath))
        {
            Assert.Inconclusive(
                $"Prepared bundle '{bundlePath}' was not found. " +
                $"Prepare {modelSource} with Rldc.ModelTools. Change BundleDirectoryName in this test " +
                "to select another bundle directory.");
        }

        using var process = Process.GetCurrentProcess();
        var beforeModelLoad = OnnxIntegrationMemorySnapshot.Capture(process);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var modelId = bundle.Manifest.ModelId;
        var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var afterProviderLoad = OnnxIntegrationMemorySnapshot.Capture(process);
        return new OnnxIntegrationTestFixture(provider, modelId, beforeModelLoad, afterProviderLoad);
    }

    private static string GetEnvironmentValueOrDefault(string name, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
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

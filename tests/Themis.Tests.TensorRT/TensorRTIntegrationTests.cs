using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.TestSupport;

namespace Themis.Tests.TensorRT;

/// <summary>Verifies TensorRT model execution and profile placement on available hardware.</summary>
[TestClass]
[DoNotParallelize]
public sealed class TensorRTIntegrationTests
{
    private const string TensorRTProviderName = "TensorrtExecutionProvider";

    /// <summary>Checks typed answers and TensorRT execution-provider placement in the runtime profile.</summary>
    [TestMethod]
    [TestCategory("TensorRTIntegration")]
    public async Task InferAsync_WhenTensorRTAcceleratorIsAvailable_ExecutesModelOnTensorRT()
    {
        var tensorRtDevices = OrtEnv.Instance().GetEpDevices()
            .Where(device =>
                device.EpName.Equals(TensorRTProviderName, StringComparison.OrdinalIgnoreCase) &&
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
            .ToArray();
        if (tensorRtDevices.Length == 0)
        {
            Assert.Inconclusive(
                $"No TensorRT GPU device is available. Registered devices: " +
                $"[{string.Join(", ", OrtEnv.Instance().GetEpDevices().Select(
                    static device => $"{device.EpName}:{device.HardwareDevice.Type}"))}].");
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-tensorrt-profile-{Guid.NewGuid():N}");
        var profilePrefix = Path.Combine(profileDirectory, "laya-tensorrt");
        Directory.CreateDirectory(profileDirectory);
        try
        {
            var configuration = new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                RequiredExecutionProviderName = TensorRTProviderName,
                ProfileFilePrefix = profilePrefix
            };
            var services = new ServiceCollection();
            services.AddThemisTensorRT(configuration);
            using var serviceProvider = services.BuildServiceProvider();
            var runtimeInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            await runtimeInitializer.InitializeAsync(CancellationToken.None);

            var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
                RlcdIntegrationModelVariant.Default,
                CancellationToken.None);
            var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            Themis.Common.Responses.DecisionResponse response;
            using (var inferenceProvider = new OnnxDecisionInferenceProvider(
                bundle,
                new RunOptions(),
                runtimeInitializer,
                loggerFactory: null,
                executionProviderPolicies: serviceProvider.GetServices<IOnnxExecutionProviderPolicy>()))
            {
                response = await inferenceProvider.InferAsync(
                    RlcdIntegrationRequests.CreateTypedDecisionRequest(),
                    bundle.Manifest.ModelId,
                    CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(2));
            }

            Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
            Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
            Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);

            var profilePath = Directory.EnumerateFiles(
                    profileDirectory,
                    $"{Path.GetFileName(profilePrefix)}*.json")
                .SingleOrDefault()
                ?? throw new InvalidOperationException("ONNX Runtime did not produce a TensorRT profiling trace.");
            var executedProviders = ReadProfileProviders(profilePath);
            Assert.IsTrue(
                executedProviders.Contains(TensorRTProviderName, StringComparer.OrdinalIgnoreCase),
                $"No model nodes executed on {TensorRTProviderName}. " +
                $"Profile providers: [{string.Join(", ", executedProviders)}].");
        }
        finally
        {
            Directory.Delete(profileDirectory, recursive: true);
        }
    }

    private static IReadOnlyCollection<string> ReadProfileProviders(string profilePath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(profilePath));
        return document.RootElement.EnumerateArray()
            .Where(static item => item.TryGetProperty("args", out var arguments) &&
                                  arguments.TryGetProperty("provider", out _))
            .Select(static item => item.GetProperty("args").GetProperty("provider").GetString())
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

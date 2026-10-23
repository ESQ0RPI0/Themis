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

namespace Themis.Tests.Cuda;

[TestClass]
[DoNotParallelize]
public sealed class CudaIntegrationTests
{
    private const string CudaProviderName = "CUDAExecutionProvider";

    [TestMethod]
    [TestCategory("CUDAIntegration")]
    public async Task InferAsync_WhenCudaAcceleratorIsAvailable_ExecutesModelOnCuda()
    {
        var cudaDevices = OrtEnv.Instance().GetEpDevices()
            .Where(device =>
                device.EpName.Equals(CudaProviderName, StringComparison.OrdinalIgnoreCase) &&
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
            .ToArray();
        if (cudaDevices.Length == 0)
        {
            Assert.Inconclusive(
                $"No CUDA GPU device is available. Registered devices: " +
                $"[{string.Join(", ", OrtEnv.Instance().GetEpDevices().Select(
                    static device => $"{device.EpName}:{device.HardwareDevice.Type}"))}].");
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-cuda-profile-{Guid.NewGuid():N}");
        var profilePrefix = Path.Combine(profileDirectory, "laya-cuda");
        Directory.CreateDirectory(profileDirectory);
        try
        {
            var configuration = new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                RequiredExecutionProviderName = CudaProviderName,
                ProfileFilePrefix = profilePrefix
            };
            var services = new ServiceCollection();
            services.AddThemisCuda(configuration);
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
                ?? throw new InvalidOperationException("ONNX Runtime did not produce a CUDA profiling trace.");
            var executedProviders = ReadProfileProviders(profilePath);
            Assert.IsTrue(
                executedProviders.Contains(CudaProviderName, StringComparer.OrdinalIgnoreCase),
                $"No model nodes executed on {CudaProviderName}. " +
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

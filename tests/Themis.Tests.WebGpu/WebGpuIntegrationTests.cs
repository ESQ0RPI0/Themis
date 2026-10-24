using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.EP.WebGpu;
using System.Runtime.InteropServices;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.TestSupport;

namespace Themis.Tests.WebGpu;

[TestClass]
[DoNotParallelize]
public sealed class WebGpuIntegrationTests
{
    [TestMethod]
    [TestCategory("WebGpuIntegration")]
    public async Task InferAsync_WhenWebGpuAcceleratorIsAvailable_ExecutesModelOnWebGpu()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture is not Architecture.X64)
        {
            Assert.Inconclusive("The WebGPU prototype integration test currently requires Linux x64.");
            return;
        }

        if (!NativeLibrary.TryLoad("libvulkan.so.1", out var vulkanLoader))
        {
            Assert.Inconclusive("The system Vulkan loader libvulkan.so.1 is unavailable.");
            return;
        }

        NativeLibrary.Free(vulkanLoader);

        var discoveryServices = new ServiceCollection();
        discoveryServices.AddThemisWebGpu(new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator
        });
        using var discoveryServiceProvider = discoveryServices.BuildServiceProvider();
        var discoveryInitializer =
            discoveryServiceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        await discoveryInitializer.InitializeAsync(CancellationToken.None);

        var executionProviderName = WebGpuEp.GetEpName();
        var acceleratorDevices = OrtEnv.Instance().GetEpDevices()
            .Where(device =>
                device.EpName.Equals(executionProviderName, StringComparison.OrdinalIgnoreCase) &&
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
            .ToArray();
        if (acceleratorDevices.Length == 0)
        {
            var requiredServices = new ServiceCollection();
            requiredServices.AddThemisWebGpu();
            using var requiredServiceProvider = requiredServices.BuildServiceProvider();
            var requiredInitializer =
                requiredServiceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            try
            {
                await requiredInitializer.InitializeAsync(CancellationToken.None);
            }
            catch (ThemisException exception) when (
                exception.Message.Contains("no WebGPU GPU is available", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Inconclusive(
                    $"No WebGPU GPU is available; required-device failure was explicit. " +
                    $"Registered devices: [{string.Join(", ", OrtEnv.Instance().GetEpDevices().Select(
                        static device => $"{device.EpName}:{device.HardwareDevice.Type}"))}].");
                return;
            }

            Assert.Fail("WebGPU initialization did not reject the missing required GPU.");
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-webgpu-profile-{Guid.NewGuid():N}");
        var profilePrefix = Path.Combine(profileDirectory, "laya-webgpu");
        Directory.CreateDirectory(profileDirectory);
        try
        {
            var configuration = new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                RequiredExecutionProviderName = executionProviderName,
                ProfileFilePrefix = profilePrefix
            };
            var services = new ServiceCollection();
            services.AddThemisWebGpu(configuration);
            using var serviceProvider = services.BuildServiceProvider();
            var runtimeInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            await runtimeInitializer.InitializeAsync(CancellationToken.None);

            var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
                RlcdIntegrationModelVariant.Default,
                CancellationToken.None);
            var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            using var inferenceProvider = new OnnxDecisionInferenceProvider(
                bundle,
                new RunOptions(),
                runtimeInitializer,
                loggerFactory: null,
                executionProviderPolicies: serviceProvider.GetServices<IOnnxExecutionProviderPolicy>());
            var response = await inferenceProvider.InferAsync(
                RlcdIntegrationRequests.CreateTypedDecisionRequest(),
                bundle.Manifest.ModelId,
                CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(2));

            Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
            Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
            Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);

            var profilePath = Directory.EnumerateFiles(
                    profileDirectory,
                    $"{Path.GetFileName(profilePrefix)}*.json")
                .SingleOrDefault()
                ?? throw new InvalidOperationException("ONNX Runtime did not produce a WebGPU profiling trace.");
            var executedProviders = ReadProfileProviders(profilePath);
            Assert.IsTrue(
                executedProviders.Contains(executionProviderName, StringComparer.OrdinalIgnoreCase),
                $"No model nodes executed on {executionProviderName}. " +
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

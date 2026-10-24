using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.TestSupport;

namespace Themis.Tests.Inference.Integration;

[TestClass]
[DoNotParallelize]
public sealed class MIGraphXIntegrationTests
{
    private const string PluginLibraryEnvironmentVariable = "THEMIS_MIGRAPHX_EP_LIBRARY";
    private const string ExecutionProviderName = "MIGraphXExecutionProvider";

    [TestMethod]
    [TestCategory("MIGraphXIntegration")]
    public async Task InferAsync_WhenMIGraphXGpuIsAvailable_ExecutesModelOnMIGraphX()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Inconclusive("MIGraphX integration requires Linux.");
            return;
        }

        var pluginLibraryPath = Environment.GetEnvironmentVariable(PluginLibraryEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(pluginLibraryPath))
        {
            Assert.Inconclusive(
                $"Set {PluginLibraryEnvironmentVariable} to an ONNX Runtime-compatible MIGraphX plugin library.");
            return;
        }

        var discoveryServices = new ServiceCollection();
        discoveryServices.AddThemisMIGraphX(
            pluginLibraryPath,
            new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.PreferAccelerator
            });
        using var discoveryServiceProvider = discoveryServices.BuildServiceProvider();
        var discoveryInitializer =
            discoveryServiceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        await discoveryInitializer.InitializeAsync(CancellationToken.None);

        var acceleratorDevices = OrtEnv.Instance().GetEpDevices()
            .Where(device =>
                device.EpName.Equals(ExecutionProviderName, StringComparison.OrdinalIgnoreCase) &&
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
            .ToArray();
        if (acceleratorDevices.Length == 0)
        {
            var requiredServices = new ServiceCollection();
            requiredServices.AddThemisMIGraphX(pluginLibraryPath);
            using var requiredServiceProvider = requiredServices.BuildServiceProvider();
            var requiredInitializer =
                requiredServiceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            try
            {
                await requiredInitializer.InitializeAsync(CancellationToken.None);
            }
            catch (ThemisException exception) when (
                exception.Message.Contains("no matching MIGraphX GPU", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Inconclusive(
                    $"No MIGraphX GPU is available; required-device failure was explicit. " +
                    $"Registered devices: [{string.Join(", ", OrtEnv.Instance().GetEpDevices().Select(
                        static device => $"{device.EpName}:{device.HardwareDevice.Type}"))}].");
                return;
            }

            Assert.Fail("MIGraphX initialization did not reject the missing required GPU.");
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-migraphx-profile-{Guid.NewGuid():N}");
        var profilePrefix = Path.Combine(profileDirectory, "laya-migraphx");
        Directory.CreateDirectory(profileDirectory);
        try
        {
            var configuration = new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                RequiredExecutionProviderName = ExecutionProviderName,
                ProfileFilePrefix = profilePrefix
            };
            var services = new ServiceCollection();
            services.AddThemisMIGraphX(pluginLibraryPath, configuration);
            using var serviceProvider = services.BuildServiceProvider();
            var runtimeInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            await runtimeInitializer.InitializeAsync(CancellationToken.None);

            var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
                RlcdIntegrationModelVariant.Default,
                CancellationToken.None);
            var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>();
            Themis.Common.Responses.DecisionResponse response;
            using (var inferenceProvider = new OnnxDecisionInferenceProvider(
                bundle,
                new RunOptions(),
                runtimeInitializer,
                loggerFactory: null,
                executionProviderPolicies: policies))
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
                ?? throw new InvalidOperationException("ONNX Runtime did not produce a MIGraphX profiling trace.");
            var executedProviders = ReadProfileProviders(profilePath);
            Assert.IsTrue(
                executedProviders.Contains(ExecutionProviderName, StringComparer.OrdinalIgnoreCase),
                $"No model nodes executed on {ExecutionProviderName}. " +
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

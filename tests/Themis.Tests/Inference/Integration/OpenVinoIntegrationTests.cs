using Intel.ML.OnnxRuntime.EP.OpenVINO;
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

namespace Themis.Tests.Inference.Integration;

[TestClass]
[DoNotParallelize]
public sealed class OpenVinoIntegrationTests
{
    [TestMethod]
    [TestCategory("OpenVINOIntegration")]
    public async Task InferAsync_WhenOpenVinoAcceleratorIsAvailable_ExecutesModelOnOpenVINO()
    {
        var discoveryServices = new ServiceCollection();
        discoveryServices.AddThemisOpenVINO(new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator
        });
        using var discoveryServiceProvider = discoveryServices.BuildServiceProvider();
        var discoveryInitializer =
            discoveryServiceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        await discoveryInitializer.InitializeAsync(CancellationToken.None);

        var executionProviderName = OpenVINOEp.GetEpName();
        var acceleratorDevices = OrtEnv.Instance().GetEpDevices()
            .Where(device =>
                device.EpName.Equals(executionProviderName, StringComparison.OrdinalIgnoreCase) &&
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU or OrtHardwareDeviceType.NPU)
            .ToArray();
        if (acceleratorDevices.Length == 0)
        {
            var requiredServices = new ServiceCollection();
            requiredServices.AddThemisOpenVINO(new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireAccelerator
            });
            using var requiredServiceProvider = requiredServices.BuildServiceProvider();
            var requiredInitializer =
                requiredServiceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            try
            {
                await requiredInitializer.InitializeAsync(CancellationToken.None);
            }
            catch (InvalidOperationException exception) when (
                exception.Message.Contains(
                    "no matching OpenVINO GPU or NPU",
                    StringComparison.OrdinalIgnoreCase))
            {
                Assert.Inconclusive(
                    $"No OpenVINO GPU or NPU is available; required-device failure was explicit. " +
                    $"Registered devices: [{string.Join(", ", OrtEnv.Instance().GetEpDevices().Select(
                        static device => $"{device.EpName}:{device.HardwareDevice.Type}"))}].");
                return;
            }

            Assert.Fail("OpenVINO initialization did not reject the missing required accelerator.");
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-openvino-profile-{Guid.NewGuid():N}");
        var profilePrefix = Path.Combine(profileDirectory, "laya-openvino");
        Directory.CreateDirectory(profileDirectory);
        try
        {
            var configuration = new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireAccelerator,
                RequiredExecutionProviderName = executionProviderName,
                ProfileFilePrefix = profilePrefix
            };
            var services = new ServiceCollection();
            services.AddThemisOpenVINO(configuration);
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
                ?? throw new InvalidOperationException("ONNX Runtime did not produce an OpenVINO profiling trace.");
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

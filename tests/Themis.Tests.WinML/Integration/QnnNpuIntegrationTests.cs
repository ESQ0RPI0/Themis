using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.TestSupport;
using System.Text.Json;

namespace Themis.Tests.WinML.Integration;

[TestClass]
[DoNotParallelize]
public sealed class QnnNpuIntegrationTests
{
    private const string QnnExecutionProviderName = "QNNExecutionProvider";

    [TestMethod]
    [TestCategory("QNNIntegration")]
    public async Task InferAsync_WhenQnnNpuIsRequired_ExecutesNodesOnQnn()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
        {
            Assert.Inconclusive("Windows ML dynamic providers require Windows 11 version 24H2 or later.");
            return;
        }

        var discovery = await GpuExecutionProviderTestSupport.EnsureRegisteredAsync(CancellationToken.None);
        TestContext.WriteLine(
            $"catalog_providers={string.Join(",", discovery.CatalogProviderStates)}; " +
            $"registered_devices={string.Join(",", discovery.RegisteredDeviceNames)}");
        var qnnNpuDeviceName = $"{QnnExecutionProviderName}:{OrtHardwareDeviceType.NPU}";
        if (!discovery.RegisteredDeviceNames.Contains(qnnNpuDeviceName, StringComparer.OrdinalIgnoreCase))
        {
            Assert.Inconclusive(
                $"Windows ML did not register a QNN NPU device. Registered devices: " +
                $"[{string.Join(", ", discovery.RegisteredDeviceNames)}].");
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-qnn-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDirectory);
        var profilePrefix = Path.Combine(profileDirectory, "laya-qnn");

        try
        {
            var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
                RlcdIntegrationModelVariant.Default,
                CancellationToken.None);
            var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var services = new ServiceCollection();
            services.AddThemisQNN(new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireAccelerator,
                RequiredExecutionProviderName = QnnExecutionProviderName,
                ProfileFilePrefix = profilePrefix
            });
            using var serviceProvider = services.BuildServiceProvider();
            var runtimeInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

            using (var inferenceProvider = new OnnxDecisionInferenceProvider(
                bundle,
                new RunOptions(),
                runtimeInitializer))
            {
                var response = await inferenceProvider.InferAsync(
                    RlcdIntegrationRequests.CreateTypedDecisionRequest(),
                    bundle.Manifest.ModelId,
                    CancellationToken.None);

                Assert.HasCount(3, response.Answers);
                Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
                Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
                Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
            }

            var profilePath = Directory.EnumerateFiles(
                    profileDirectory,
                    $"{Path.GetFileName(profilePrefix)}*.json")
                .SingleOrDefault();
            Assert.IsNotNull(profilePath, "ONNX Runtime did not produce a QNN profiling trace.");
            using var profile = JsonDocument.Parse(File.ReadAllText(profilePath));
            var executedProviders = profile.RootElement.EnumerateArray()
                .Where(static item => item.TryGetProperty("args", out var arguments) &&
                                      arguments.TryGetProperty("provider", out _))
                .Select(static item => item.GetProperty("args").GetProperty("provider").GetString())
                .Where(static provider => !string.IsNullOrWhiteSpace(provider))
                .ToArray();

            Assert.IsTrue(
                executedProviders.Contains(QnnExecutionProviderName, StringComparer.OrdinalIgnoreCase),
                $"No model nodes executed on {QnnExecutionProviderName}. " +
                $"Profile providers: [{string.Join(", ", executedProviders)}].");
        }
        finally
        {
            Directory.Delete(profileDirectory, recursive: true);
        }
    }

    public TestContext TestContext { get; set; } = null!;
}

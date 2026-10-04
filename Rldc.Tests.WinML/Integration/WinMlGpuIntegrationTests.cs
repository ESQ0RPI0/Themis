using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.Windows.AI.MachineLearning;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Requests;
using Rldc.Core.Interfaces;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Extensions;
using Rldc.Inference.Providers;
using Rldc.TestSupport;
using System.Diagnostics;
using System.Text.Json;

namespace Rldc.Tests.WinML.Integration;

[TestClass]
[DoNotParallelize]
public sealed class WinMlGpuIntegrationTests
{
    private const int WarmInferenceCount = 1;
    private const string DirectMlExecutionProviderName = "DmlExecutionProvider";

    [TestMethod]
    [TestCategory("WinMLIntegration")]
    public async Task InferAsync_WhenGpuIsRequired_ExecutesModelNodesOnGpuAndReportsTimings()
    {
        await RunGpuIntegrationAsync(requiredProviderName: null);
    }

    [TestMethod]
    [TestCategory("DirectMLIntegration")]
    public async Task InferAsync_WhenDirectMlIsAvailable_ExecutesModelNodesOnDirectMlAndReportsTimings()
    {
        await RunGpuIntegrationAsync(DirectMlExecutionProviderName);
    }

    public TestContext TestContext { get; set; } = null!;

    private async Task RunGpuIntegrationAsync(string? requiredProviderName)
    {
        var providerSetupStopwatch = Stopwatch.StartNew();
        await ExecutionProviderCatalog.GetDefault().EnsureAndRegisterCertifiedAsync();
        providerSetupStopwatch.Stop();
        var gpuProviderNames = OrtEnv.Instance().GetEpDevices()
            .Where(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
            .Select(static device => device.EpName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(providerName => requiredProviderName is null ||
                providerName.Equals(requiredProviderName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (gpuProviderNames.Length == 0)
        {
            var requirement = requiredProviderName is null
                ? "Windows ML did not register a GPU execution provider on this machine."
                : $"Windows ML did not register the {requiredProviderName} GPU execution provider on this machine.";
            Assert.Inconclusive(requirement);
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"rldc-winml-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDirectory);
        var profilePrefix = Path.Combine(profileDirectory, "laya-gpu");

        try
        {
            var modelPreparationStopwatch = Stopwatch.StartNew();
            var bundlePath = await LayaIntegrationModelBundles.EnsureBundleAsync(
                LayaIntegrationModelVariant.Default);
            modelPreparationStopwatch.Stop();
            var request = LayaIntegrationRequests.CreateTypedDecisionRequest();

            var services = new ServiceCollection();
            services.AddRldcWinML(new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                ProfileFilePrefix = profilePrefix
            });
            using var serviceProvider = services.BuildServiceProvider();
            var gpuInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            var gpuTimings = await RunAndMeasureAsync(bundlePath, request, gpuInitializer);

            var profilePath = Directory.EnumerateFiles(
                    profileDirectory,
                    $"{Path.GetFileName(profilePrefix)}*.json")
                .SingleOrDefault();
            Assert.IsNotNull(profilePath, "ONNX Runtime did not produce a GPU profiling trace.");
            var executedProviders = ReadProfileProviders(profilePath);
            var usedGpuProviders = executedProviders
                .Intersect(gpuProviderNames, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Assert.IsGreaterThan(
                0,
                usedGpuProviders.Length,
                $"No GPU provider executed model nodes. Available GPU providers: {string.Join(", ", gpuProviderNames)}; " +
                $"profile providers: {string.Join(", ", executedProviders)}.");

            TestContext.WriteLine(
                $"model={LayaIntegrationModelVariant.Default},gpu_providers={string.Join(",", usedGpuProviders)},"
                + $"winml_provider_setup_ms={providerSetupStopwatch.Elapsed.TotalMilliseconds:F3},"
                + $"required_provider={requiredProviderName ?? "any-gpu"},"
                + $"model_bundle_prepare_ms={modelPreparationStopwatch.Elapsed.TotalMilliseconds:F3},"
                + $"gpu_first_wall_ms={gpuTimings.FirstInferenceMilliseconds:F3},"
                + $"gpu_warm_mean_ms={gpuTimings.WarmMeanMilliseconds:F3},"
                + $"gpu_warm_p95_ms={gpuTimings.WarmP95Milliseconds:F3}");
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail(
                $"ONNX Runtime failed during {requiredProviderName ?? "GPU"} inference: {exception.Message}");
            throw;
        }
        finally
        {
            Directory.Delete(profileDirectory, recursive: true);
        }
    }

    private static async Task<InferenceTimings> RunAndMeasureAsync(
        string bundlePath,
        DecisionRequest request,
        IInferenceRuntimeInitializer runtimeInitializer)
    {
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var inferenceProvider = new OnnxDecisionInferenceProvider(
            bundle,
            new RunOptions(),
            runtimeInitializer);

        var firstInferenceStopwatch = Stopwatch.StartNew();
        var response = await inferenceProvider.InferAsync(request, bundle.Manifest.ModelId);
        firstInferenceStopwatch.Stop();
        AssertTypedAnswers(response);

        var warmLatencies = new double[WarmInferenceCount];
        for (var index = 0; index < warmLatencies.Length; index++)
        {
            var stopwatch = Stopwatch.StartNew();
            response = await inferenceProvider.InferAsync(request, bundle.Manifest.ModelId);
            stopwatch.Stop();
            warmLatencies[index] = stopwatch.Elapsed.TotalMilliseconds;
        }

        AssertTypedAnswers(response);
        Array.Sort(warmLatencies);
        return new(
            firstInferenceStopwatch.Elapsed.TotalMilliseconds,
            warmLatencies.Average(),
            warmLatencies[^1]);
    }

    private static void AssertTypedAnswers(Common.Responses.DecisionResponse response)
    {
        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
    }

    private static IReadOnlyCollection<string> ReadProfileProviders(string profilePath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(profilePath));
        return document.RootElement.EnumerateArray()
            .Where(static item => item.TryGetProperty("args", out var arguments) &&
                                  arguments.TryGetProperty("provider", out _))
            .Select(static item => item.GetProperty("args").GetProperty("provider").GetString())
            .Where(static provider => !string.IsNullOrWhiteSpace(provider))
            .Select(static provider => provider!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private sealed record InferenceTimings(
        double FirstInferenceMilliseconds,
        double WarmMeanMilliseconds,
        double WarmP95Milliseconds);
}

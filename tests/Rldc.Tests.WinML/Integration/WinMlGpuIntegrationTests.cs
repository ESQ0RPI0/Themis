using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.Windows.AI.MachineLearning;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Extensions;
using Rldc.Inference.Providers;
using Rldc.TestSupport;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace Rldc.Tests.WinML.Integration;

[TestClass]
[DoNotParallelize]
public sealed class WinMlGpuIntegrationTests
{
    private const int WarmInferenceCount = 20;
    private const double P95Percentile = 0.95;
    private const string DirectMlExecutionProviderName = "DmlExecutionProvider";

    [TestMethod]
    [TestCategory("WinMLIntegration")]
    [TestCategory("GpuPerformance")]
    public async Task InferAsync_WhenGpuIsRequired_ExecutesModelNodesOnGpuAndReportsTimings()
    {
        await RunGpuIntegrationAsync(requiredProviderName: null);
    }

    [TestMethod]
    [TestCategory("DirectMLIntegration")]
    [TestCategory("GpuPerformance")]
    public async Task InferAsync_WhenDirectMlIsAvailable_ExecutesModelNodesOnDirectMlAndReportsTimings()
    {
        await RunGpuIntegrationAsync(DirectMlExecutionProviderName);
    }

    [TestMethod]
    [TestCategory("WinMLIntegration")]
    [TestCategory("GpuLifecycle")]
    public async Task InferAsync_WhenGpuIsRequired_ReturnsTypedAnswersAndWaitsForInferenceBeforeDisposal()
    {
        string[] gpuProviderNames;
        try
        {
            await ExecutionProviderCatalog.GetDefault().EnsureAndRegisterCertifiedAsync();
            gpuProviderNames = OrtEnv.Instance().GetEpDevices()
                .Where(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
                .Select(static device => device.EpName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"GPU execution-provider setup failed: {exception.Message}");
            throw;
        }

        if (gpuProviderNames.Length == 0)
        {
            Assert.Inconclusive("Windows ML did not register a GPU execution provider on this machine.");
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"rldc-winml-lifecycle-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDirectory);
        var profilePrefix = Path.Combine(profileDirectory, "laya-gpu-lifecycle");

        try
        {
            var bundlePath = await LayaIntegrationModelBundles.EnsureBundleAsync(
                LayaIntegrationModelVariant.Default);
            var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var modelId = bundle.Manifest.ModelId;
            var services = new ServiceCollection();
            services.AddRldcWinML(new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                ProfileFilePrefix = profilePrefix
            });
            using var serviceProvider = services.BuildServiceProvider();
            var runtimeInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            using var inferenceProvider = new OnnxDecisionInferenceProvider(
                bundle,
                new RunOptions(),
                runtimeInitializer);
            var events = new ConcurrentQueue<string>();
            var disposeTaskSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
            var disposalRequested = 0;
            using var activityListener = new ActivityListener
            {
                ShouldListenTo = static source => source.Name == "Rldc.Inference.Onnx",
                Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                    ActivitySamplingResult.AllDataAndRecorded,
                ActivityStarted = activity =>
                {
                    events.Enqueue($"started:{activity.OperationName}");
                    if (activity.OperationName == "InferenceSession.Run" &&
                        Interlocked.Exchange(ref disposalRequested, 1) == 0)
                    {
                        disposeTaskSource.TrySetResult(Task.Run(inferenceProvider.Dispose));
                    }
                },
                ActivityStopped = activity => events.Enqueue($"stopped:{activity.OperationName}")
            };
            ActivitySource.AddActivityListener(activityListener);

            var inferenceTask = inferenceProvider.InferAsync(
                LayaIntegrationRequests.CreateTypedDecisionRequest(),
                modelId);
            var disposeTask = await disposeTaskSource.Task.WaitAsync(TimeSpan.FromSeconds(120));
            var response = await inferenceTask.WaitAsync(TimeSpan.FromSeconds(120));
            await disposeTask.WaitAsync(TimeSpan.FromSeconds(120));

            var eventSequence = events.ToArray();
            TestContext.WriteLine($"onnx_activity_trace={string.Join(";", eventSequence)}");
            AssertTypedAnswers(response);

            var runCompletedIndex = Array.IndexOf(eventSequence, "stopped:InferenceSession.Run");
            var disposeStartedIndex = Array.IndexOf(eventSequence, "started:InferenceSession.Dispose");
            Assert.IsGreaterThanOrEqualTo(0, runCompletedIndex);
            Assert.IsGreaterThanOrEqualTo(0, disposeStartedIndex);
            Assert.IsGreaterThan(runCompletedIndex, disposeStartedIndex);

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
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"ONNX Runtime failed during GPU lifecycle inference: {exception.Message}");
            throw;
        }
        finally
        {
            Directory.Delete(profileDirectory, recursive: true);
        }
    }

    public TestContext TestContext { get; set; } = null!;

    private async Task RunGpuIntegrationAsync(string? requiredProviderName)
    {
        var providerSetupStopwatch = Stopwatch.StartNew();
        string[] gpuProviderNames;
        try
        {
            await ExecutionProviderCatalog.GetDefault().EnsureAndRegisterCertifiedAsync();
            providerSetupStopwatch.Stop();
            gpuProviderNames = OrtEnv.Instance().GetEpDevices()
                .Where(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
                .Select(static device => device.EpName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(providerName => requiredProviderName is null ||
                    providerName.Equals(requiredProviderName, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"GPU execution-provider setup failed: {exception.Message}");
            throw;
        }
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
            var layerNormalizationProviders = ReadProfileNodeProviders(profilePath)
                .Where(static node => node.OperationName.Equals(
                    "LayerNormalization",
                    StringComparison.OrdinalIgnoreCase))
                .Select(static node => node.ProviderName)
                .ToArray();
            Assert.IsGreaterThan(
                0,
                layerNormalizationProviders.Length,
                "The ONNX Runtime profile did not include LayerNormalization nodes.");
            Assert.IsTrue(
                layerNormalizationProviders.All(provider =>
                    usedGpuProviders.Contains(provider, StringComparer.OrdinalIgnoreCase)),
                $"LayerNormalization must execute on a GPU provider; observed providers: " +
                $"{string.Join(", ", layerNormalizationProviders)}.");

            TestContext.WriteLine(
                $"model={LayaIntegrationModelVariant.Default},gpu_providers={string.Join(",", usedGpuProviders)},"
                + $"winml_provider_setup_ms={providerSetupStopwatch.Elapsed.TotalMilliseconds:F3},"
                + $"required_provider={requiredProviderName ?? "any-gpu"},"
                + $"model_bundle_prepare_ms={modelPreparationStopwatch.Elapsed.TotalMilliseconds:F3},"
                + $"gpu_first_wall_ms={gpuTimings.FirstInferenceMilliseconds:F3},"
                + $"gpu_warm_sample_count={WarmInferenceCount},"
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
        var p95Index = (int)Math.Ceiling(warmLatencies.Length * P95Percentile) - 1;
        return new(
            firstInferenceStopwatch.Elapsed.TotalMilliseconds,
            warmLatencies.Average(),
            warmLatencies[p95Index]);
    }

    private static void AssertTypedAnswers(DecisionResponse response)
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

    private static IReadOnlyCollection<(string OperationName, string ProviderName)> ReadProfileNodeProviders(
        string profilePath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(profilePath));
        return document.RootElement.EnumerateArray()
            .Where(static item => item.TryGetProperty("args", out var arguments) &&
                                  arguments.TryGetProperty("op_name", out _) &&
                                  arguments.TryGetProperty("provider", out _))
            .Select(static item =>
            {
                var arguments = item.GetProperty("args");
                return (
                    arguments.GetProperty("op_name").GetString() ?? string.Empty,
                    arguments.GetProperty("provider").GetString() ?? string.Empty);
            })
            .ToArray();
    }

    private sealed record InferenceTimings(
        double FirstInferenceMilliseconds,
        double WarmMeanMilliseconds,
        double WarmP95Milliseconds);
}

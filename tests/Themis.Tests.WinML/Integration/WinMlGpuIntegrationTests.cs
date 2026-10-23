using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.Windows.AI.MachineLearning;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.TestSupport;
using System.Diagnostics;
using System.Text.Json;

namespace Themis.Tests.WinML.Integration;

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
    public async Task InferAsync_WhenRequiredProviderIsUnavailable_ThrowsThemisException()
    {
        const string unavailableProviderName = "Themis.Tests.UnavailableExecutionProvider";

        // Arrange
        var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
            RlcdIntegrationModelVariant.Default,
            CancellationToken.None);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var services = new ServiceCollection();
        services.AddThemisWinML(new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            RequiredExecutionProviderName = unavailableProviderName
        });
        using var serviceProvider = services.BuildServiceProvider();
        var runtimeInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        using var inferenceProvider = new OnnxDecisionInferenceProvider(
            bundle,
            new RunOptions(),
            runtimeInitializer);

        // Act
        var exception = await Assert.ThrowsExactlyAsync<ThemisException>(
            async () => await inferenceProvider.InferAsync(
                RlcdIntegrationRequests.CreateTypedDecisionRequest(),
                bundle.Manifest.ModelId,
                CancellationToken.None).ConfigureAwait(false));

        // Assert
        StringAssert.Contains(exception.Message, unavailableProviderName);
    }

    [TestMethod]
    [TestCategory("WinMLIntegration")]
    [TestCategory("GpuLifecycle")]
    public async Task InferAsync_WhenGpuIsRequired_ReturnsTypedAnswersAndWaitsForInferenceBeforeDisposal()
    {
        // Arrange
        (string[] GpuProviderNames, string[] CatalogProviderStates, string[] RegisteredDeviceNames) gpuDiscovery;
        try
        {
            gpuDiscovery = await GpuExecutionProviderTestSupport.EnsureRegisteredAsync();
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"GPU execution-provider setup failed: {exception.Message}");
            throw;
        }

        if (gpuDiscovery.GpuProviderNames.Length == 0)
        {
            Assert.Inconclusive(GpuExecutionProviderTestSupport.DescribeUnavailable(
                null,
                gpuDiscovery));
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-winml-lifecycle-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDirectory);
        var profilePrefix = Path.Combine(profileDirectory, "laya-gpu-lifecycle");

        try
        {
            var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
                RlcdIntegrationModelVariant.Default);
            var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var modelId = bundle.Manifest.ModelId;
            var services = new ServiceCollection();
            services.AddThemisWinML(new InferenceRuntimeConfiguration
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
            var disposeTaskSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
            var disposalRequested = 0;
            using var activityTrace = ActivityTrace.Listen("Themis.Inference.Onnx", operationName =>
            {
                if (operationName == "InferenceSession.Run" &&
                    Interlocked.Exchange(ref disposalRequested, 1) == 0)
                {
                    disposeTaskSource.TrySetResult(Task.Run(inferenceProvider.Dispose));
                }
            });

            // Act
            var inferenceTask = inferenceProvider.InferAsync(
                RlcdIntegrationRequests.CreateTypedDecisionRequest(),
                modelId);
            var disposeTask = await disposeTaskSource.Task.WaitAsync(TimeSpan.FromSeconds(120));
            var response = await inferenceTask.WaitAsync(TimeSpan.FromSeconds(120));
            await disposeTask.WaitAsync(TimeSpan.FromSeconds(120));

            // Assert
            var eventSequence = activityTrace.Events.ToArray();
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
                .Intersect(gpuDiscovery.GpuProviderNames, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Assert.IsGreaterThan(
                0,
                usedGpuProviders.Length,
                $"No GPU provider executed model nodes. Available GPU providers: " +
                $"{string.Join(", ", gpuDiscovery.GpuProviderNames)}; " +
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

    [TestMethod]
    [TestCategory("WinMLIntegration")]
    [TestCategory("GpuBatch")]
    public async Task PredictBatchAsync_WhenGpuIsRequired_InfersIndependentRequestsOnTheSharedProvider()
    {
        // Arrange
        (string[] GpuProviderNames, string[] CatalogProviderStates, string[] RegisteredDeviceNames) gpuDiscovery;
        try
        {
            gpuDiscovery = await GpuExecutionProviderTestSupport.EnsureRegisteredAsync();
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"GPU execution-provider setup failed: {exception.Message}");
            throw;
        }

        if (gpuDiscovery.GpuProviderNames.Length == 0)
        {
            Assert.Inconclusive(GpuExecutionProviderTestSupport.DescribeUnavailable(
                null,
                gpuDiscovery));
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-winml-batch-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDirectory);
        var profilePrefix = Path.Combine(profileDirectory, "laya-gpu-batch");

        try
        {
            var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
                RlcdIntegrationModelVariant.Default);
            var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var modelId = bundle.Manifest.ModelId;
            var services = new ServiceCollection();
            services.AddThemisWinML(new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                ProfileFilePrefix = profilePrefix
            });
            using var serviceProvider = services.BuildServiceProvider();
            var runtimeInitializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
            var requests = Enumerable.Range(0, 20)
                .Select(index => RlcdIntegrationRequests.CreateTypedDecisionRequest() with
                {
                    State = JsonSerializer.SerializeToElement(new
                    {
                        customer = $"Mina-{index}",
                        issue = $"billing question {index}"
                    })
                })
                .ToArray();

            // Act
            IReadOnlyList<DecisionInferenceBatchItemResult> results;
            using (var inferenceProvider = new OnnxDecisionInferenceProvider(
                bundle,
                new RunOptions(),
                runtimeInitializer))
            {
                var router = new ThemisDecisionRouter(
                    inferenceProvider,
                    new DecisionRouterOptions(modelId)
                    {
                        RouteUnspecifiedRequestsToDefaultModel = true
                    });
                results = await router.PredictBatchAsync(
                    requests,
                    maxConcurrency: 20,
                    cancellationToken: CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(120));
            }

            // Assert
            Assert.HasCount(20, results);
            foreach (var result in results)
            {
                Assert.IsTrue(result.IsSuccess);
                var response = result.Response
                    ?? throw new InvalidOperationException("A successful GPU batch item has no response.");
                Assert.AreEqual(modelId, response.Model);
                AssertTypedAnswers(response);
            }

            var profilePath = Directory.EnumerateFiles(
                    profileDirectory,
                    $"{Path.GetFileName(profilePrefix)}*.json")
                .SingleOrDefault();
            Assert.IsNotNull(profilePath, "ONNX Runtime did not produce a GPU batch profiling trace.");
            var executedProviders = ReadProfileProviders(profilePath);
            var usedGpuProviders = executedProviders
                .Intersect(gpuDiscovery.GpuProviderNames, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Assert.IsGreaterThan(
                0,
                usedGpuProviders.Length,
                $"No GPU provider executed model nodes. Available GPU providers: " +
                $"{string.Join(", ", gpuDiscovery.GpuProviderNames)}; " +
                $"profile providers: {string.Join(", ", executedProviders)}.");
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"ONNX Runtime failed during GPU batch inference: {exception.Message}");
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
        (string[] GpuProviderNames, string[] CatalogProviderStates, string[] RegisteredDeviceNames) gpuDiscovery;
        string[] gpuProviderNames;
        try
        {
            gpuDiscovery = await GpuExecutionProviderTestSupport.EnsureRegisteredAsync();
            providerSetupStopwatch.Stop();
            gpuProviderNames = gpuDiscovery.GpuProviderNames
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
            Assert.Inconclusive(GpuExecutionProviderTestSupport.DescribeUnavailable(
                requiredProviderName,
                gpuDiscovery));
            return;
        }

        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-winml-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDirectory);
        var profilePrefix = Path.Combine(profileDirectory, "laya-gpu");

        try
        {
            var modelPreparationStopwatch = Stopwatch.StartNew();
            var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
                RlcdIntegrationModelVariant.Default);
            modelPreparationStopwatch.Stop();
            var request = RlcdIntegrationRequests.CreateTypedDecisionRequest();

            var services = new ServiceCollection();
            services.AddThemisWinML(new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                RequiredExecutionProviderName = requiredProviderName,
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
                .Intersect(gpuDiscovery.GpuProviderNames, StringComparer.OrdinalIgnoreCase)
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
                $"model={RlcdIntegrationModelVariant.Default},gpu_providers={string.Join(",", usedGpuProviders)},"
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

        var router = new ThemisDecisionRouter(
            inferenceProvider,
            new DecisionRouterOptions(bundle.Manifest.ModelId)
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });
        var batchResults = await router.PredictBatchAsync(
            [request, request],
            maxConcurrency: 2,
            cancellationToken: CancellationToken.None);
        Assert.HasCount(2, batchResults);
        foreach (var batchResult in batchResults)
        {
            var batchResponse = batchResult.Response
                ?? throw new InvalidOperationException("A successful GPU batch item has no response.");
            AssertTypedAnswers(batchResponse);
        }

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

using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Responses;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Providers;
using Rldc.Tests.Fixtures;
using System.Collections.Concurrent;
using System.Diagnostics;
using Rldc.TestSupport;

namespace Rldc.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class LayaOnnxIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InferAsync_WhenPublicMattepiuBundleIsDownloaded_ReturnsAllTypedAnswers()
    {
        var activityEvents = new ConcurrentQueue<string>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == "Rldc.Inference.Onnx",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity => activityEvents.Enqueue($"started:{activity.OperationName}"),
            ActivityStopped = activity => activityEvents.Enqueue(
                $"stopped:{activity.OperationName}:{activity.Duration.TotalMilliseconds:F3}ms")
        };
        ActivitySource.AddActivityListener(activityListener);

        try
        {
            var preparationStopwatch = Stopwatch.StartNew();
            await LayaIntegrationModelBundles.EnsureBundleAsync(LayaIntegrationModelVariant.Default);
            preparationStopwatch.Stop();

            var fixtureStopwatch = Stopwatch.StartNew();
            using var fixture = await OnnxIntegrationTestFixture.SetUpAsync();
            fixtureStopwatch.Stop();

            var request = LayaIntegrationRequests.CreateTypedDecisionRequest();
            var inferenceStopwatch = Stopwatch.StartNew();
            var response = await fixture.InferAsync(request);
            inferenceStopwatch.Stop();

            Assert.HasCount(3, response.Answers);
            Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
            Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
            Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);

            fixture.Dispose();
            TestContext.WriteLine($"onnx_activity_trace={string.Join(";", activityEvents)}");
            TestContext.WriteLine(
                FormattableString.Invariant(
                    $"model={fixture.ModelId},variant={fixture.ModelVariant},model_bundle_prepare_ms={preparationStopwatch.Elapsed.TotalMilliseconds:F3},fixture_setup_ms={fixtureStopwatch.Elapsed.TotalMilliseconds:F3},inference_wall_ms={inferenceStopwatch.Elapsed.TotalMilliseconds:F3},inference_runtime_ms={response.Usage.LatencyMilliseconds:F3}"));
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"CPU ONNX integration failed: {exception.Message}");
            throw;
        }
    }

    [TestMethod]
    public async Task Dispose_WhenInferenceIsRunning_WaitsForRunCompletion()
    {
        var bundlePath = await LayaIntegrationModelBundles.EnsureBundleAsync(LayaIntegrationModelVariant.Default);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var modelId = bundle.Manifest.ModelId;
        var provider = new OnnxDecisionInferenceProvider(bundle, new Microsoft.ML.OnnxRuntime.RunOptions());
        var events = new ConcurrentQueue<string>();
        var disposeTaskSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == "Rldc.Inference.Onnx",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity =>
            {
                events.Enqueue($"started:{activity.OperationName}");
                if (activity.OperationName == "InferenceSession.Run")
                    disposeTaskSource.TrySetResult(Task.Run(provider.Dispose));
            },
            ActivityStopped = activity => events.Enqueue($"stopped:{activity.OperationName}")
        };
        ActivitySource.AddActivityListener(activityListener);

        Task<DecisionResponse>? inferenceTask = null;
        DecisionResponse? response = null;
        Exception? inferenceException = null;
        try
        {
            inferenceTask = provider.InferAsync(
                LayaIntegrationRequests.CreateTypedDecisionRequest(),
                modelId);
            var disposeTask = await disposeTaskSource.Task.WaitAsync(TimeSpan.FromSeconds(10));
            try
            {
                response = await inferenceTask.WaitAsync(TimeSpan.FromSeconds(20));
            }
            catch (Exception exception)
            {
                inferenceException = exception;
            }

            await disposeTask.WaitAsync(TimeSpan.FromSeconds(20));
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"Concurrent ONNX disposal reproduction failed: {exception.Message}");
            throw;
        }

        var eventSequence = events.ToArray();
        TestContext.WriteLine($"onnx_activity_trace={string.Join(";", eventSequence)}");
        Assert.IsNull(inferenceException, inferenceException?.ToString());
        Assert.IsNotNull(response);
        Assert.HasCount(3, response.Answers);

        var runCompletedIndex = Array.IndexOf(eventSequence, "stopped:InferenceSession.Run");
        var disposeStartedIndex = Array.IndexOf(eventSequence, "started:InferenceSession.Dispose");
        Assert.IsGreaterThan(runCompletedIndex, disposeStartedIndex);
    }
}

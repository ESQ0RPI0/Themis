using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Providers;
using Rldc.TestSupport;

namespace Rldc.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class LayaOnnxIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InferAsync_WhenCpuRuntimeIsUsed_ReturnsTypedAnswersAndWaitsForInferenceBeforeDisposal()
    {
        var bundlePath = await LayaIntegrationModelBundles.EnsureBundleAsync(LayaIntegrationModelVariant.Default);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var modelId = bundle.Manifest.ModelId;
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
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
                    disposeTaskSource.TrySetResult(Task.Run(provider.Dispose));
                }
            },
            ActivityStopped = activity => events.Enqueue($"stopped:{activity.OperationName}")
        };
        ActivitySource.AddActivityListener(activityListener);

        var inferenceTask = provider.InferAsync(
            LayaIntegrationRequests.CreateTypedDecisionRequest(),
            modelId);
        var disposeTask = await disposeTaskSource.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var response = await inferenceTask.WaitAsync(TimeSpan.FromSeconds(20));
        await disposeTask.WaitAsync(TimeSpan.FromSeconds(20));

        var eventSequence = events.ToArray();
        TestContext.WriteLine($"onnx_activity_trace={string.Join(";", eventSequence)}");
        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);

        var runCompletedIndex = Array.IndexOf(eventSequence, "stopped:InferenceSession.Run");
        var disposeStartedIndex = Array.IndexOf(eventSequence, "started:InferenceSession.Dispose");
        Assert.IsGreaterThanOrEqualTo(0, runCompletedIndex);
        Assert.IsGreaterThanOrEqualTo(0, disposeStartedIndex);
        Assert.IsGreaterThan(runCompletedIndex, disposeStartedIndex);
    }
}

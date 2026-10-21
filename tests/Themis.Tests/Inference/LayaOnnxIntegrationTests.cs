using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Core;
using Themis.Inference.Artifacts;
using Themis.Inference.Providers;
using Themis.TestSupport;

namespace Themis.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class RlcdOnnxIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InferAsync_WhenCpuRuntimeIsUsed_ReturnsTypedAnswersAndWaitsForInferenceBeforeDisposal()
    {
        // Arrange
        var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(RlcdIntegrationModelVariant.Default);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var modelId = bundle.Manifest.ModelId;
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var disposeTaskSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposalRequested = 0;
        using var activityTrace = ActivityTrace.Listen("Themis.Inference.Onnx", operationName =>
        {
            if (operationName == "InferenceSession.Run" &&
                Interlocked.Exchange(ref disposalRequested, 1) == 0)
            {
                disposeTaskSource.TrySetResult(Task.Run(provider.Dispose));
            }
        });

        // Act
        var inferenceTask = provider.InferAsync(
            RlcdIntegrationRequests.CreateTypedDecisionRequest(),
            modelId);
        var firstCompletion = await Task.WhenAny(disposeTaskSource.Task, inferenceTask)
            .WaitAsync(TimeSpan.FromSeconds(30));
        if (firstCompletion == inferenceTask)
        {
            await inferenceTask;
            Assert.Fail("ONNX inference completed without starting the expected Run activity.");
        }

        var disposeTask = await disposeTaskSource.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var response = await inferenceTask.WaitAsync(TimeSpan.FromSeconds(20));
        await disposeTask.WaitAsync(TimeSpan.FromSeconds(20));

        // Assert
        var eventSequence = activityTrace.Events.ToArray();
        TestContext.WriteLine($"onnx_activity_trace={string.Join(";", eventSequence)}");
        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
        Assert.IsNotNull(response.Answers["choice"].Extras);
        Assert.IsNotNull(response.Answers["score"].Extras);
        Assert.IsNotNull(response.Answers["noul"].Extras);

        var runCompletedIndex = Array.IndexOf(eventSequence, "stopped:InferenceSession.Run");
        var disposeStartedIndex = Array.IndexOf(eventSequence, "started:InferenceSession.Dispose");
        Assert.AreEqual(3, eventSequence.Count(entry => entry == "started:InferenceSession.Run"));
        Assert.IsGreaterThanOrEqualTo(0, runCompletedIndex);
        Assert.IsGreaterThanOrEqualTo(0, disposeStartedIndex);
        Assert.IsGreaterThan(runCompletedIndex, disposeStartedIndex);
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenCpuRuntimeIsUsed_InfersIndependentRequestsOnTheSharedProvider()
    {
        // Arrange
        var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(RlcdIntegrationModelVariant.Default);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var modelId = bundle.Manifest.ModelId;
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var router = new ThemisDecisionRouter(
            provider,
            new DecisionRouterOptions(modelId)
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });
        var requests = Enumerable.Range(0, 2)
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
        var results = await router.PredictBatchAsync(
            requests,
            maxConcurrency: 2,
            cancellationToken: CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(60));

        // Assert
        Assert.HasCount(2, results);
        Assert.IsTrue(results.All(static result => result.IsSuccess));
        foreach (var result in results)
        {
            var response = result.Response
                ?? throw new InvalidOperationException("A successful batch item has no response.");
            Assert.AreEqual(modelId, response.Model);
            Assert.HasCount(3, response.Answers);
        }
    }
}

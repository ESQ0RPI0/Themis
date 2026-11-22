using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.Tests.Inference.Providers.Examples;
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
    public async Task InferAsync_WhenCustomContractFactoryIsRegistered_UsesCustomContract()
    {
        var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(RlcdIntegrationModelVariant.Default);
        using var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var modelId = bundle.Manifest.ModelId;
        using var services = new ServiceCollection()
            .AddThemis(options => options.ModelBundleDirectory = bundlePath)
            .AddThemisOnnxDecisionContractFactory<TestOnnxDecisionContractFactory>()
            .BuildServiceProvider();
        var provider = services.GetRequiredService<IDecisionInferenceProvider>();
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("test state"),
            "Choose a result",
            new Dictionary<string, QuestionDefinition>
            {
                ["result"] = new(
                    QuestionType.Choice,
                    "Which result?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["custom"] = "Custom implementation"
                    }))
            });

        var response = await provider.InferAsync(request, modelId, CancellationToken.None);

        Assert.AreEqual("custom", ((ChoiceAnswer)response.Answers["result"]).Choice);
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

    [TestMethod]
    public async Task InferAsync_WhenHuggingFaceModelUsesManifestTemplate_ComparesTypedOutputsWithBaseline()
    {
        var request = RlcdIntegrationRequests.CreateTypedDecisionRequest();
        var baselineBundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
            RlcdIntegrationModelVariant.Default);
        var templateBundlePath = await RlcdIntegrationModelBundles.EnsureTemplateCompatibleBundleAsync();

        var baselineResponse = await InferWithCpuAsync(baselineBundlePath, request);
        var templateResponse = await InferWithCpuAsync(templateBundlePath, request);

        Assert.AreEqual(3, baselineResponse.Answers.Count);
        Assert.AreEqual(baselineResponse.Answers.Count, templateResponse.Answers.Count);
        foreach (var questionId in request.Questions.Keys)
        {
            Assert.AreEqual(
                baselineResponse.Answers[questionId].GetType(),
                templateResponse.Answers[questionId].GetType(),
                $"The answer kind for '{questionId}' differs between the baseline and template-configured models.");
        }

        Assert.IsNotNull(baselineResponse.Answers["choice"].Extras);
        Assert.IsNull(templateResponse.Answers["choice"].Extras);
        var baselineChoice = (ChoiceAnswer)baselineResponse.Answers["choice"];
        var templateChoice = (ChoiceAnswer)templateResponse.Answers["choice"];
        var baselineScore = (ScoreAnswer)baselineResponse.Answers["score"];
        var templateScore = (ScoreAnswer)templateResponse.Answers["score"];
        var baselineNoul = (NoulAnswer)baselineResponse.Answers["noul"];
        var templateNoul = (NoulAnswer)templateResponse.Answers["noul"];
        TestContext.WriteLine($"baseline_model={baselineResponse.Model}");
        TestContext.WriteLine($"baseline_answers={JsonSerializer.Serialize(baselineResponse.Answers)}");
        TestContext.WriteLine($"template_model={templateResponse.Model}");
        TestContext.WriteLine($"template_answers={JsonSerializer.Serialize(templateResponse.Answers)}");
        TestContext.WriteLine($"choice_same={baselineChoice.Choice.Equals(templateChoice.Choice, StringComparison.Ordinal)}");
        TestContext.WriteLine($"choice_confidence_delta={templateChoice.Confidence - baselineChoice.Confidence:F6}");
        TestContext.WriteLine($"score_same={baselineScore.Score.Equals(templateScore.Score)}");
        TestContext.WriteLine($"score_expected_delta={templateScore.ExpectedScore - baselineScore.ExpectedScore:F6}");
        TestContext.WriteLine($"noul_probability_delta={templateNoul.Probability - baselineNoul.Probability:F6}");
    }

    [TestMethod]
    public async Task InferAsync_WhenTwoHuggingFaceLayaExportsUseTypedContractDefaults_ReturnsTypedAnswers()
    {
        var baselineBundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(
            RlcdIntegrationModelVariant.Default);
        var communityBundlePath = await RlcdIntegrationModelBundles.EnsureOnnxCommunityLayaBundleAsync();
        using var baselineBundle = new InferenceArtifactBundleLoader().Load(baselineBundlePath);
        using var communityBundle = new InferenceArtifactBundleLoader().Load(communityBundlePath);
        var baselineContract = baselineBundle.Manifest.RlcdModelContract
            ?? throw new InvalidDataException("The baseline Mattepiu bundle has no RLCD contract.");
        var communityContract = communityBundle.Manifest.RlcdModelContract
            ?? throw new InvalidDataException("The configured onnx-community bundle has no RLCD contract.");

        Assert.AreEqual("logits", baselineContract.DecisionLogitsOutput);
        Assert.AreEqual("linear_123", baselineContract.ActionLogitsOutput);
        Assert.AreEqual("logits", communityContract.DecisionLogitsOutput);
        Assert.AreEqual("act_logits", communityContract.ActionLogitsOutput);
        Assert.AreEqual("input_ids", communityContract.TokenIdsInput);
        Assert.AreEqual("attention_mask", communityContract.AttentionMaskInput);
        Assert.AreEqual("marker_pos", communityContract.MarkerPositionsInput);
        Assert.AreEqual("marker_mask", communityContract.MarkerMaskInput);
        Assert.AreEqual("qtype", communityContract.QuestionTypeInput);
        Assert.AreEqual("Mattepiu/laya-onnx", baselineBundle.Manifest.Source?.RepositoryId);
        Assert.AreEqual("onnx-community/laya-ONNX", communityBundle.Manifest.Source?.RepositoryId);
        Assert.AreEqual("onnx/model_fp16.onnx", communityBundle.Manifest.Source?.ModelFile);
        Assert.HasCount(3, communityContract.Temperature
            ?? throw new InvalidDataException("The onnx-community bundle has no calibration temperatures."));
        Assert.IsNotNull(communityContract.TemperatureByOptions);

        var request = RlcdIntegrationRequests.CreateTypedDecisionRequest();
        var baselineResponse = await InferWithCpuAsync(baselineBundlePath, request);
        var communityResponse = await InferWithCpuAsync(communityBundlePath, request);

        Assert.AreNotEqual(baselineResponse.Model, communityResponse.Model);
        Assert.HasCount(3, baselineResponse.Answers);
        Assert.HasCount(3, communityResponse.Answers);
        foreach (var questionId in request.Questions.Keys)
        {
            Assert.AreEqual(
                baselineResponse.Answers[questionId].GetType(),
                communityResponse.Answers[questionId].GetType(),
                $"The answer kind for '{questionId}' differs between the two ONNX Laya exports.");
        }
        Assert.IsInstanceOfType<ChoiceAnswer>(baselineResponse.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(baselineResponse.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(baselineResponse.Answers["noul"]);
        Assert.IsInstanceOfType<ChoiceAnswer>(communityResponse.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(communityResponse.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(communityResponse.Answers["noul"]);

        TestContext.WriteLine($"baseline_model={baselineResponse.Model}");
        TestContext.WriteLine($"baseline_action_output={baselineContract.ActionLogitsOutput}");
        TestContext.WriteLine($"community_model={communityResponse.Model}");
        TestContext.WriteLine($"community_action_output={communityContract.ActionLogitsOutput}");
    }

    private static async Task<DecisionResponse> InferWithCpuAsync(
        string bundlePath,
        DecisionRequest request)
    {
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        return await DecisionProviderConformance.InferAndValidateAsync(
            provider,
            request,
            bundle.Manifest.ModelId);
    }

}

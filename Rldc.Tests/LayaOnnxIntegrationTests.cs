using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Rldc.Common;
using Rldc.TorchSharp;

namespace Rldc.Tests;

[TestClass]
public sealed class LayaOnnxIntegrationTests
{
    [TestMethod]
    public async Task GeneratedBundleAnswersChoiceScoreAndNoulQuestions()
    {
        var bundlePath = Environment.GetEnvironmentVariable("RLDC_LAYA_ONNX_BUNDLE");
        if (string.IsNullOrWhiteSpace(bundlePath))
            Assert.Inconclusive("Set RLDC_LAYA_ONNX_BUNDLE to run the opt-in real-model integration test.");

        using var bundle = new TorchSharpArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle);
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { text = "integration fixture" }),
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonSerializer.SerializeToElement(new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonSerializer.SerializeToElement(new[] { "weak", "moderate", "strong" })),
                ["noul"] = new(
                    QuestionType.Noul,
                    "Does the statement hold?",
                    default)
            });

        var response = await provider.InferAsync(request, bundle.Manifest.ModelId);

        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
    }
}

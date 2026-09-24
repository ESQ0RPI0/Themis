using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Inference;

namespace Rldc.Tests;

[TestClass]
public sealed class LayaOnnxIntegrationTests
{
    private const string ModelSourceEnvironmentVariable = "RLDC_LAYA_ONNX_SOURCE";
    private const string ModelRootEnvironmentVariable = "RLDC_MODEL_PATH";
    private const string BundleEnvironmentVariable = "RLDC_LAYA_ONNX_BUNDLE";
    private const string DefaultModelSource = "https://huggingface.co/sevenreasons/laya-onnx-fp16";
    private const string DefaultModelRoot = @"E:\HuggingFaceModels";
    private const string DefaultBundleDirectoryName = "sevenreasons-laya-onnx-fp16";

    [TestMethod]
    public async Task InferAsync_WhenPreparedSevenReasonsBundleIsAvailable_ReturnsAllTypedAnswers()
    {
        var modelSource = GetEnvironmentValueOrDefault(ModelSourceEnvironmentVariable, DefaultModelSource);
        var modelRoot = GetEnvironmentValueOrDefault(ModelRootEnvironmentVariable, DefaultModelRoot);
        var bundlePath = GetEnvironmentValueOrDefault(
            BundleEnvironmentVariable,
            Path.Combine(modelRoot, DefaultBundleDirectoryName));
        if (!Directory.Exists(bundlePath))
        {
            Assert.Inconclusive(
                $"Prepared bundle '{bundlePath}' was not found. " +
                $"Prepare {modelSource} with Rldc.ModelTools and set {BundleEnvironmentVariable} " +
                "to override the bundle path.");
        }

        using var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle);
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { text = "integration fixture" }),
            "What typed decisions should be made about this integration state?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonSerializer.SerializeToElement(new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonSerializer.SerializeToElement(new[] { "weak", "strong" })),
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

    private static string GetEnvironmentValueOrDefault(string name, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}

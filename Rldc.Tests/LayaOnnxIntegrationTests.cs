using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Inference;
using System.Text.Json;

namespace Rldc.Tests;

[TestClass]
public sealed class LayaOnnxIntegrationTests
{
    private const string ModelSourceEnvironmentVariable = "RLDC_LAYA_ONNX_SOURCE";
    private const string ModelRootEnvironmentVariable = "RLDC_MODEL_PATH";
    private const string DefaultModelSource = "https://huggingface.co/sevenreasons/laya-onnx-fp16";
    private const string BundleDirectoryName = "sevenreasons-laya-onnx-fp16";

    [TestMethod]
    public async Task InferAsync_WhenPreparedSevenReasonsBundleIsAvailable_ReturnsAllTypedAnswers()
    {
        var modelSource = GetEnvironmentValueOrDefault(ModelSourceEnvironmentVariable, DefaultModelSource);
        var modelRoot = Environment.GetEnvironmentVariable(ModelRootEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(modelRoot))
        {
            Assert.Inconclusive(
                $"Set {ModelRootEnvironmentVariable} to the absolute directory containing prepared model bundles.");
        }

        if (!Path.IsPathRooted(modelRoot))
        {
            Assert.Fail($"{ModelRootEnvironmentVariable} must contain an absolute directory path.");
        }

        var bundlePath = Path.Combine(modelRoot, BundleDirectoryName);
        if (!Directory.Exists(bundlePath))
        {
            Assert.Inconclusive(
                $"Prepared bundle '{bundlePath}' was not found. " +
                $"Prepare {modelSource} with Rldc.ModelTools. Change BundleDirectoryName in this test " +
                "to select another bundle directory.");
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

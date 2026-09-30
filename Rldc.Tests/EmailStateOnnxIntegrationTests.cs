using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Inference;
using Rldc.Inference.Onnx;
using System.Text.Json;
using Rldc.Tests.Fixtures;

namespace Rldc.Tests;

[TestClass]
public sealed class EmailStateOnnxIntegrationTests
{
    private const string ModelSourceEnvironmentVariable = "RLDC_LAYA_ONNX_SOURCE";
    private const string ModelRootEnvironmentVariable = "RLDC_MODEL_PATH";
    private const string DefaultModelSource = "https://huggingface.co/sevenreasons/laya-onnx-fp16";
    private const string BundleDirectoryName = "sevenreasons-laya-onnx-fp16";

    [TestMethod]
    public async Task InferAsync_WithEmailStateAndChoiceQuestion_ReturnsChoiceAnswerAndUsageMetrics()
    {
        var state = new EmailState(
            "Please confirm your account password using the link below.",
            "Account security review",
            "security@example.test",
            ["reader@example.test"],
            true);
        var request = CreateRequest(
            state,
            "Classify the email's request.",
            "risk",
            new(
                QuestionType.Choice,
                "Is this message phishing or legitimate?",
                JsonSerializer.SerializeToElement(new { phishing = "phishing", legitimate = "legitimate" })));

        using var bundle = LoadPreparedBundle();
        using var provider = new OnnxDecisionInferenceProvider(bundle);
        var response = await provider.InferAsync(request, bundle.Manifest.ModelId);

        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["risk"]);
        var answer = (ChoiceAnswer)response.Answers["risk"];
        Assert.IsTrue(answer.Choice is "phishing" or "legitimate");
        CollectionAssert.AreEquivalent(new[] { "phishing", "legitimate" }, answer.Probabilities.Keys.ToArray());
        Assert.IsTrue(answer.Probabilities.ContainsKey(answer.Choice));
        AssertProbabilities(answer.Probabilities.Values);
        Assert.IsLessThan(1e-6, Math.Abs(answer.Probabilities.Values.Sum() - 1d));
        AssertUsageMetrics(response);
    }

    [TestMethod]
    public async Task InferAsync_WithEmailStateAndScoreQuestion_ReturnsScoreAnswerAndUsageMetrics()
    {
        var state = new EmailState(
            "The invoice is due tomorrow. Please review the attached statement.",
            "Invoice reminder",
            "billing@example.test",
            ["reader@example.test"],
            false);
        var scoreOptions = new[] { "low", "medium", "high" };
        var legend = new[] { "level 0", "level 1", "level 2" };
        var request = CreateRequest(
            state,
            "Assess the urgency of the email.",
            "urgency",
            new(
                QuestionType.Score,
                "How urgent is the requested action?",
                JsonSerializer.SerializeToElement(scoreOptions)));

        using var bundle = LoadPreparedBundle();
        using var provider = new OnnxDecisionInferenceProvider(bundle);
        var response = await provider.InferAsync(request, bundle.Manifest.ModelId);

        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["urgency"]);
        var answer = (ScoreAnswer)response.Answers["urgency"];
        CollectionAssert.AreEqual(legend, answer.Legend.ToArray());
        CollectionAssert.AreEquivalent(legend, answer.Probabilities.Keys.ToArray());
        Assert.IsGreaterThanOrEqualTo(0d, answer.Score);
        Assert.IsLessThan((double)legend.Length, answer.Score);
        Assert.IsGreaterThanOrEqualTo(0d, answer.ExpectedScore);
        Assert.IsLessThan((double)legend.Length, answer.ExpectedScore);
        AssertProbabilities(answer.Probabilities.Values);
        Assert.IsLessThan(1e-6, Math.Abs(answer.Probabilities.Values.Sum() - 1d));
        AssertUsageMetrics(response);
    }

    [TestMethod]
    public async Task InferAsync_WithEmailStateAndNoulQuestion_ReturnsNoulAnswerAndUsageMetrics()
    {
        var state = new EmailState(
            "Your account will be closed unless you verify your identity.",
            "Action required",
            "support@example.test",
            ["reader@example.test"],
            true);
        var request = CreateRequest(
            state,
            "Determine whether the email requests sensitive information.",
            "credentials",
            new(QuestionType.Noul, "Does the message ask for credentials?"));

        using var bundle = LoadPreparedBundle();
        using var provider = new OnnxDecisionInferenceProvider(bundle);
        var response = await provider.InferAsync(request, bundle.Manifest.ModelId);

        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["credentials"]);
        var answer = (NoulAnswer)response.Answers["credentials"];
        AssertProbability(answer.Noul);
        AssertProbability(answer.Probability);
        Assert.IsGreaterThanOrEqualTo(0.5d, answer.Confidence);
        Assert.IsLessThanOrEqualTo(1d, answer.Confidence);
        AssertUsageMetrics(response);
    }

    private static DecisionRequest CreateRequest(
        EmailState state,
        string centralQuestion,
        string questionId,
        QuestionDefinition question) =>
        new(
            JsonSerializer.SerializeToElement(state),
            centralQuestion,
            new Dictionary<string, QuestionDefinition> { [questionId] = question });

    private static void AssertUsageMetrics(DecisionResponse response)
    {
        Assert.AreEqual(1, response.Usage.Questions);
        Assert.IsGreaterThan(
            0,
            response.Usage.InputTokens,
            $"Expected positive input token usage; received {response.Usage.InputTokens}.");
        Assert.IsFalse(double.IsNaN(response.Usage.LatencyMilliseconds));
        Assert.IsLessThan(double.PositiveInfinity, response.Usage.LatencyMilliseconds);
        Assert.IsGreaterThan(0d, response.Usage.LatencyMilliseconds);
    }

    private static void AssertProbabilities(IEnumerable<double> probabilities)
    {
        foreach (var probability in probabilities)
        {
            AssertProbability(probability);
        }
    }

    private static void AssertProbability(double probability)
    {
        Assert.IsGreaterThanOrEqualTo(0d, probability);
        Assert.IsLessThanOrEqualTo(1d, probability);
    }

    private static InferenceArtifactBundle LoadPreparedBundle()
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

        return new InferenceArtifactBundleLoader().Load(bundlePath);
    }

    private static string GetEnvironmentValueOrDefault(string name, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}

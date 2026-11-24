using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Onnx;
using Themis.Inference.Providers;
using Themis.TestSupport;

namespace Themis.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class RlcdCandidateScreeningTests
{
    private const int SequenceLength = 512;
    private const int MaxOptions = 32;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InferAsync_WhenGueyenonoLayaExportUsesRlcdInputs_ReturnsTypedAnswers()
    {
        var bundlePath = await PackCandidateAsync(new Candidate(
            "gueyenono/laya-onnx",
            "b8c5eef549fd86632a7d5bee21b528958ae2c81f",
            "model.onnx",
            "tokenizer/tokenizer.json",
            "rl_agent_config.json"));

        var response = await InferAsync(bundlePath, RlcdIntegrationRequests.CreateTypedDecisionRequest());

        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
        TestContext.WriteLine($"model={response.Model}");
    }

    [TestMethod]
    public async Task InferAsync_WhenIntentRouterLayaExportUsesRlcdInputs_ReturnsChoiceAnswer()
    {
        var bundlePath = await PackCandidateAsync(new Candidate(
            "vrajnotviraj/laya-intent-router-400m-onnx",
            "c5237c76f2987c85ed8b67a8dfff11afe3cded75",
            "laya.onnx",
            "tokenizer.json",
            "rl_agent_config.json"));
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { message = "I want to cancel my order 88213." }),
            "A user sent this message to a conversational workflow that branches into the paths below.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(
                    QuestionType.Choice,
                    "Which path is the message asking for?",
                    JsonSerializer.SerializeToElement(new
                    {
                        cancel_order = "Customer wants to cancel an existing order",
                        order_status = "Customer wants to know the status or location of their order",
                        __none__ = "Gibberish, filler words, or a message unrelated to every other path"
                    }))
            });

        var response = await InferAsync(bundlePath, request);

        Assert.HasCount(1, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["route"]);
        var choice = (ChoiceAnswer)response.Answers["route"];
        Assert.AreEqual("cancel_order", choice.Choice);
        Assert.IsGreaterThan(0.9, choice.Confidence);
        TestContext.WriteLine($"model={response.Model}");
        TestContext.WriteLine($"choice={JsonSerializer.Serialize(choice)}");
    }

    [TestMethod]
    public async Task InferAsync_WhenTi3xLayaGraphUsesShapeForVal59_ReturnsTypedAnswers()
    {
        var bundlePath = await PackCandidateAsync(new Candidate(
            "ti3x-m/laya-onnx",
            "5c7a29273cf287b52bf6fffd8155fe8c43cc925e",
            "onnx/model.onnx",
            "tokenizer/tokenizer.json",
            "config.json")
        {
            ActionLogitsOutput = "logits"
        });

        var response = await InferAsync(bundlePath, RlcdIntegrationRequests.CreateTypedDecisionRequest());

        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
        TestContext.WriteLine($"model={response.Model}");
    }

    private static async Task<string> PackCandidateAsync(Candidate candidate)
    {
        var modelRoot = ResolveModelRoot();
        var bundlePath = Path.Combine(modelRoot, "candidate-screening", candidate.BundleName);
        var manifestPath = Path.Combine(bundlePath, "manifest.json");
        if (File.Exists(manifestPath))
        {
            using var cachedBundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var source = cachedBundle.Manifest.Source;
            var contract = cachedBundle.Manifest.RlcdModelContract;
            if (source is not null &&
                source.RepositoryId.Equals(candidate.RepositoryId, StringComparison.Ordinal) &&
                source.Revision.Equals(candidate.Revision, StringComparison.Ordinal) &&
                source.ModelFile.Equals(candidate.ModelFile, StringComparison.Ordinal) &&
                source.TokenizerFile.Equals(candidate.TokenizerFile, StringComparison.Ordinal) &&
                cachedBundle.Manifest.ModelId.Equals(
                    candidate.RepositoryId.Split('/').Last(),
                    StringComparison.Ordinal) &&
                contract is not null &&
                contract.TokenIdsInput.Equals("input_ids", StringComparison.Ordinal) &&
                contract.AttentionMaskInput.Equals("attention_mask", StringComparison.Ordinal) &&
                contract.MarkerPositionsInput.Equals("marker_pos", StringComparison.Ordinal) &&
                contract.MarkerMaskInput.Equals("marker_mask", StringComparison.Ordinal) &&
                contract.QuestionTypeInput.Equals("qtype", StringComparison.Ordinal) &&
                contract.DecisionLogitsOutput.Equals("logits", StringComparison.Ordinal) &&
                contract.ActionLogitsOutput.Equals(candidate.ActionLogitsOutput ?? "act_logits", StringComparison.Ordinal) &&
                contract.SequenceLength == SequenceLength &&
                contract.MaxOptions == MaxOptions &&
                !contract.SupportsQuestionBatching)
            {
                return bundlePath;
            }

            throw new InvalidDataException(
                $"Cached candidate bundle '{bundlePath}' does not match {candidate.RepositoryId}@{candidate.Revision}.");
        }

        var services = new ServiceCollection()
            .AddThemisOnnxModelPackers(options =>
            {
                options.DefaultSequenceLength = SequenceLength;
                options.DefaultMaxOptions = MaxOptions;
            })
            .ConfigureThemisRlcdOnnxContractDefaults(options =>
                options.DefaultActionLogitsOutput = candidate.ActionLogitsOutput)
            .AddThemisHuggingFaceModelDownloader();
        using var serviceProvider = services.BuildServiceProvider();
        var request = new ModelPackRequest
        {
            Source = candidate.RepositoryId,
            Revision = candidate.Revision,
            OutputDirectory = bundlePath,
            ModelRootDirectory = modelRoot,
            ModelFile = candidate.ModelFile,
            TokenizerFile = candidate.TokenizerFile,
            ConfigFile = candidate.ConfigFile,
            SequenceLength = SequenceLength,
            MaxOptions = MaxOptions,
            AllowDownload = true
        };

        await serviceProvider.GetRequiredService<IModelPackerRegistry>()
            .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey)
            .PackAsync(request, CancellationToken.None);
        return bundlePath;
    }

    private static async Task<Themis.Common.Responses.DecisionResponse> InferAsync(
        string bundlePath,
        DecisionRequest request)
    {
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        return await provider.InferAsync(request, bundle.Manifest.ModelId, CancellationToken.None);
    }

    private static string ResolveModelRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH");
        return string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Themis",
                "test-models")
            : Path.GetFullPath(configuredRoot);
    }

    private sealed record Candidate(
        string RepositoryId,
        string Revision,
        string ModelFile,
        string TokenizerFile,
        string ConfigFile)
    {
        public string? ActionLogitsOutput { get; init; }

        public string BundleName =>
            $"{RepositoryId.Replace('/', '-')}-{Revision[..8]}-{Path.GetFileNameWithoutExtension(ModelFile)}";
    }
}

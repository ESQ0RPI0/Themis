using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference.Artifacts;
using Themis.Inference.Models;
using Themis.Inference.Onnx;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference.Onnx;

/// <summary>Validates built-in ONNX handlers, contract resolution, manifest building, packing, and session execution.</summary>
[TestClass]
public sealed class RlcdOnnxContractAndPackingTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public async Task RlcdOnnxModelPacker_WhenSourceDirectoryIsValid_PacksAndRunsEndToEndInference()
    {
        var sourceDir = Path.Combine(_root, "src-rlcd");
        var outputDir = Path.Combine(_root, "bundle-rlcd");
        Directory.CreateDirectory(sourceDir);
        File.WriteAllBytes(
            Path.Combine(sourceDir, "model.onnx"),
            SyntheticOnnxModelBuilder.CreateRlcdModel(
                batchSize: 1,
                sequenceLength: 128,
                maxOptions: 4,
                decisionLogits: [0.1f, 2.4f, -0.5f, 0.0f],
                actionLogits: [2.0f, 0.5f]));
        File.WriteAllText(
            Path.Combine(sourceDir, "tokenizer.json"),
            SyntheticOnnxModelBuilder.CreateRlcdTokenizerJson());
        File.WriteAllText(
            Path.Combine(sourceDir, "rl_agent_config.json"),
            """{"temperature":[1.0,1.0,1.0],"temperature_by_options":{"choice_2":1.2}}""");
        File.WriteAllText(Path.Combine(sourceDir, "LICENSE"), "Apache-2.0 test license");

        var previousModelPath = Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH");
        Environment.SetEnvironmentVariable("THEMIS_MODEL_PATH", _root);
        try
        {
            using var services = new ServiceCollection().BuildServiceProvider();
            var packer = new RlcdOnnxModelPacker(services);
            await packer.PackAsync(
                new ModelPackRequest
                {
                    Source = sourceDir,
                    OutputDirectory = outputDir,
                    ModelFile = "model.onnx",
                    TokenizerFile = "tokenizer.json",
                    ConfigFile = "rl_agent_config.json",
                    SequenceLength = 128,
                    MaxOptions = 4
                },
                CancellationToken.None);
        }
        finally
        {
            Environment.SetEnvironmentVariable("THEMIS_MODEL_PATH", previousModelPath);
        }

        Assert.IsTrue(File.Exists(Path.Combine(outputDir, "manifest.json")));
        Assert.IsTrue(File.Exists(Path.Combine(outputDir, "LICENSE")));

        using var bundle = new InferenceArtifactBundleLoader().Load(outputDir);
        using var provider = new OnnxDecisionInferenceProvider(
            bundle,
            new RunOptions(),
            new OnnxInferenceRuntimeInitializer(),
            NullLoggerFactory.Instance,
            executionProviderPolicies: null,
            rlcdInputOptions: new RlcdInputOptions
            {
                PromptAndOptionsTokenBudget = 64,
                MaximumTokensPerOption = 16
            });

        var request = CreateMultiQuestionRequest();
        var response = await provider.InferAsync(request, bundle.Manifest.ModelId, CancellationToken.None);

        Assert.AreEqual(2, response.Answers.Count);
        var choice = (ChoiceAnswer)response.Answers["team"];
        Assert.AreEqual("technical", choice.Choice);
        Assert.IsNotNull(choice.Extras);
        var noul = (NoulAnswer)response.Answers["urgent"];
        Assert.IsGreaterThan(0.5, noul.Probability);
    }

    [TestMethod]
    public async Task RlcdOnnxDecisionContractHandler_WhenQuestionBatchingEnabled_RunsSingleBatchedPass()
    {
        var bundleDir = Path.Combine(_root, "bundle-rlcd-batched");
        Directory.CreateDirectory(bundleDir);
        File.WriteAllBytes(
            Path.Combine(bundleDir, "model.onnx"),
            SyntheticOnnxModelBuilder.CreateRlcdModel(
                batchSize: 2,
                sequenceLength: 128,
                maxOptions: 4,
                decisionLogits: [2.0f, 0.1f, 0.0f, 0.0f, -1.0f, 2.5f, 0.0f, 0.0f],
                actionLogits: [1.0f, 0.0f, 0.0f, 1.0f],
                dynamicBatch: true));
        File.WriteAllText(
            Path.Combine(bundleDir, "tokenizer.json"),
            SyntheticOnnxModelBuilder.CreateRlcdTokenizerJson());

        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = "rlcd-batched",
            Architecture = "rlcd-onnx-import",
            Runtime = "onnx",
            ContractType = "rlcd-v1",
            RlcdContractType = "rlcd-v1",
            WeightsFile = "model.onnx",
            TokenizerFile = "tokenizer.json",
            TokenizerFormat = "huggingface-tokenizer-json",
            OnnxModelFile = "model.onnx",
            InputShape = [1, 128],
            OutputShapes = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal)
            {
                ["decision"] = [1, 4],
                ["action"] = [1, 2]
            },
            RlcdModelContract = new RlcdOnnxModelContract
            {
                TokenIdsInput = "input_ids",
                AttentionMaskInput = "attention_mask",
                MarkerPositionsInput = "marker_pos",
                MarkerMaskInput = "marker_mask",
                QuestionTypeInput = "qtype",
                DecisionLogitsOutput = "logits",
                ActionLogitsOutput = "act_logits",
                SequenceLength = 128,
                MaxOptions = 4,
                SupportsQuestionBatching = true
            },
            Files =
            [
                new InferenceArtifactFile { Path = "model.onnx" },
                new InferenceArtifactFile { Path = "tokenizer.json" }
            ]
        };
        File.WriteAllText(Path.Combine(bundleDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        using var bundle = new InferenceArtifactBundleLoader().Load(bundleDir);
        using var provider = new OnnxDecisionInferenceProvider(
            bundle,
            new RunOptions(),
            new OnnxInferenceRuntimeInitializer(),
            NullLoggerFactory.Instance,
            executionProviderPolicies: null,
            rlcdInputOptions: new RlcdInputOptions
            {
                PromptAndOptionsTokenBudget = 64,
                MaximumTokensPerOption = 16
            });

        await provider.PrepareBatchAsync(["rlcd-batched"], CancellationToken.None);
        var response = await provider.InferAsync(CreateMultiQuestionRequest(), "rlcd-batched", CancellationToken.None);

        Assert.AreEqual("billing", ((ChoiceAnswer)response.Answers["team"]).Choice);
        Assert.IsGreaterThan(0.5, ((NoulAnswer)response.Answers["urgent"]).Probability);
    }

    [TestMethod]
    public async Task TransformersOnnxDecisionContractHandler_WhenTokenTypeIdsPresent_ReturnsTypedAnswers()
    {
        var bundleDir = Path.Combine(_root, "bundle-transformers");
        Directory.CreateDirectory(bundleDir);
        File.WriteAllBytes(
            Path.Combine(bundleDir, "model.onnx"),
            SyntheticOnnxModelBuilder.CreateTransformersModel(
                batchSize: 1,
                sequenceLength: 32,
                labelCount: 2,
                logits: [0.2f, 2.2f],
                includeTokenTypeIds: true));
        File.WriteAllText(
            Path.Combine(bundleDir, "tokenizer.json"),
            SyntheticOnnxModelBuilder.CreateRlcdTokenizerJson());

        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = "transformers-seq",
            Architecture = "bert",
            Runtime = "onnx",
            ContractType = "transformers-sequence-classification-v1",
            WeightsFile = "model.onnx",
            TokenizerFile = "tokenizer.json",
            TokenizerFormat = "huggingface-tokenizer-json",
            OnnxModelFile = "model.onnx",
            InputShape = [1, 32],
            OutputShapes = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal)
            {
                ["logits"] = [1, 2]
            },
            TransformersModelContract = new TransformersOnnxModelContract
            {
                TokenIdsInput = "input_ids",
                AttentionMaskInput = "attention_mask",
                TokenTypeIdsInput = "token_type_ids",
                LogitsOutput = "logits",
                SequenceLength = 32,
                LabelCount = 2
            },
            Files =
            [
                new InferenceArtifactFile { Path = "model.onnx" },
                new InferenceArtifactFile { Path = "tokenizer.json" }
            ]
        };
        File.WriteAllText(Path.Combine(bundleDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        using var bundle = new InferenceArtifactBundleLoader().Load(bundleDir);
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var request = new DecisionRequest(
            JsonDocument.Parse("""{"message":"App crashes on startup"}""").RootElement.Clone(),
            "Route issue",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["team"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick team",
                    new Dictionary<string, string>
                    {
                        ["billing"] = "charges",
                        ["technical"] = "crashes"
                    })
            });

        var response = await provider.InferAsync(request, "transformers-seq", CancellationToken.None);

        Assert.AreEqual("technical", ((ChoiceAnswer)response.Answers["team"]).Choice);
    }

    [TestMethod]
    public void RlcdOnnxModelContractResolver_WhenGraphIsMissingInputs_ThrowsInvalidDataException()
    {
        var modelPath = Path.Combine(_root, "transformers.onnx");
        File.WriteAllBytes(modelPath, SyntheticOnnxModelBuilder.CreateTransformersModel());
        using var session = new InferenceSession(modelPath);
        var settings = CreatePackSettings();

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdOnnxModelContractResolver.Resolve(session, settings, null, null, null));
    }

    [TestMethod]
    public void RlcdOnnxModelContractResolver_WhenInputNamesDuplicate_ThrowsInvalidDataException()
    {
        var modelPath = Path.Combine(_root, "rlcd.onnx");
        File.WriteAllBytes(modelPath, SyntheticOnnxModelBuilder.CreateRlcdModel());
        using var session = new InferenceSession(modelPath);
        var settings = CreatePackSettings() with { DefaultAttentionMaskInput = "input_ids" };

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdOnnxModelContractResolver.Resolve(session, settings, null, null, null));
    }

    [TestMethod]
    public void RlcdOnnxModelContractResolver_WhenOutputIsMissing_ThrowsInvalidDataException()
    {
        var modelPath = Path.Combine(_root, "rlcd-out.onnx");
        File.WriteAllBytes(modelPath, SyntheticOnnxModelBuilder.CreateRlcdModel());
        using var session = new InferenceSession(modelPath);
        var settings = CreatePackSettings() with { DefaultDecisionLogitsOutput = "nonexistent_output" };

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdOnnxModelContractResolver.Resolve(session, settings, null, null, null));
    }

    [TestMethod]
    public void RlcdOnnxModelContractResolver_WhenMaxOptionsExceedsGraphWidth_CapsToGraphWidth()
    {
        var capped = RlcdOnnxModelContractResolver.ResolveMaxOptions(
            requestedMaxOptions: 16,
            markerPositionDimensions: [1, 8],
            markerMaskDimensions: [1, 6],
            decisionLogitsDimensions: [1, 10]);

        Assert.AreEqual(6, capped);
    }

    [TestMethod]
    public void RlcdOnnxModelContractResolver_WhenRequestedMaxOptionsBelowTwo_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            RlcdOnnxModelContractResolver.ResolveMaxOptions(1, [1, 4], [1, 4], [1, 4]));
    }

    [TestMethod]
    public void RlcdOnnxModelContractResolver_WhenOutputNamesAreNonStandard_ResolvesOrderedFallback()
    {
        var (decision, action) = RlcdOnnxModelContractResolver.ResolveOutputNames(["out_0", "out_1"]);

        Assert.AreEqual("out_0", decision);
        Assert.AreEqual("out_1", action);
    }

    [TestMethod]
    public void RlcdOnnxBundleManifestBuilder_WhenRequestedConfigAbsent_FallsBackToLayaConfig()
    {
        var resolved = RlcdOnnxBundleManifestBuilder.ResolveConfigFileName(
            ["model.onnx", "laya_config.json"],
            "rl_agent_config.json");

        Assert.AreEqual("laya_config.json", resolved);
    }

    [TestMethod]
    public async Task OnnxInferenceSessionExecutor_WhenRequiredExecutionProviderIsUnavailable_ThrowsThemisException()
    {
        var modelPath = Path.Combine(_root, "exec.onnx");
        File.WriteAllBytes(modelPath, SyntheticOnnxModelBuilder.CreateTransformersModel());
        var config = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            RequiredExecutionProviderName = "NonExistentExecutionProvider"
        };
        using var executor = new OnnxInferenceSessionExecutor(
            modelPath,
            new RunOptions(),
            new StubRuntimeInitializer(config),
            config,
            null,
            "exec-model",
            NullLogger<OnnxInferenceSessionExecutor>.Instance);

        await Assert.ThrowsExactlyAsync<ThemisException>(
            async () => await executor.EnsureSessionAsync(CancellationToken.None));
    }

    [TestMethod]
    public void OnnxInferenceSessionExecutor_WhenFreeDimensionOverrideIsNotPositive_ThrowsArgumentException()
    {
        var modelPath = Path.Combine(_root, "exec-dim.onnx");
        File.WriteAllBytes(modelPath, SyntheticOnnxModelBuilder.CreateTransformersModel());
        var config = new InferenceRuntimeConfiguration();

        Assert.ThrowsExactly<ArgumentException>(() =>
            new OnnxInferenceSessionExecutor(
                modelPath,
                new RunOptions(),
                new StubRuntimeInitializer(config),
                config,
                new Dictionary<string, long> { ["batch_size"] = 0 },
                "exec-model",
                NullLogger<OnnxInferenceSessionExecutor>.Instance));
    }

    private static DecisionRequest CreateMultiQuestionRequest() =>
        new(
            JsonDocument.Parse("""{"message":"Service crashes after invoice payment"}""").RootElement.Clone(),
            "Triage support ticket",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["team"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick owning team",
                    new Dictionary<string, string>
                    {
                        ["billing"] = "invoices and payments",
                        ["technical"] = "crashes and outages"
                    }),
                ["urgent"] = QuestionDefinition.FromCriteria(
                    QuestionType.Noul,
                    "Is this urgent?",
                    new Dictionary<string, string>())
            });

    private static RlcdOnnxPackSettings CreatePackSettings() =>
        new(
            Source: "local",
            Revision: "local",
            ModelFile: "model.onnx",
            TokenizerFile: "tokenizer.json",
            ConfigFile: "rl_agent_config.json",
            ManifestTemplateFile: null,
            DefaultTokenIdsInput: null,
            DefaultAttentionMaskInput: null,
            DefaultMarkerPositionsInput: null,
            DefaultMarkerMaskInput: null,
            DefaultQuestionTypeInput: null,
            DefaultDecisionLogitsOutput: null,
            DefaultActionLogitsOutput: null,
            SequenceLength: 128,
            MaxOptions: 4,
            ExternalDataFiles: [],
            IncludeFileNames: [],
            IncludeExtensions: [],
            ExcludeFileNames: [],
            ExcludeExtensions: []);

    private sealed class StubRuntimeInitializer(InferenceRuntimeConfiguration configuration)
        : IInferenceRuntimeInitializer
    {
        public InferenceRuntimeConfiguration Configuration { get; } = configuration;

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

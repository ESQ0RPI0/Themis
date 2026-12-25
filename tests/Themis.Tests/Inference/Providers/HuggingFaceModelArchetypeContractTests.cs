using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Gguf.Runtime;
using Themis.Inference.Onnx;
using Themis.Inference.Providers;
using Themis.Inference.Remote.SystemOne;
using Themis.Tests.Inference.Onnx;

namespace Themis.Tests.Inference.Providers;

/// <summary>
/// Verifies that existing Themis modular seams adapt to diverse Hugging Face decision-model archetypes
/// without changing public contracts.
/// </summary>
[TestClass]
public sealed class HuggingFaceModelArchetypeContractTests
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

    /// <summary>
    /// Archetype 1 (modeled on fastino/GLiNER2.5-Decide): compact multi-head encoder classifier
    /// scoring multiple label sets in one ONNX forward pass via IOnnxDecisionContractFactory.
    /// </summary>
    [TestMethod]
    public async Task OnnxDecisionInferenceProvider_WhenMultiHeadEncoderArchetypeIsRegistered_ScoresAllHeadsInOnePass()
    {
        var bundleDir = Path.Combine(_root, "multi-head-encoder");
        Directory.CreateDirectory(bundleDir);
        File.WriteAllBytes(
            Path.Combine(bundleDir, "model.onnx"),
            SyntheticOnnxModelBuilder.CreateConstantOutputsModel(
                [("input_ids", SyntheticOnnxModelBuilder.TensorInt64, [1, 16])],
                [
                    ("intent_logits", [1, 3], [0.2f, 3.1f, -0.4f]),
                    ("priority_logits", [1, 2], [-1.2f, 2.0f])
                ]));
        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = "gliner-archetype",
            Architecture = "multi-head-encoder",
            Runtime = "onnx",
            ContractType = "multi-head-encoder-v1",
            OnnxModelFile = "model.onnx",
            Files = [new InferenceArtifactFile { Path = "model.onnx" }]
        };
        File.WriteAllText(Path.Combine(bundleDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        IOnnxDecisionContractFactory factory = new MultiHeadEncoderContractFactory();
        using var bundle = new InferenceArtifactBundleLoader(factory.CanHandle, factory.ValidateManifest)
            .Load(bundleDir);
        using var provider = new OnnxDecisionInferenceProvider(
            bundle,
            new RunOptions(),
            new OnnxInferenceRuntimeInitializer(),
            null,
            null,
            null,
            null,
            [factory]);

        var request = new DecisionRequest(
            JsonDocument.Parse("""{"text":"Charged twice after service outage, refund please"}""").RootElement.Clone(),
            "Classify support intent and urgency",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["intent"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick customer intent",
                    new Dictionary<string, string>
                    {
                        ["order_status"] = "order tracking",
                        ["refund_request"] = "billing refund",
                        ["bug_report"] = "software defect"
                    }),
                ["priority"] = QuestionDefinition.FromCriteria(
                    QuestionType.Noul,
                    "High priority?",
                    new Dictionary<string, string>())
            });

        var response = await provider.InferAsync(request, "gliner-archetype", CancellationToken.None);

        Assert.AreEqual("refund_request", ((ChoiceAnswer)response.Answers["intent"]).Choice);
        Assert.IsGreaterThan(0.5, ((NoulAnswer)response.Answers["priority"]).Probability);
    }

    /// <summary>
    /// Archetype 2 (modeled on sKT-Ai-Labs/Speed-2-Decider-Pro): causal-LM returning rank-3 logits
    /// [batch, seq_len, vocab] scored by summed candidate-option token log-probs + softmax.
    /// </summary>
    [TestMethod]
    public async Task OnnxDecisionInferenceProvider_WhenCausalLmLogProbArchetypeIsRegistered_ScoresRank3Logits()
    {
        var bundleDir = Path.Combine(_root, "causal-lm-logprob");
        Directory.CreateDirectory(bundleDir);
        // 2 candidate options, sequence length 3, vocab size 4:
        // Option 0 targets token 1 at pos 1 (logit 3.0 vs others 0.0)
        // Option 1 targets token 2 at pos 1 (logit 0.5 vs others 0.0)
        float[] rank3Logits =
        [
            0f, 0f, 0f, 0f,  0f, 3.0f, 0f, 0f,  0f, 0f, 0f, 0f,
            0f, 0f, 0f, 0f,  0f, 0f, 0.5f, 0f,  0f, 0f, 0f, 0f
        ];
        File.WriteAllBytes(
            Path.Combine(bundleDir, "model.onnx"),
            SyntheticOnnxModelBuilder.CreateConstantOutputsModel(
                [("input_ids", SyntheticOnnxModelBuilder.TensorInt64, [2, 3])],
                [("logits", [2, 3, 4], rank3Logits)]));
        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = "causal-decider-archetype",
            Architecture = "moe-causal-lm",
            Runtime = "onnx",
            ContractType = "causal-logprob-v1",
            OnnxModelFile = "model.onnx",
            Files = [new InferenceArtifactFile { Path = "model.onnx" }]
        };
        File.WriteAllText(Path.Combine(bundleDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        IOnnxDecisionContractFactory factory = new CausalLmLogProbContractFactory();
        using var bundle = new InferenceArtifactBundleLoader(factory.CanHandle, factory.ValidateManifest)
            .Load(bundleDir);
        using var provider = new OnnxDecisionInferenceProvider(
            bundle,
            new RunOptions(),
            new OnnxInferenceRuntimeInitializer(),
            null,
            null,
            null,
            null,
            [factory]);

        var request = new DecisionRequest(
            JsonDocument.Parse("""{"message":"Refund double charge"}""").RootElement.Clone(),
            "Should we refund?",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["decision"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick team",
                    new Dictionary<string, string>
                    {
                        ["billing"] = "billing team",
                        ["shipping"] = "shipping team"
                    })
            });

        var response = await provider.InferAsync(request, "causal-decider-archetype", CancellationToken.None);

        var choice = (ChoiceAnswer)response.Answers["decision"];
        Assert.AreEqual("billing", choice.Choice);
        Assert.IsGreaterThan(0.5, choice.Confidence);
    }

    /// <summary>
    /// Archetype 3 (modeled on baselabs/joey-1, nvidia/NVIDIA-Nemotron-3.5-Decision-8B-BF16,
    /// and sensenova/SenseNova-Decision-4B): self-hosted HTTP servers adapted through
    /// SystemOneDecisionHttpProtocolOptions request/response customizers.
    /// </summary>
    [TestMethod]
    public async Task SystemOneDecisionInference_WhenCustomizedForSelfHostedDecisionServer_AppliesLayoutAndReadsAnswers()
    {
        string? capturedBody = null;
        var services = new ServiceCollection();
        services.AddThemisSystemOneDecisionInference(protocol =>
                protocol.AddRequestCustomizer((_, _, body) =>
                {
                    body["attention_layout"] = "throughput";
                }))
            .ConfigureHttpClient((_, client) =>
            {
                client.BaseAddress = new Uri("http://localhost:8000/");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(async (httpRequest, ct) =>
            {
                capturedBody = await httpRequest.Content!.ReadAsStringAsync(ct);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """
                        {
                          "model": "nemotron-3.5-decision-8b",
                          "answers": {
                            "team": { "type": "choice", "choice": "billing", "probabilities": { "billing": 0.91, "technical": 0.09 } },
                            "refund": { "type": "noul", "noul": 0.94 }
                          },
                          "usage": { "input_tokens": 42, "output_tokens": 2 }
                        }
                        """,
                        Encoding.UTF8,
                        "application/json")
                };
            }));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();

        var request = new DecisionRequest(
            JsonDocument.Parse("""{"message":"Charged twice"}""").RootElement.Clone(),
            "Triage ticket",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["team"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick team",
                    new Dictionary<string, string>
                    {
                        ["billing"] = "charges and refunds",
                        ["technical"] = "outages"
                    }),
                ["refund"] = QuestionDefinition.FromCriteria(
                    QuestionType.Noul,
                    "Asking for refund?",
                    new Dictionary<string, string>())
            });

        var response = await provider.InferAsync(request, "nemotron-3.5-decision-8b", CancellationToken.None);

        var payload = JsonNode.Parse(capturedBody!)!.AsObject();
        Assert.AreEqual("throughput", payload["attention_layout"]!.GetValue<string>());
        Assert.AreEqual("billing", ((ChoiceAnswer)response.Answers["team"]).Choice);
        Assert.IsGreaterThan(0.9, ((NoulAnswer)response.Answers["refund"]).Probability);
    }

    /// <summary>
    /// Archetype 4 (modeled on sensenova/SenseNova-Decision-4B-GGUF and causal GGUF quants):
    /// verifies that RlcdGgufBundle allows custom IRlcdGgufDecisionContractFactory runtimes
    /// with auxiliary artifacts (such as mmproj) while enforcing SHA-256 integrity.
    /// </summary>
    [TestMethod]
    public void RlcdGgufBundle_WhenCustomFactoryClaimsNonEmbeddingRuntime_LoadsAndVerifiesIntegrity()
    {
        var modelPath = Path.Combine(_root, "decision-Q8_0.gguf");
        var projectorPath = Path.Combine(_root, "mmproj-F16.gguf");
        File.WriteAllBytes(modelPath, "gguf-model-bytes"u8.ToArray());
        File.WriteAllBytes(projectorPath, "gguf-projector-bytes"u8.ToArray());

        var manifest = new RlcdGgufModelManifest
        {
            SchemaVersion = 1,
            ModelId = "custom-gguf-decider",
            Runtime = "llama.cpp-direct",
            ContractType = "custom-gguf-direct-v1",
            ModelFile = "decision-Q8_0.gguf",
            Files =
            [
                CreateFileEntry(modelPath, "decision-Q8_0.gguf"),
                CreateFileEntry(projectorPath, "mmproj-F16.gguf")
            ]
        };
        File.WriteAllText(
            Path.Combine(_root, RlcdGgufBundle.ManifestFileName),
            JsonSerializer.Serialize(manifest));

        var customFactory = new CustomGgufRuntimeFactory();
        using var bundle = RlcdGgufBundle.Load(_root, [customFactory]);

        Assert.AreEqual("llama.cpp-direct", bundle.Manifest.Runtime);
        Assert.IsTrue(customFactory.Validated);
    }

    private static InferenceArtifactFile CreateFileEntry(string fullPath, string relativePath)
    {
        var bytes = File.ReadAllBytes(fullPath);
        return new InferenceArtifactFile
        {
            Path = relativePath,
            ByteLength = bytes.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
        };
    }

    private sealed class MultiHeadEncoderContractFactory : IOnnxDecisionContractFactory
    {
        public bool CanHandle(InferenceArtifactManifest manifest) =>
            manifest.ContractType.Equals("multi-head-encoder-v1", StringComparison.OrdinalIgnoreCase);

        public IOnnxDecisionContractHandler Create(OnnxDecisionContractContext context) =>
            new MultiHeadEncoderContractHandler(context.Manifest.ModelId);
    }

    private sealed class MultiHeadEncoderContractHandler(string modelId) : IOnnxDecisionContractHandler
    {
        public IReadOnlyDictionary<string, long> FreeDimensionOverrides { get; } =
            new Dictionary<string, long>(StringComparer.Ordinal);

        public void Dispose()
        {
        }

        public async Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            InferenceSession session,
            IOnnxInferenceSessionRunner sessionRunner,
            CancellationToken cancellationToken)
        {
            var ids = new DenseTensor<long>(new long[16], [1, 16]);
            using var outputs = await sessionRunner.RunAndCollectAsync(
                session,
                [NamedOnnxValue.CreateFromTensor("input_ids", ids)],
                cancellationToken).ConfigureAwait(false);

            var intentLogits = OnnxTensorOutputReader.ReadOutput(outputs, "intent_logits")[0];
            var priorityLogits = OnnxTensorOutputReader.ReadOutput(outputs, "priority_logits")[0];

            var intentProbs = Softmax(intentLogits);
            var labels = request.Questions["intent"].Criteria.EnumerateObject().Select(static p => p.Name).ToArray();
            var distribution = labels.Zip(intentProbs).ToDictionary(static x => x.First, static x => x.Second);
            var bestIndex = Array.IndexOf(intentProbs, intentProbs.Max());

            var priorityProbs = Softmax(priorityLogits);
            var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal)
            {
                ["intent"] = new ChoiceAnswer(labels[bestIndex], distribution, intentProbs[bestIndex]),
                ["priority"] = new NoulAnswer(priorityProbs[1], priorityProbs[1], Math.Max(priorityProbs[0], priorityProbs[1]))
            };

            return new DecisionResponse(answers, modelId, new DecisionUsage(16, answers.Count, 0));
        }
    }

    private sealed class CausalLmLogProbContractFactory : IOnnxDecisionContractFactory
    {
        public bool CanHandle(InferenceArtifactManifest manifest) =>
            manifest.ContractType.Equals("causal-logprob-v1", StringComparison.OrdinalIgnoreCase);

        public IOnnxDecisionContractHandler Create(OnnxDecisionContractContext context) =>
            new CausalLmLogProbContractHandler(context.Manifest.ModelId);
    }

    private sealed class CausalLmLogProbContractHandler(string modelId) : IOnnxDecisionContractHandler
    {
        public IReadOnlyDictionary<string, long> FreeDimensionOverrides { get; } =
            new Dictionary<string, long>(StringComparer.Ordinal);

        public void Dispose()
        {
        }

        public async Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            InferenceSession session,
            IOnnxInferenceSessionRunner sessionRunner,
            CancellationToken cancellationToken)
        {
            var ids = new DenseTensor<long>(new long[] { 1, 1, 0, 1, 2, 0 }, [2, 3]);
            using var outputs = await sessionRunner.RunAndCollectAsync(
                session,
                [NamedOnnxValue.CreateFromTensor("input_ids", ids)],
                cancellationToken).ConfigureAwait(false);

            var logits = OnnxTensorOutputReader.ReadRank3Output(outputs, "logits");
            int[] optionTargetTokens = [1, 2];
            var logProbs = new float[optionTargetTokens.Length];
            for (var index = 0; index < optionTargetTokens.Length; index++)
            {
                var stepLogits = logits[index][1];
                var stepProbs = Softmax(stepLogits);
                logProbs[index] = (float)Math.Log(stepProbs[optionTargetTokens[index]]);
            }

            var probs = Softmax(logProbs);
            var labels = request.Questions["decision"].Criteria.EnumerateObject().Select(static p => p.Name).ToArray();
            var distribution = labels.Zip(probs).ToDictionary(static x => x.First, static x => x.Second);
            var bestIndex = Array.IndexOf(probs, probs.Max());
            var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal)
            {
                ["decision"] = new ChoiceAnswer(labels[bestIndex], distribution, probs[bestIndex])
            };

            return new DecisionResponse(answers, modelId, new DecisionUsage(6, 1, 0));
        }
    }

    private sealed class CustomGgufRuntimeFactory : IRlcdGgufDecisionContractFactory
    {
        public bool Validated { get; private set; }

        public bool CanHandle(RlcdGgufModelManifest manifest) =>
            manifest.ContractType.Equals("custom-gguf-direct-v1", StringComparison.OrdinalIgnoreCase);

        public void ValidateManifest(RlcdGgufModelManifest manifest) => Validated = true;

        public IRlcdGgufDecisionContract Create(RlcdGgufDecisionContractContext context) =>
            throw new NotSupportedException("Not invoked in bundle-load test.");
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }

    private static double[] Softmax(float[] logits)
    {
        var max = logits.Max();
        var exp = logits.Select(value => Math.Exp(value - max)).ToArray();
        var sum = exp.Sum();
        return exp.Select(value => value / sum).ToArray();
    }
}

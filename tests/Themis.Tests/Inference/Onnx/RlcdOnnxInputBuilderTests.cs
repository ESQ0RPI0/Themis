using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Inference.Onnx;
using Themis.Inference.Tokenizers;

namespace Themis.Tests.Inference.Onnx;

/// <summary>Validates RLCD ONNX input tensor encoding, marker placement, and token budgeting.</summary>
[TestClass]
public sealed class RlcdOnnxInputBuilderTests
{
    private string _root = string.Empty;
    private ThemisRlcdTokenizer _tokenizer = null!;

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var tokenizerPath = Path.Combine(_root, "tokenizer.json");
        File.WriteAllText(tokenizerPath, SyntheticOnnxModelBuilder.CreateRlcdTokenizerJson());
        _tokenizer = ThemisRlcdTokenizer.Load(tokenizerPath);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public void CreateBatch_WhenRequestHasChoiceScoreAndNoul_EncodesAllQuestionTypesAndMarkers()
    {
        var request = new DecisionRequest(
            JsonDocument.Parse("""{"message":"Charged twice"}""").RootElement.Clone(),
            "Triage support ticket",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["choice"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick team",
                    new Dictionary<string, string?>
                    {
                        ["billing"] = "invoices",
                        ["other"] = null
                    }),
                ["score"] = QuestionDefinition.FromCriteria(
                    QuestionType.Score,
                    "Rate urgency",
                    new[] { "low", "medium", "high" }),
                ["noul"] = QuestionDefinition.FromCriteria(
                    QuestionType.Noul,
                    "Needs escalation?",
                    new Dictionary<string, string>())
            });
        var contract = CreateContract(sequenceLength: 192, maxOptions: 4);
        var inputOptions = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 128,
            MaximumTokensPerOption = 32
        };

        var batch = RlcdOnnxInputBuilder.CreateBatch(
            request,
            contract,
            _tokenizer,
            inputOptions,
            CancellationToken.None);

        CollectionAssert.AreEqual(new long[] { 3, 192 }, batch.InputShape);
        CollectionAssert.AreEqual(new long[] { 3, 4 }, batch.MarkerShape);
        CollectionAssert.AreEqual(new long[] { 0, 1, 2 }, batch.QuestionTypes);
        Assert.IsGreaterThan(0, batch.InputTokens);
        Assert.AreEqual(_tokenizer.ClsTokenId, batch.Ids[0]);
        Assert.IsTrue(batch.MarkerMask[0]);
        Assert.IsTrue(batch.MarkerMask[1]);
        Assert.IsFalse(batch.MarkerMask[2]);
    }

    [TestMethod]
    public void CreateBatch_WhenOptionsExceedBudget_TruncatesOptionTokensToPreservePromptBudget()
    {
        var longDescription = new string('a', 120);
        var request = new DecisionRequest(
            JsonDocument.Parse("""{"text":"short"}""").RootElement.Clone(),
            "Classify",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["choice"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick option",
                    new Dictionary<string, string>
                    {
                        ["first"] = longDescription,
                        ["second"] = longDescription,
                        ["third"] = longDescription
                    })
            });
        var contract = CreateContract(sequenceLength: 128, maxOptions: 4);
        var inputOptions = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 64,
            MaximumTokensPerOption = 48
        };

        var batch = RlcdOnnxInputBuilder.CreateBatch(
            request,
            contract,
            _tokenizer,
            inputOptions,
            CancellationToken.None);

        Assert.AreEqual(128, batch.Ids.Length);
        Assert.IsTrue(batch.MarkerMask[0]);
        Assert.IsTrue(batch.MarkerMask[1]);
        Assert.IsTrue(batch.MarkerMask[2]);
    }

    [TestMethod]
    public void CreateBatch_WhenOptionCountExceedsMaxOptions_ThrowsInvalidDataException()
    {
        var request = new DecisionRequest(
            JsonDocument.Parse("""{"text":"state"}""").RootElement.Clone(),
            "Classify",
            new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
            {
                ["choice"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Pick option",
                    new Dictionary<string, string>
                    {
                        ["a"] = "one",
                        ["b"] = "two",
                        ["c"] = "three"
                    })
            });
        var contract = CreateContract(sequenceLength: 128, maxOptions: 2);
        var inputOptions = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 64,
            MaximumTokensPerOption = 16
        };

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdOnnxInputBuilder.CreateBatch(
                request,
                contract,
                _tokenizer,
                inputOptions,
                CancellationToken.None));
    }

    private static RlcdOnnxModelContract CreateContract(int sequenceLength, int maxOptions) =>
        new()
        {
            TokenIdsInput = "input_ids",
            AttentionMaskInput = "attention_mask",
            MarkerPositionsInput = "marker_pos",
            MarkerMaskInput = "marker_mask",
            QuestionTypeInput = "qtype",
            DecisionLogitsOutput = "logits",
            ActionLogitsOutput = "act_logits",
            SequenceLength = sequenceLength,
            MaxOptions = maxOptions
        };
}

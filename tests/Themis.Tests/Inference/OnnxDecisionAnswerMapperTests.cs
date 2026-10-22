using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Inference.Decisions;
using Themis.Inference.Onnx;
using Themis.TestSupport;

namespace Themis.Tests.Inference;

[TestClass]
public sealed class OnnxDecisionAnswerMapperTests
{
    [TestMethod]
    public void MapRlcd_WhenActionLogitsArePresent_ExposesNamespacedExtrasOnEachAnswerType()
    {
        var request = RlcdIntegrationRequests.CreateTypedDecisionRequest();
        var contract = CreateContract();
        float[][] decisionLogits = [[0f, 1f], [0f, 1f], [0f, 1f]];
        float[][] actionLogits = [[3f, 1f], [3f, 1f], [3f, 1f]];

        var answers = DecisionAnswerMapper.MapRlcd(
            request,
            decisionLogits,
            contract.Temperature,
            contract.TemperatureByOptions,
            actionLogits);

        const double expectedProbability = 0.8807970779778823;
        Assert.AreEqual(expectedProbability, ReadSerializedActionProbability(answers["choice"]), 0.000001);
        Assert.AreEqual(expectedProbability, ReadSerializedActionProbability(answers["score"]), 0.000001);
        Assert.AreEqual(expectedProbability, ReadSerializedActionProbability(answers["noul"]), 0.000001);
    }

    [TestMethod]
    public void MapRlcd_WhenActionLogitsAreAbsent_OmitsExtrasFromSerializedAnswer()
    {
        var request = RlcdIntegrationRequests.CreateTypedDecisionRequest();
        float[][] decisionLogits = [[0f, 1f], [0f, 1f], [0f, 1f]];

        var answer = DecisionAnswerMapper.MapRlcd(
            request,
            decisionLogits,
            null,
            null)["choice"];
        using var document = JsonDocument.Parse(JsonSerializer.Serialize<DecisionAnswer>(answer));

        Assert.IsFalse(document.RootElement.TryGetProperty("extras", out _));
        Assert.IsFalse(document.RootElement.TryGetProperty("actionProbability", out _));
    }

    [TestMethod]
    public void DecisionAnswer_WhenExtrasContainAnArray_SerializesTheArbitraryJsonValue()
    {
        using var extras = JsonDocument.Parse("""["first", "second"]""");
        var answer = new ChoiceAnswer(
            "billing",
            new Dictionary<string, double> { ["billing"] = 1d },
            1d)
        {
            Extras = extras.RootElement.Clone()
        };

        using var document = JsonDocument.Parse(JsonSerializer.Serialize<DecisionAnswer>(answer));
        var serializedExtras = document.RootElement.GetProperty("extras");

        Assert.AreEqual(JsonValueKind.Array, serializedExtras.ValueKind);
        Assert.AreEqual("first", serializedExtras[0].GetString());
        Assert.AreEqual("second", serializedExtras[1].GetString());
    }

    [TestMethod]
    public void DecisionAnswer_WhenExtrasAreUndefined_ThrowsArgumentException()
    {
        var answer = new ChoiceAnswer(
            "billing",
            new Dictionary<string, double> { ["billing"] = 1d },
            1d);

        Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = answer with { Extras = default(JsonElement) };
        });
    }

    private static double ReadSerializedActionProbability(DecisionAnswer answer)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize<DecisionAnswer>(answer));
        var root = document.RootElement;
        Assert.IsFalse(root.TryGetProperty("actionProbability", out _));
        return root.GetProperty("extras")
            .GetProperty("laya")
            .GetProperty("actionProbability")
            .GetDouble();
    }

    private static RlcdOnnxModelContract CreateContract() =>
        new()
        {
            TokenIdsInput = "input_ids",
            AttentionMaskInput = "attention_mask",
            MarkerPositionsInput = "marker_pos",
            MarkerMaskInput = "marker_mask",
            QuestionTypeInput = "qtype",
            DecisionLogitsOutput = "logits",
            ActionLogitsOutput = "act_logits",
            SequenceLength = 512,
            MaxOptions = 2
        };
}

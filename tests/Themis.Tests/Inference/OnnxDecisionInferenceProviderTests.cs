using Themis.Inference.Onnx;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference;

[TestClass]
public sealed class OnnxDecisionInferenceProviderTests
{
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void ShouldBatchRlcdQuestions_WhenContractCapabilityVaries_ReturnsDeclaredDecision(
        bool supportsQuestionBatching,
        bool expected)
    {
        var contract = new RlcdOnnxModelContract
        {
            TokenIdsInput = "input_ids",
            AttentionMaskInput = "attention_mask",
            MarkerPositionsInput = "marker_pos",
            MarkerMaskInput = "marker_mask",
            QuestionTypeInput = "qtype",
            DecisionLogitsOutput = "logits",
            ActionLogitsOutput = "act_logits",
            SequenceLength = 512,
            MaxOptions = 2,
            SupportsQuestionBatching = supportsQuestionBatching
        };

        var result = OnnxDecisionInferenceProvider.ShouldBatchRlcdQuestions(contract);

        Assert.AreEqual(expected, result);
    }
}

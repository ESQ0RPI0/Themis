using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference.Providers.Examples;

/// <summary>Returns deterministic custom answers for ONNX extension-point tests.</summary>
internal sealed class TestOnnxDecisionContractHandler(string modelId) : IOnnxDecisionContractHandler
{
    /// <inheritdoc />
    public IReadOnlyDictionary<string, long> FreeDimensionOverrides { get; } =
        new Dictionary<string, long>(StringComparer.Ordinal);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        InferenceSession session,
        IOnnxInferenceSessionRunner sessionRunner,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var answers = request.Questions.Keys.ToDictionary(
            static questionId => questionId,
            static _ => (DecisionAnswer)new ChoiceAnswer(
                "custom",
                new Dictionary<string, double> { ["custom"] = 1 },
                1),
            StringComparer.Ordinal);
        return Task.FromResult(new DecisionResponse(
            answers,
            modelId,
            new DecisionUsage(0, request.Questions.Count, 0)));
    }
}

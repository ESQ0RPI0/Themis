using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

/// <summary>Calls a registered embedding client and returns a deterministic GGUF decision.</summary>
internal sealed class TestRlcdGgufDecisionContract(string modelId) : IRlcdGgufDecisionContract
{
    /// <inheritdoc />
    public string ModelId { get; } = modelId;

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        IGgufEmbeddingClient embeddingClient,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await embeddingClient.GetEmbeddingsAsync(
            new IReadOnlyList<int>[] { new[] { 1 } },
            cancellationToken);
        var answers = request.Questions.Keys.ToDictionary(
            static questionId => questionId,
            static _ => (DecisionAnswer)new ChoiceAnswer(
                "custom",
                new Dictionary<string, double> { ["custom"] = 1 },
                1),
            StringComparer.Ordinal);
        return new DecisionResponse(
            answers,
            ModelId,
            new DecisionUsage(0, request.Questions.Count, 0));
    }
}

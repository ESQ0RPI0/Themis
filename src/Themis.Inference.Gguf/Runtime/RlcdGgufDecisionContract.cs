using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Decisions;
using Themis.Inference.Tokenizers;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Applies RLCD GGUF token, embedding, decision-head, and typed-answer semantics.</summary>
internal sealed class RlcdGgufDecisionContract : IRlcdGgufDecisionContract
{
    private readonly RlcdGgufModelManifest _manifest;
    private readonly ThemisRlcdTokenizer _tokenizer;
    private readonly RlcdGgufDecisionHead _head;

    /// <summary>Creates a contract implementation for a validated GGUF bundle.</summary>
    /// <param name="manifest">Bundle metadata and decision-head calibration.</param>
    /// <param name="tokenizer">Tokenizer loaded from the bundle.</param>
    /// <param name="head">Decision head loaded from the bundle.</param>
    public RlcdGgufDecisionContract(
        RlcdGgufModelManifest manifest,
        ThemisRlcdTokenizer tokenizer,
        RlcdGgufDecisionHead head)
    {
        _manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        _tokenizer = tokenizer ?? throw new ArgumentNullException(nameof(tokenizer));
        _head = head ?? throw new ArgumentNullException(nameof(head));
    }

    /// <inheritdoc />
    public string ModelId => _manifest.ModelId;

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
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(embeddingClient);
        var rows = RlcdGgufInputBuilder.CreateRows(request, _manifest, _tokenizer, cancellationToken);
        var tokenSequences = rows.Select(static row => row.TokenIds).ToArray();
        var embeddingsByQuestion = await embeddingClient.GetEmbeddingsAsync(
            tokenSequences,
            cancellationToken).ConfigureAwait(false);
        return MapOutputs(request, rows, embeddingsByQuestion, cancellationToken);
    }

    private DecisionResponse MapOutputs(
        DecisionRequest request,
        IReadOnlyList<RlcdGgufInputRow> rows,
        IReadOnlyList<IReadOnlyList<float[]>> embeddingsByQuestion,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(embeddingsByQuestion);
        if (rows.Count != request.Questions.Count ||
            embeddingsByQuestion.Count != rows.Count)
        {
            throw new InvalidDataException(
                "The RLCD GGUF contract requires one token row and embedding sequence per question.");
        }

        var logits = new float[rows.Count][];
        var inputTokens = 0;
        for (var index = 0; index < rows.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = rows[index];
            var embeddings = embeddingsByQuestion[index];
            if (embeddings.Count != row.TokenIds.Count)
            {
                throw new InvalidDataException(
                    $"The llama.cpp embeddings endpoint returned {embeddings.Count} token vectors for " +
                    $"{row.TokenIds.Count} input tokens in question {index}.");
            }

            foreach (var embedding in embeddings)
            {
                if (embedding.Length != _manifest.HiddenSize ||
                    embedding.Any(static value => !float.IsFinite(value)))
                {
                    throw new InvalidDataException(
                        "The llama.cpp endpoint returned an invalid RLCD token embedding.");
                }
            }

            logits[index] = _head.Score(
                embeddings,
                row.MarkerPositions,
                row.QuestionType,
                cancellationToken);
            inputTokens = checked(inputTokens + row.TokenIds.Count);
        }

        var answers = DecisionAnswerMapper.MapRlcd(
            request,
            logits,
            _manifest.Temperature,
            _manifest.TemperatureByOptions);
        return new DecisionResponse(
            answers,
            _manifest.ModelId,
            new DecisionUsage(inputTokens, request.Questions.Count, 0));
    }
}

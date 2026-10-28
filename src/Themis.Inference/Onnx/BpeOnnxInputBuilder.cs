using Microsoft.ML.Tokenizers;
using Themis.Common.Requests;

namespace Themis.Inference.Onnx;

/// <summary>Builds shared token ID and attention-mask inputs for BPE-based ONNX contracts.</summary>
internal static class BpeOnnxInputBuilder
{
    /// <summary>Encodes request questions into flattened BPE input arrays.</summary>
    /// <param name="request">Decision request to encode.</param>
    /// <param name="sequenceLength">Maximum number of tokens per question.</param>
    /// <param name="tokenizer">Tokenizer associated with the ONNX bundle.</param>
    /// <param name="includeTokenTypeIds">Whether the model requires token type IDs.</param>
    /// <param name="cancellationToken">Token used to cancel input construction.</param>
    /// <returns>The flattened BPE inputs and number of encoded input tokens.</returns>
    public static BpeOnnxInputBatch CreateBatch(
        DecisionRequest request,
        int sequenceLength,
        BpeTokenizer tokenizer,
        bool includeTokenTypeIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));
        ArgumentNullException.ThrowIfNull(tokenizer, nameof(tokenizer));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sequenceLength, nameof(sequenceLength));

        var state = DecisionRequestStateProjection.ToModelInputJson(request);
        var texts = request.Questions
            .Select(question => $"{request.CentralQuestion}\n{state}\n{question.Value.Instructions}")
            .ToArray();
        var ids = new long[texts.Length * sequenceLength];
        var masks = new long[ids.Length];
        var tokenTypeIds = includeTokenTypeIds ? new long[ids.Length] : null;
        var inputTokens = 0;
        for (var row = 0; row < texts.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tokens = tokenizer.EncodeToIds(texts[row], false, false)
                .Take(sequenceLength)
                .ToArray();
            inputTokens += tokens.Length;
            for (var column = 0; column < tokens.Length; column++)
            {
                ids[row * sequenceLength + column] = tokens[column];
                masks[row * sequenceLength + column] = 1;
            }
        }

        return new BpeOnnxInputBatch(
            ids,
            masks,
            tokenTypeIds,
            [texts.Length, sequenceLength],
            inputTokens);
    }
}

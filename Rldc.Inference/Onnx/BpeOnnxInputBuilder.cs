using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using Rldc.Common.Requests;

namespace Rldc.Inference.Onnx;

/// <summary>Builds shared token ID and attention-mask inputs for BPE-based ONNX contracts.</summary>
internal static class BpeOnnxInputBuilder
{
    /// <summary>Encodes request questions and creates the named ONNX tensor inputs.</summary>
    /// <param name="request">Decision request to encode.</param>
    /// <param name="sequenceLength">Maximum number of tokens per question.</param>
    /// <param name="tokenizer">Tokenizer associated with the ONNX bundle.</param>
    /// <param name="tokenIdsInput">Model input name for token IDs.</param>
    /// <param name="attentionMaskInput">Model input name for the attention mask.</param>
    /// <param name="tokenTypeIdsInput">Optional model input name for token type IDs.</param>
    /// <param name="cancellationToken">Token used to cancel input construction.</param>
    /// <returns>The named ONNX inputs and number of encoded input tokens.</returns>
    public static (List<NamedOnnxValue> Inputs, int InputTokens) CreateInputs(
        DecisionRequest request,
        int sequenceLength,
        BpeTokenizer tokenizer,
        string tokenIdsInput,
        string attentionMaskInput,
        string? tokenTypeIdsInput,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));
        ArgumentNullException.ThrowIfNull(tokenizer, nameof(tokenizer));
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenIdsInput, nameof(tokenIdsInput));
        ArgumentException.ThrowIfNullOrWhiteSpace(attentionMaskInput, nameof(attentionMaskInput));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sequenceLength, nameof(sequenceLength));

        var texts = request.Questions
            .Select(question => $"{request.CentralQuestion}\n{request.State}\n{question.Value.Instructions}")
            .ToArray();
        var ids = new long[texts.Length * sequenceLength];
        var masks = new long[ids.Length];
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

        var inputShape = new[] { texts.Length, sequenceLength };
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(tokenIdsInput, new DenseTensor<long>(ids, inputShape)),
            NamedOnnxValue.CreateFromTensor(attentionMaskInput, new DenseTensor<long>(masks, inputShape))
        };
        if (tokenTypeIdsInput is not null)
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor(
                tokenTypeIdsInput,
                new DenseTensor<long>(new long[ids.Length], inputShape)));
        }

        return (inputs, inputTokens);
    }
}

using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Decisions;
using Themis.Inference.Models;
using Themis.Inference.Onnx;

namespace Themis.Inference.Providers;

/// <summary>Implements the typed-head ONNX contract using BPE input tensors and named logits outputs.</summary>
internal sealed class TypedHeadsOnnxDecisionContractHandler : IOnnxDecisionContractHandler
{
    private readonly string _modelId;
    private readonly TypedHeadsModelContract _contract;
    private readonly BpeTokenizer _tokenizer;

    /// <summary>Creates a handler for a typed-head ONNX bundle.</summary>
    /// <param name="modelId">Bundle model identifier.</param>
    /// <param name="contract">Typed-head tensor names and dimensions.</param>
    /// <param name="tokenizer">Tokenizer loaded from the bundle.</param>
    public TypedHeadsOnnxDecisionContractHandler(
        string modelId,
        TypedHeadsModelContract contract,
        BpeTokenizer tokenizer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        _modelId = modelId;
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _tokenizer = tokenizer ?? throw new ArgumentNullException(nameof(tokenizer));
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, long> FreeDimensionOverrides { get; } =
        new Dictionary<string, long>(StringComparer.Ordinal);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        InferenceSession session,
        IOnnxInferenceSessionRunner sessionRunner,
        CancellationToken cancellationToken)
    {
        var batch = BpeOnnxInputBuilder.CreateBatch(
            request,
            _contract.SequenceLength,
            _tokenizer,
            _contract.TokenTypeIdsInput is not null,
            cancellationToken);
        var inputShape = batch.Shape;
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(
                _contract.TokenIdsInput,
                new DenseTensor<long>(batch.TokenIds, inputShape)),
            NamedOnnxValue.CreateFromTensor(
                _contract.AttentionMaskInput,
                new DenseTensor<long>(batch.AttentionMask, inputShape))
        };
        if (_contract.TokenTypeIdsInput is not null)
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor(
                _contract.TokenTypeIdsInput,
                new DenseTensor<long>(
                    batch.TokenTypeIds ?? throw new InvalidDataException("Token type IDs were not initialized."),
                    inputShape)));
        }

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        using (var results = await sessionRunner.RunAndCollectAsync(
                   session,
                   inputs,
                   cancellationToken).ConfigureAwait(false))
        {
            var choice = OnnxTensorOutputReader.ReadOutput(results, _contract.ChoiceLogitsOutput);
            var score = OnnxTensorOutputReader.ReadOutput(results, _contract.ScoreLogitsOutput);
            var noul = OnnxTensorOutputReader.ReadOutput(results, _contract.NoulLogitsOutput);
            answers = DecisionAnswerMapper.MapTypedHeads(request, choice, score, noul);
        }

        return new DecisionResponse(
            answers,
            _modelId,
            new(batch.InputTokens, request.Questions.Count));
    }
}

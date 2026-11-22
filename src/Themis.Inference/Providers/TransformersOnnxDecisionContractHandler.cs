using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.Tokenizers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Decisions;
using Themis.Inference.Models;
using Themis.Inference.Onnx;
using Themis.Inference.Tokenizers;

namespace Themis.Inference.Providers;

/// <summary>Implements the standard Transformers sequence-classification tensor contract.</summary>
internal sealed class TransformersOnnxDecisionContractHandler : IOnnxDecisionContractHandler
{
    private readonly string _modelId;
    private readonly TransformersOnnxModelContract _contract;
    private readonly BpeTokenizer _tokenizer;

    /// <summary>Creates a handler for a Transformers sequence-classification ONNX bundle.</summary>
    /// <param name="modelId">Bundle model identifier.</param>
    /// <param name="contract">Transformers tensor names and dimensions.</param>
    /// <param name="tokenizer">Tokenizer loaded from the bundle.</param>
    public TransformersOnnxDecisionContractHandler(
        string modelId,
        TransformersOnnxModelContract contract,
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
        var inputShape = new long[] { batch.Shape[0], batch.Shape[1] };
        using var tokenIds = OrtValue.CreateTensorValueFromMemory(batch.TokenIds, inputShape);
        using var attentionMask = OrtValue.CreateTensorValueFromMemory(batch.AttentionMask, inputShape);
        using var tokenTypeIds = batch.TokenTypeIds is null
            ? null
            : OrtValue.CreateTensorValueFromMemory(batch.TokenTypeIds, inputShape);
        var inputNames = new List<string>
        {
            _contract.TokenIdsInput,
            _contract.AttentionMaskInput
        };
        var inputValues = new List<OrtValue>
        {
            tokenIds,
            attentionMask
        };
        if (_contract.TokenTypeIdsInput is not null)
        {
            var tokenTypeIdsValue = tokenTypeIds
                ?? throw new InvalidDataException("Token type IDs were not initialized.");
            inputNames.Add(_contract.TokenTypeIdsInput);
            inputValues.Add(tokenTypeIdsValue);
        }

        var outputMetadata = session.OutputMetadata[_contract.LogitsOutput];
        if (!outputMetadata.IsTensor || outputMetadata.Dimensions.Length != 2)
            throw new InvalidDataException($"ONNX output '{_contract.LogitsOutput}' must be a rank-2 tensor.");
        var outputWidth = outputMetadata.Dimensions[1] > 0
            ? outputMetadata.Dimensions[1]
            : _contract.LabelCount;
        var outputShape = new long[] { batch.Shape[0], outputWidth };
        using var output = OrtValue.CreateAllocatedTensorValue(
            OrtAllocator.DefaultInstance,
            outputMetadata.ElementDataType,
            outputShape);
        await sessionRunner.RunIntoOutputValuesAsync(
            session,
            inputNames,
            inputValues,
            [_contract.LogitsOutput],
            [output],
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var logits = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            _contract.LogitsOutput,
            outputShape,
            outputMetadata.ElementDataType);
        var answers = DecisionAnswerMapper.MapSequenceClassification(request, logits);
        return new DecisionResponse(
            answers,
            _modelId,
            new(batch.InputTokens, request.Questions.Count));
    }
}

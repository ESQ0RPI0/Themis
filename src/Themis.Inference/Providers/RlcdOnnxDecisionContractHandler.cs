using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Decisions;
using Themis.Inference.Models;
using Themis.Inference.Onnx;
using Themis.Inference.Tokenizers;

namespace Themis.Inference.Providers;

/// <summary>Implements the RLCD marker-based ONNX tensor contract and typed answer mapping.</summary>
internal sealed class RlcdOnnxDecisionContractHandler : IOnnxDecisionContractHandler
{
    private readonly string _modelId;
    private readonly RlcdOnnxModelContract _contract;
    private readonly ThemisRlcdTokenizer _tokenizer;
    private readonly RlcdInputOptions _inputOptions;
    private readonly IReadOnlyDictionary<string, long> _freeDimensionOverrides;

    /// <summary>Creates a handler for one RLCD ONNX bundle.</summary>
    /// <param name="modelId">Bundle model identifier.</param>
    /// <param name="contract">RLCD tensor names and shape capabilities.</param>
    /// <param name="tokenizer">Tokenizer loaded from the bundle.</param>
    /// <param name="inputOptions">Input token-budget settings.</param>
    public RlcdOnnxDecisionContractHandler(
        string modelId,
        RlcdOnnxModelContract contract,
        ThemisRlcdTokenizer tokenizer,
        RlcdInputOptions inputOptions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        _modelId = modelId;
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _tokenizer = tokenizer ?? throw new ArgumentNullException(nameof(tokenizer));
        _inputOptions = inputOptions ?? throw new ArgumentNullException(nameof(inputOptions));
        _freeDimensionOverrides = contract.SupportsQuestionBatching
            ? new Dictionary<string, long>(StringComparer.Ordinal)
            : new Dictionary<string, long>(StringComparer.Ordinal) { ["batch_size"] = 1 };
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, long> FreeDimensionOverrides => _freeDimensionOverrides;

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
        if (request.Questions.Count == 1 || _contract.SupportsQuestionBatching)
            return await InferBatchAsync(request, session, sessionRunner, cancellationToken)
                .ConfigureAwait(false);

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        var inputTokens = 0;
        foreach (var (questionId, question) in request.Questions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var singleQuestionRequest = request with
            {
                Questions = new Dictionary<string, QuestionDefinition>(StringComparer.Ordinal)
                {
                    [questionId] = question
                }
            };
            var response = await InferBatchAsync(
                singleQuestionRequest,
                session,
                sessionRunner,
                cancellationToken).ConfigureAwait(false);
            answers.Add(questionId, response.Answers[questionId]);
            inputTokens += response.Usage.InputTokens;
        }

        return new DecisionResponse(
            answers,
            _modelId,
            new(inputTokens, request.Questions.Count));
    }

    private async Task<DecisionResponse> InferBatchAsync(
        DecisionRequest request,
        InferenceSession session,
        IOnnxInferenceSessionRunner sessionRunner,
        CancellationToken cancellationToken)
    {
        var batch = RlcdOnnxInputBuilder.CreateBatch(
            request,
            _contract,
            _tokenizer,
            _inputOptions,
            cancellationToken);
        using var tokenIds = OrtValue.CreateTensorValueFromMemory(batch.Ids, batch.InputShape);
        using var attentionMask = OrtValue.CreateTensorValueFromMemory(batch.Attention, batch.InputShape);
        using var markerPositionsValue = OrtValue.CreateTensorValueFromMemory(batch.MarkerPositions, batch.MarkerShape);
        using var markerMaskValue = OrtValue.CreateTensorValueFromMemory(batch.MarkerMask, batch.MarkerShape);
        using var questionTypes = OrtValue.CreateTensorValueFromMemory(batch.QuestionTypes, [request.Questions.Count]);
        var inputNames = new[]
        {
            _contract.TokenIdsInput,
            _contract.AttentionMaskInput,
            _contract.MarkerPositionsInput,
            _contract.MarkerMaskInput,
            _contract.QuestionTypeInput
        };
        var inputValues = new[]
        {
            tokenIds,
            attentionMask,
            markerPositionsValue,
            markerMaskValue,
            questionTypes
        };
        var outputMetadata = session.OutputMetadata[_contract.DecisionLogitsOutput];
        if (!outputMetadata.IsTensor || outputMetadata.Dimensions.Length != 2)
            throw new InvalidDataException(
                $"ONNX output '{_contract.DecisionLogitsOutput}' must be a rank-2 tensor.");
        var outputShape = new long[]
        {
            request.Questions.Count,
            outputMetadata.Dimensions[1] > 0 ? outputMetadata.Dimensions[1] : _contract.MaxOptions
        };
        using var output = OrtValue.CreateAllocatedTensorValue(
            OrtAllocator.DefaultInstance,
            outputMetadata.ElementDataType,
            outputShape);

        var actionOutputMetadata = !_contract.ActionLogitsOutput.Equals(
                                       _contract.DecisionLogitsOutput,
                                       StringComparison.Ordinal) &&
                                   session.OutputMetadata.TryGetValue(
                                       _contract.ActionLogitsOutput,
                                       out var declaredActionOutput)
            ? declaredActionOutput
            : null;
        if (actionOutputMetadata is not null &&
            (!actionOutputMetadata.IsTensor ||
             actionOutputMetadata.Dimensions.Length != 2 ||
             actionOutputMetadata.Dimensions[1] > 0 && actionOutputMetadata.Dimensions[1] != 2))
        {
            throw new InvalidDataException(
                $"ONNX action output '{_contract.ActionLogitsOutput}' must be a rank-2 tensor with two logits.");
        }

        long[]? actionOutputShape = null;
        OrtValue? actionOutputValue = null;
        if (actionOutputMetadata is { } actionMetadata)
        {
            actionOutputShape =
            [
                request.Questions.Count,
                actionMetadata.Dimensions[1] > 0 ? actionMetadata.Dimensions[1] : 2
            ];
            actionOutputValue = OrtValue.CreateAllocatedTensorValue(
                OrtAllocator.DefaultInstance,
                actionMetadata.ElementDataType,
                actionOutputShape);
        }

        using var actionOutput = actionOutputValue;
        IReadOnlyCollection<string> outputNames = actionOutput is null
            ? [_contract.DecisionLogitsOutput]
            : [_contract.DecisionLogitsOutput, _contract.ActionLogitsOutput];
        IReadOnlyCollection<OrtValue> outputValues = actionOutput is null
            ? [output]
            : [output, actionOutput];
        await sessionRunner.RunIntoOutputValuesAsync(
            session,
            inputNames,
            inputValues,
            outputNames,
            outputValues,
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var logits = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            _contract.DecisionLogitsOutput,
            outputShape,
            outputMetadata.ElementDataType);
        float[][]? actionLogits = null;
        if (actionOutput is not null)
        {
            var metadata = actionOutputMetadata
                ?? throw new InvalidDataException("ONNX action output metadata was not initialized.");
            var shape = actionOutputShape
                ?? throw new InvalidDataException("ONNX action output shape was not initialized.");
            actionLogits = OnnxTensorOutputReader.ReadOrtOutput(
                actionOutput,
                _contract.ActionLogitsOutput,
                shape,
                metadata.ElementDataType);
        }

        var answers = DecisionAnswerMapper.MapRlcd(
            request,
            logits,
            _contract.Temperature,
            _contract.TemperatureByOptions,
            actionLogits);
        return new DecisionResponse(answers, _modelId, new(batch.InputTokens, request.Questions.Count));
    }
}

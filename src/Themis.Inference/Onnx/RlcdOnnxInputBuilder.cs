using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Inference.Tokenizers;

namespace Themis.Inference.Onnx;

/// <summary>Tokenizes RLCD decision requests and prepares the model's batched tensor inputs.</summary>
internal static class RlcdOnnxInputBuilder
{
    /// <summary>Minimum tokens reserved for the question prompt after option truncation.</summary>
    private const int MinimumPromptTokenBudget = RlcdInputOptions.MinimumPromptTokenBudget;
    /// <summary>Minimum text tokens retained for each option when the combined budget is exceeded.</summary>
    private const int MinimumTokensPerOption = RlcdInputOptions.MinimumTokensPerOption;
    /// <summary>Minimum prompt tokens retained when the initial prompt budget is small.</summary>
    private const int MinimumPromptTokenCount = 8;
    /// <summary>Number of separator tokens reserved after the appended state tokens.</summary>
    private const int ReservedStateSeparatorCount = 1;
    /// <summary>Smallest option count used as the token-budget divisor.</summary>
    private const int MinimumOptionCountForBudget = 1;
    /// <summary>Smallest number of remaining tokens allowed for state text.</summary>
    private const int MinimumRemainingStateTokenCount = 0;
    /// <summary>Attention-mask value marking a token as present rather than padding.</summary>
    private const long AttendedTokenMaskValue = 1;
    /// <summary>Model-encoded question type value for choice questions.</summary>
    private const long ChoiceQuestionTypeId = 0;
    /// <summary>Model-encoded question type value for score questions.</summary>
    private const long ScoreQuestionTypeId = 1;
    /// <summary>Model-encoded question type value for noul questions.</summary>
    private const long NoulQuestionTypeId = 2;

    /// <summary>Builds padded input tensors and option-marker metadata for an RLCD request.</summary>
    /// <param name="request">Decision request to encode.</param>
    /// <param name="contract">RLCD model input contract.</param>
    /// <param name="tokenizer">RLCD tokenizer loaded from the model bundle.</param>
    /// <param name="inputOptions">Configurable token limits for prompt and option text.</param>
    /// <param name="cancellationToken">Token used to cancel batch construction.</param>
    /// <returns>Encoded model inputs and request token count.</returns>
    public static RlcdOnnxInputBatch CreateBatch(
        DecisionRequest request,
        RlcdOnnxModelContract contract,
        ThemisRlcdTokenizer tokenizer,
        RlcdInputOptions inputOptions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));
        ArgumentNullException.ThrowIfNull(contract, nameof(contract));
        ArgumentNullException.ThrowIfNull(tokenizer, nameof(tokenizer));
        ArgumentNullException.ThrowIfNull(inputOptions, nameof(inputOptions));
        inputOptions.ValidateForSequenceLength(contract.SequenceLength);

        var state = DecisionRequestStateProjection.ToModelInputJson(request);
        var rows = request.Questions
            .Select(question => BuildRow(
                request.CentralQuestion,
                state,
                question.Value,
                contract,
                tokenizer,
                inputOptions))
            .ToArray();
        var inputTokens = rows.Sum(row => row.Attention.Count(value => value != 0));
        var markerCount = rows.Max(row => row.MarkerPositions.Count);
        if (markerCount > contract.MaxOptions)
            throw new InvalidDataException($"The request contains {markerCount} options; the bundle supports {contract.MaxOptions}.");
        var markerWidth = contract.MaxOptions;

        var ids = new long[rows.Length * contract.SequenceLength];
        var attention = new long[ids.Length];
        var markerPositions = new long[rows.Length * markerWidth];
        var markerMask = new bool[markerPositions.Length];
        var qtypes = new long[rows.Length];
        for (var row = 0; row < rows.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Copy(rows[row].Ids, 0, ids, row * contract.SequenceLength, contract.SequenceLength);
            Array.Copy(rows[row].Attention, 0, attention, row * contract.SequenceLength, contract.SequenceLength);
            for (var marker = 0; marker < rows[row].MarkerPositions.Count; marker++)
            {
                markerPositions[row * markerWidth + marker] = rows[row].MarkerPositions[marker];
                markerMask[row * markerWidth + marker] = true;
            }
            qtypes[row] = rows[row].QuestionType;
        }

        return new RlcdOnnxInputBatch(
            ids,
            attention,
            markerPositions,
            markerMask,
            qtypes,
            [rows.Length, contract.SequenceLength],
            [rows.Length, markerWidth],
            inputTokens);
    }

    private static RlcdRow BuildRow(
        string centralQuestion,
        string state,
        QuestionDefinition question,
        RlcdOnnxModelContract contract,
        ThemisRlcdTokenizer tokenizer,
        RlcdInputOptions inputOptions)
    {
        var options = RenderOptions(question);
        var head = tokenizer.EncodeToIds(
            $"{centralQuestion}\n{question.Type.ToString().ToLowerInvariant()} question: {question.Instructions.Replace("[MASK]", " ")}");
        var optionTokens = options
            .Select(option => new[] { tokenizer.MaskTokenId }
                .Concat(tokenizer.EncodeToIds($" {option.Replace("[MASK]", " ")}").Take(inputOptions.MaximumTokensPerOption))
                .ToArray())
            .ToArray();
        var budget = inputOptions.PromptAndOptionsTokenBudget - optionTokens.Sum(option => option.Length);
        if (budget < MinimumPromptTokenBudget)
        {
            var tokensPerOption = Math.Max(
                MinimumTokensPerOption,
                (inputOptions.PromptAndOptionsTokenBudget - MinimumPromptTokenBudget) /
                Math.Max(MinimumOptionCountForBudget, optionTokens.Length));
            optionTokens = optionTokens.Select(option => option.Take(tokensPerOption).ToArray()).ToArray();
            budget = inputOptions.PromptAndOptionsTokenBudget - optionTokens.Sum(option => option.Length);
        }

        var ids = new List<int> { tokenizer.ClsTokenId };
        ids.AddRange(head.Take(Math.Max(MinimumPromptTokenCount, budget)));
        ids.Add(tokenizer.SepTokenId);
        var markers = new List<int>(optionTokens.Length);
        foreach (var option in optionTokens)
        {
            markers.Add(ids.Count);
            ids.AddRange(option);
        }
        ids.Add(tokenizer.SepTokenId);
        var stateTokens = tokenizer.EncodeToIds(state);
        var room = Math.Max(
            MinimumRemainingStateTokenCount,
            contract.SequenceLength - ids.Count - ReservedStateSeparatorCount);
        ids.AddRange(stateTokens.Take(room));
        ids.Add(tokenizer.SepTokenId);
        ids = ids.Take(contract.SequenceLength).ToList();
        var padded = Enumerable.Repeat(tokenizer.PadTokenId, contract.SequenceLength).ToArray();
        var attention = new long[contract.SequenceLength];
        for (var index = 0; index < ids.Count; index++)
        {
            padded[index] = ids[index];
            attention[index] = AttendedTokenMaskValue;
        }
        return new RlcdRow(
            padded.Select(value => (long)value).ToArray(),
            attention,
            markers.Where(marker => marker < contract.SequenceLength).ToArray(),
            question.Type switch
            {
                QuestionType.Choice => ChoiceQuestionTypeId,
                QuestionType.Score => ScoreQuestionTypeId,
                QuestionType.Noul => NoulQuestionTypeId,
                _ => throw new InvalidDataException($"Unsupported RLCD question type '{question.Type}'.")
            });
    }

    private static string[] RenderOptions(QuestionDefinition question) =>
        question.Type switch
        {
            QuestionType.Choice => question.Criteria.EnumerateObject()
                .Select(property => property.Value.ValueKind is JsonValueKind.Null
                    ? property.Name
                    : $"{property.Name}: {property.Value.GetRawText()}")
                .ToArray(),
            QuestionType.Score => question.Criteria.EnumerateArray()
                .Select((value, index) => $"level {index}: {value.GetRawText()}")
                .ToArray(),
            QuestionType.Noul =>
            [
                "false: no, the statement does not hold",
                "true: yes, the statement holds"
            ],
            _ => throw new InvalidDataException($"Unsupported RLCD question type '{question.Type}'.")
        };

    private sealed record RlcdRow(
        long[] Ids,
        long[] Attention,
        IReadOnlyList<int> MarkerPositions,
        long QuestionType);
}

using System.Text;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference.Providers.Examples;

/// <summary>Builds Von option-marker inputs and applies its calibrated typed-answer mapping.</summary>
internal sealed class VonOnnxDecisionContractHandlerExample : IOnnxDecisionContractHandler
{
    private const string LogitsOutputName = "logits";
    private readonly string _modelId;
    private readonly BpeTokenizer _tokenizer;
    private readonly int _maximumLength;
    private readonly long _classTokenId;
    private readonly long _separatorTokenId;
    private readonly long _maskTokenId;
    private readonly double _calibrationBias;
    private readonly double _calibrationEntropy;
    private readonly double _calibrationLogTokens;
    private readonly double _calibrationOptionCount;
    private readonly double _minimumTemperature;
    private readonly double _maximumTemperature;

    /// <summary>Loads Von tokenizer and calibration metadata from the resolved bundle.</summary>
    /// <param name="context">Resolved artifact and manifest context.</param>
    public VonOnnxDecisionContractHandlerExample(OnnxDecisionContractContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _modelId = context.Manifest.ModelId;
        var modelDirectory = Path.GetDirectoryName(context.ModelPath)
            ?? throw new InvalidDataException("Von ONNX model path has no parent directory.");
        var configuration = LoadConfiguration(Path.Combine(modelDirectory, "von_config.json"));
        _maximumLength = configuration.MaximumLength;
        _classTokenId = configuration.ClassTokenId;
        _separatorTokenId = configuration.SeparatorTokenId;
        _maskTokenId = configuration.MaskTokenId;
        _calibrationBias = configuration.CalibrationBias;
        _calibrationEntropy = configuration.CalibrationEntropy;
        _calibrationLogTokens = configuration.CalibrationLogTokens;
        _calibrationOptionCount = configuration.CalibrationOptionCount;
        _minimumTemperature = configuration.MinimumTemperature;
        _maximumTemperature = configuration.MaximumTemperature;
        _tokenizer = LoadTokenizer(
            context.TokenizerPath
            ?? throw new InvalidDataException("Von bundle must declare tokenizerFile."));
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
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(sessionRunner);
        EnsureSessionContract(session);

        var stateText = DecisionRequestStateProjection.ToModelInputJson(request);
        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        var inputTokens = 0;
        foreach (var (questionId, question) in request.Questions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (question.Type is not QuestionType.Choice and not QuestionType.Score)
                throw new NotSupportedException("This Von contract supports choice and score questions only.");
            var input = CreateInput(
                CreateInstructions(request.CentralQuestion, question.Instructions),
                stateText,
                question.Criteria,
                cancellationToken);
            var logits = await RunAsync(
                session,
                sessionRunner,
                input,
                cancellationToken).ConfigureAwait(false);
            var probabilities = CreateProbabilities(logits, input.OptionNames, input.TextTokenCount);
            answers.Add(
                questionId,
                question.Type is QuestionType.Choice
                    ? CreateChoiceAnswer(probabilities)
                    : CreateScoreAnswer(probabilities));
            inputTokens = checked(inputTokens + input.InputIds.Length);
        }

        return new DecisionResponse(
            answers,
            _modelId,
            new DecisionUsage(inputTokens, request.Questions.Count, 0));
    }

    private (
        long[] InputIds,
        long[] OptionIds,
        long[] PositionIds,
        long[] MarkerPositions,
        string[] OptionNames,
        int TextTokenCount) CreateInput(
        string instructions,
        string text,
        JsonElement criteria,
        CancellationToken cancellationToken)
    {
        var options = CreateOptions(criteria);
        var textTokenIds = Encode(text, cancellationToken);
        var prefixText = $"{instructions} {text}".Trim();
        var prefixTokens = Encode(prefixText, cancellationToken);
        var inputIds = new List<long> { _classTokenId };
        inputIds.AddRange(prefixTokens.Select(static token => (long)token));
        inputIds.Add(_separatorTokenId);
        var prefixLength = inputIds.Count;
        var optionIds = Enumerable.Repeat(-1L, inputIds.Count).ToList();
        var positionIds = Enumerable.Range(0, inputIds.Count).Select(static index => (long)index).ToList();
        var markerPositions = new long[options.Count];

        for (var optionIndex = 0; optionIndex < options.Count; optionIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            markerPositions[optionIndex] = inputIds.Count;
            inputIds.Add(_maskTokenId);
            optionIds.Add(optionIndex);
            positionIds.Add(prefixLength);
            var optionTokens = Encode($" {options[optionIndex].Description}", cancellationToken);
            for (var tokenIndex = 0; tokenIndex < optionTokens.Count; tokenIndex++)
            {
                inputIds.Add(optionTokens[tokenIndex]);
                optionIds.Add(optionIndex);
                positionIds.Add(checked(prefixLength + tokenIndex + 1));
            }
        }

        inputIds.Add(_separatorTokenId);
        optionIds.Add(-1);
        positionIds.Add(positionIds.Count);
        if (inputIds.Count > _maximumLength)
            throw new InvalidDataException(
                $"Von input has {inputIds.Count} tokens; the configured maximum is {_maximumLength}.");

        return (
            inputIds.ToArray(),
            optionIds.ToArray(),
            positionIds.ToArray(),
            markerPositions,
            options.Select(static option => option.Name).ToArray(),
            textTokenIds.Count);
    }

    private async Task<float[]> RunAsync(
        InferenceSession session,
        IOnnxInferenceSessionRunner sessionRunner,
        (
            long[] InputIds,
            long[] OptionIds,
            long[] PositionIds,
            long[] MarkerPositions,
            string[] OptionNames,
            int TextTokenCount) input,
        CancellationToken cancellationToken)
    {
        NamedOnnxValue[] inputs =
        [
            NamedOnnxValue.CreateFromTensor(
                "input_ids",
                new DenseTensor<long>(input.InputIds, [1, input.InputIds.Length])),
            NamedOnnxValue.CreateFromTensor(
                "option_id",
                new DenseTensor<long>(input.OptionIds, [1, input.OptionIds.Length])),
            NamedOnnxValue.CreateFromTensor(
                "position_ids",
                new DenseTensor<long>(input.PositionIds, [1, input.PositionIds.Length])),
            NamedOnnxValue.CreateFromTensor(
                "marker_pos",
                new DenseTensor<long>(input.MarkerPositions, [1, input.MarkerPositions.Length]))
        ];
        using var results = await sessionRunner.RunAndCollectAsync(
            session,
            inputs,
            cancellationToken).ConfigureAwait(false);
        var output = results.FirstOrDefault(value =>
            value.Name.Equals(LogitsOutputName, StringComparison.Ordinal))
            ?? throw new InvalidDataException($"Von model omitted output '{LogitsOutputName}'.");
        var logits = output.AsTensor<float>().ToArray();
        if (logits.Length != input.OptionNames.Length || logits.Any(static value => !float.IsFinite(value)))
            throw new InvalidDataException("Von model returned invalid option logits.");
        return logits;
    }

    private Dictionary<string, double> CreateProbabilities(
        float[] logits,
        string[] optionNames,
        int textTokenCount)
    {
        var rawProbabilities = Softmax(logits);
        var entropy = -rawProbabilities.Sum(static probability =>
            probability > 0 ? probability * Math.Log(probability) : 0);
        var normalizedEntropy = optionNames.Length > 1
            ? entropy / Math.Log(optionNames.Length)
            : 0;
        var effectiveTemperature = Math.Clamp(
            _calibrationBias +
            _calibrationEntropy * normalizedEntropy +
            _calibrationLogTokens * Math.Log10(Math.Max(1, textTokenCount)) / 4 +
            _calibrationOptionCount * optionNames.Length / 8,
            _minimumTemperature,
            _maximumTemperature);
        var calibrated = Softmax(logits.Select(value => (float)(value / effectiveTemperature)).ToArray());
        return calibrated
            .Select((probability, index) => (Name: optionNames[index], Probability: probability))
            .ToDictionary(static item => item.Name, static item => item.Probability, StringComparer.Ordinal);
    }

    private static ChoiceAnswer CreateChoiceAnswer(IReadOnlyDictionary<string, double> probabilities)
    {
        var selected = probabilities.MaxBy(static pair => pair.Value).Key;
        return new ChoiceAnswer(selected, probabilities, probabilities[selected]);
    }

    private static ScoreAnswer CreateScoreAnswer(IReadOnlyDictionary<string, double> probabilities)
    {
        var labels = probabilities.Keys.ToArray();
        var selected = probabilities.MaxBy(static pair => pair.Value).Key;
        var score = Array.IndexOf(labels, selected);
        var expectedScore = 0d;
        for (var index = 0; index < labels.Length; index++)
            expectedScore += index * probabilities[labels[index]];
        return new ScoreAnswer(score, expectedScore, probabilities, labels, probabilities[selected]);
    }

    private static List<(string Name, string Description)> CreateOptions(JsonElement criteria)
    {
        var options = criteria.ValueKind switch
        {
            JsonValueKind.Object => criteria.EnumerateObject()
                .Select(static property => (Name: property.Name, Description: GetText(property.Value)))
                .ToList(),
            JsonValueKind.Array => criteria.EnumerateArray()
                .Select(static item => (Name: GetText(item), Description: GetText(item)))
                .ToList(),
            _ => throw new InvalidDataException("Von choice and score questions require object or array criteria.")
        };
        if (options.Count < 2 ||
            options.Any(static option => string.IsNullOrWhiteSpace(option.Name)) ||
            options.Select(static option => option.Name).Distinct(StringComparer.Ordinal).Count() != options.Count)
        {
            throw new InvalidDataException("Von criteria must contain at least two unique, non-empty option labels.");
        }

        return options;
    }

    private static string CreateInstructions(string centralQuestion, string questionInstructions) =>
        centralQuestion.Equals(questionInstructions, StringComparison.Ordinal)
            ? questionInstructions
            : $"{centralQuestion} {questionInstructions}";

    private static BpeTokenizer LoadTokenizer(string tokenizerPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(tokenizerPath));
        var model = document.RootElement.GetProperty("model");
        var vocabulary = Encoding.UTF8.GetBytes(model.GetProperty("vocab").GetRawText());
        var merges = Encoding.UTF8.GetBytes(string.Join(
            Environment.NewLine,
            model.GetProperty("merges").EnumerateArray().Select(merge => merge.ValueKind switch
            {
                JsonValueKind.String => merge.GetString()
                    ?? throw new InvalidDataException("Von tokenizer merge entry is missing text."),
                JsonValueKind.Array when merge.GetArrayLength() == 2 =>
                    $"{GetMergePart(merge[0])} {GetMergePart(merge[1])}",
                _ => throw new InvalidDataException("Von tokenizer merges must be strings or two-item arrays.")
            })));
        using var vocabularyStream = new MemoryStream(vocabulary);
        using var mergesStream = new MemoryStream(merges);
        return BpeTokenizer.Create(vocabularyStream, mergesStream);
    }

    private static (
        int MaximumLength,
        long ClassTokenId,
        long SeparatorTokenId,
        long MaskTokenId,
        double CalibrationBias,
        double CalibrationEntropy,
        double CalibrationLogTokens,
        double CalibrationOptionCount,
        double MinimumTemperature,
        double MaximumTemperature) LoadConfiguration(string configurationPath)
    {
        if (!File.Exists(configurationPath))
            throw new InvalidDataException("Von test bundle must contain von_config.json.");

        using var document = JsonDocument.Parse(File.ReadAllText(configurationPath));
        var config = document.RootElement;
        var specialTokens = config.GetProperty("special_tokens");
        var calibrationMap = config.GetProperty("calibration_map");
        return (
            config.GetProperty("max_len").GetInt32(),
            specialTokens.GetProperty("cls_token_id").GetInt64(),
            specialTokens.GetProperty("sep_token_id").GetInt64(),
            specialTokens.GetProperty("mask_token_id").GetInt64(),
            calibrationMap.GetProperty("bias").GetDouble(),
            calibrationMap.GetProperty("entropy").GetDouble(),
            calibrationMap.GetProperty("log_tokens").GetDouble(),
            calibrationMap.GetProperty("n_options").GetDouble(),
            calibrationMap.GetProperty("lo").GetDouble(),
            calibrationMap.GetProperty("hi").GetDouble());
    }

    private static void EnsureSessionContract(InferenceSession session)
    {
        foreach (var inputName in new[] { "input_ids", "option_id", "position_ids", "marker_pos" })
        {
            if (!session.InputMetadata.ContainsKey(inputName))
                throw new InvalidDataException($"Von model is missing input '{inputName}'.");
        }
        if (!session.OutputMetadata.ContainsKey(LogitsOutputName))
            throw new InvalidDataException($"Von model is missing output '{LogitsOutputName}'.");
    }

    private List<int> Encode(string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _tokenizer.EncodeToIds(text, false, false).ToList();
    }

    private static string GetText(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Null => string.Empty,
            _ => value.GetRawText()
        };

    private static string GetMergePart(JsonElement value) =>
        value.GetString()
        ?? throw new InvalidDataException("Von tokenizer merge token is missing.");

    private static double[] Softmax(float[] logits)
    {
        var maximum = logits.Max();
        var exponentials = logits.Select(value => Math.Exp(value - maximum)).ToArray();
        var total = exponentials.Sum();
        if (!double.IsFinite(total) || total <= 0)
            throw new InvalidDataException("Von logits could not be normalized into probabilities.");
        return exponentials.Select(value => value / total).ToArray();
    }
}

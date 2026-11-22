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

/// <summary>Builds Vela render31 inputs and maps its logits to supported Themis answers.</summary>
internal sealed class VelaRender31OnnxDecisionContractHandlerExample : IOnnxDecisionContractHandler
{
    private const string LogitsOutputName = "logits";
    private readonly string _modelId;
    private readonly BpeTokenizer _tokenizer;
    private readonly long _bosTokenId;
    private readonly long _eosTokenId;
    private readonly IReadOnlyDictionary<string, long> _markers;

    /// <summary>Loads Vela tokenizer and marker metadata from the resolved bundle.</summary>
    /// <param name="context">Resolved artifact and manifest context.</param>
    public VelaRender31OnnxDecisionContractHandlerExample(OnnxDecisionContractContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _modelId = context.Manifest.ModelId;
        var modelDirectory = Path.GetDirectoryName(context.ModelPath)
            ?? throw new InvalidDataException("Vela ONNX model path has no parent directory.");
        var configuration = LoadConfiguration(Path.Combine(modelDirectory, "config.json"));
        _bosTokenId = configuration.BosTokenId;
        _eosTokenId = configuration.EosTokenId;
        _markers = configuration.Markers;
        _tokenizer = LoadTokenizer(
            context.TokenizerPath
            ?? throw new InvalidDataException("Vela bundle must declare tokenizerFile."));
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
        ValidateSession(session);

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        var inputTokens = 0;
        foreach (var (questionId, question) in request.Questions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = CreateInput(request, question, cancellationToken);
            var logits = await RunAsync(
                session,
                sessionRunner,
                input.NamedInputs,
                cancellationToken).ConfigureAwait(false);
            answers.Add(questionId, MapOutput(question, input.OptionNames, logits));
            inputTokens = checked(inputTokens + input.InputTokenCount);
        }

        return new DecisionResponse(
            answers,
            _modelId,
            new DecisionUsage(inputTokens, request.Questions.Count, 0));
    }

    private static void ValidateSession(InferenceSession session)
    {
        foreach (var inputName in new[] { "input_ids", "opt_pos", "pool" })
        {
            if (!session.InputMetadata.ContainsKey(inputName))
                throw new InvalidDataException($"Vela model is missing input '{inputName}'.");
        }
        if (!session.OutputMetadata.ContainsKey(LogitsOutputName))
            throw new InvalidDataException($"Vela model is missing output '{LogitsOutputName}'.");
    }

    private (NamedOnnxValue[] NamedInputs, string[] OptionNames, int InputTokenCount) CreateInput(
        DecisionRequest request,
        QuestionDefinition question,
        CancellationToken cancellationToken)
    {
        var stateText = CreateStateText(request);
        var instructions = CreateInstructions(request.CentralQuestion, question.Instructions);
        var options = CreateOptions(question.Type, question.Criteria);
        var inputIds = new List<long> { _bosTokenId, _markers["[Q]"] };
        inputIds.AddRange(Encode(instructions, cancellationToken).Select(static token => (long)token));

        var optionPositions = new long[options.Count];
        for (var index = 0; index < options.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var option = options[index];
            optionPositions[index] = inputIds.Count;
            inputIds.Add(_markers["[O]"]);
            inputIds.AddRange(Encode(
                string.IsNullOrEmpty(option.Description)
                    ? option.Name
                    : $"{option.Name}: {option.Description}",
                cancellationToken).Select(static token => (long)token));
        }

        inputIds.Add(_markers["[SEP_SCHEMA]"]);
        var poolStart = inputIds.Count;
        inputIds.Add(_markers["[SEG_user]"]);
        inputIds.AddRange(Encode(stateText, cancellationToken).Select(static token => (long)token));
        var poolEnd = inputIds.Count;
        inputIds.Add(_eosTokenId);

        long[] pool = [poolStart, poolEnd];
        int[] poolShape = [pool.Length];
        NamedOnnxValue[] namedInputs =
        [
            NamedOnnxValue.CreateFromTensor(
                "input_ids",
                new DenseTensor<long>(inputIds.ToArray(), [1, inputIds.Count])),
            NamedOnnxValue.CreateFromTensor(
                "opt_pos",
                new DenseTensor<long>(optionPositions, [optionPositions.Length])),
            NamedOnnxValue.CreateFromTensor(
                "pool",
                new DenseTensor<long>(pool, poolShape))
        ];
        return (
            namedInputs,
            options.Select(static option => option.Name).ToArray(),
            inputIds.Count);
    }

    private static DecisionAnswer MapOutput(
        QuestionDefinition question,
        IReadOnlyList<string> optionNames,
        float[] logits)
    {
        if (logits.Length != optionNames.Count || logits.Any(static value => !float.IsFinite(value)))
            throw new InvalidDataException("Vela model returned invalid option logits.");

        var maximum = logits.Max();
        var exponentials = logits.Select(value => Math.Exp(value - maximum)).ToArray();
        var total = exponentials.Sum();
        if (!double.IsFinite(total) || total <= 0)
            throw new InvalidDataException("Vela logits could not be normalized into probabilities.");

        var probabilities = exponentials
            .Select((value, index) => (Name: optionNames[index], Probability: value / total))
            .ToDictionary(static item => item.Name, static item => item.Probability, StringComparer.Ordinal);
        if (question.Type is QuestionType.Noul)
        {
            var probability = probabilities["yes"];
            return new NoulAnswer(probability, probability, Math.Max(probability, 1 - probability));
        }

        var selected = probabilities.MaxBy(static pair => pair.Value).Key;
        return new ChoiceAnswer(selected, probabilities, probabilities[selected]);
    }

    private static async Task<float[]> RunAsync(
        InferenceSession session,
        IOnnxInferenceSessionRunner sessionRunner,
        IReadOnlyCollection<NamedOnnxValue> inputs,
        CancellationToken cancellationToken)
    {
        using var results = await sessionRunner.RunAndCollectAsync(
            session,
            inputs,
            cancellationToken).ConfigureAwait(false);
        var output = results.FirstOrDefault(result =>
            result.Name.Equals(LogitsOutputName, StringComparison.Ordinal))
            ?? throw new InvalidDataException($"ONNX model omitted output '{LogitsOutputName}'.");
        return output.AsTensor<float>().ToArray();
    }

    private static (
        long BosTokenId,
        long EosTokenId,
        IReadOnlyDictionary<string, long> Markers) LoadConfiguration(string configurationPath)
    {
        if (!File.Exists(configurationPath))
            throw new InvalidDataException("Vela test bundle must contain config.json.");

        using var document = JsonDocument.Parse(File.ReadAllText(configurationPath));
        var markersElement = document.RootElement.GetProperty("markers");
        var markers = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["[Q]"] = markersElement.GetProperty("[Q]").GetInt64(),
            ["[O]"] = markersElement.GetProperty("[O]").GetInt64(),
            ["[SEP_SCHEMA]"] = markersElement.GetProperty("[SEP_SCHEMA]").GetInt64(),
            ["[SEG_user]"] = markersElement.GetProperty("[SEG_user]").GetInt64()
        };
        return (
            document.RootElement.GetProperty("bos_token_id").GetInt64(),
            document.RootElement.GetProperty("eos_token_id").GetInt64(),
            markers);
    }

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
                    ?? throw new InvalidDataException("Vela tokenizer merge entry is missing text."),
                JsonValueKind.Array when merge.GetArrayLength() == 2 =>
                    $"{GetMergePart(merge[0])} {GetMergePart(merge[1])}",
                _ => throw new InvalidDataException("Vela tokenizer merges must be strings or two-item arrays.")
            })));
        using var vocabularyStream = new MemoryStream(vocabulary);
        using var mergesStream = new MemoryStream(merges);
        return BpeTokenizer.Create(vocabularyStream, mergesStream);
    }

    private List<int> Encode(string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _tokenizer.EncodeToIds(text, false, false).ToList();
    }

    private static List<(string Name, string Description)> CreateOptions(
        QuestionType questionType,
        JsonElement criteria)
    {
        var options = questionType switch
        {
            QuestionType.Choice => criteria.ValueKind switch
            {
                JsonValueKind.Object => criteria.EnumerateObject()
                    .Select(static property => (Name: property.Name, Description: GetText(property.Value)))
                    .ToList(),
                JsonValueKind.Array => criteria.EnumerateArray()
                    .Select(static item => (Name: GetLabel(item), Description: string.Empty))
                    .ToList(),
                _ => throw new InvalidDataException("Vela choice questions require object or array criteria.")
            },
            QuestionType.Noul => CreateNoulOptions(criteria),
            QuestionType.Score => throw new NotSupportedException(
                "The Vela ONNX model supports choice and noul questions, but not score questions."),
            _ => throw new NotSupportedException($"Vela does not support question type '{questionType}'.")
        };
        if (options.Count < 2)
            throw new InvalidDataException("Vela decision questions require at least two options.");
        if (options.Any(static option => string.IsNullOrWhiteSpace(option.Name)) ||
            options.Select(static option => option.Name).Distinct(StringComparer.Ordinal).Count() != options.Count)
        {
            throw new InvalidDataException("Vela option labels must be non-empty and unique.");
        }

        return options;
    }

    private static List<(string Name, string Description)> CreateNoulOptions(JsonElement criteria)
    {
        var falseDescription = string.Empty;
        var trueDescription = string.Empty;
        if (criteria.ValueKind is JsonValueKind.Object)
        {
            foreach (var property in criteria.EnumerateObject())
            {
                if (property.NameEquals("false"))
                    falseDescription = GetText(property.Value);
                else if (property.NameEquals("true"))
                    trueDescription = GetText(property.Value);
                else
                    throw new InvalidDataException(
                        $"Vela noul criteria property '{property.Name}' must be 'false' or 'true'.");
            }
        }
        else if (criteria.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null)
        {
            throw new InvalidDataException("Vela noul criteria must be an object or null.");
        }

        return [("no", falseDescription), ("yes", trueDescription)];
    }

    private static string CreateInstructions(string centralQuestion, string questionInstructions) =>
        centralQuestion.Equals(questionInstructions, StringComparison.Ordinal)
            ? questionInstructions
            : $"{centralQuestion}{Environment.NewLine}{questionInstructions}";

    private static string CreateStateText(DecisionRequest request)
    {
        if (request.State.ValueKind is JsonValueKind.Undefined)
            throw new InvalidDataException("Vela requires a defined decision request state.");
        var hasExtras = request.Extras is { ValueKind: JsonValueKind.Object } extras &&
                        extras.EnumerateObject().Any();
        if (request.State.ValueKind is JsonValueKind.String && !hasExtras)
        {
            return request.State.GetString()
                ?? throw new InvalidDataException("Vela decision request state string is missing.");
        }
        if (request.State.ValueKind is JsonValueKind.Null && !hasExtras)
            return string.Empty;

        var projection = DecisionRequestStateProjection.ToModelInputJson(request);
        using var document = JsonDocument.Parse(projection);
        return JsonWrapper.ForDefaults(JsonSerializerDefaults.Web).Serialize(document.RootElement);
    }

    private static string GetText(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()
                ?? throw new InvalidDataException("Vela string criteria value is missing."),
            JsonValueKind.Null => string.Empty,
            _ => value.GetRawText()
        };

    private static string GetLabel(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()
                ?? throw new InvalidDataException("Vela string option label is missing."),
            JsonValueKind.Null => "null",
            _ => value.GetRawText()
        };

    private static string GetMergePart(JsonElement value) =>
        value.GetString()
        ?? throw new InvalidDataException("Vela tokenizer merge token is missing.");
}

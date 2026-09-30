using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using System.Diagnostics;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;
using Rldc.Inference.Onnx;

namespace Rldc.Inference;

/// <summary>Runs typed decisions against a validated ONNX model bundle.</summary>
public sealed class OnnxDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private readonly InferenceArtifactBundle _bundle;
    private readonly InferenceSession _session;
    private readonly BpeTokenizer _tokenizer;
    private readonly LayaTokenizer? _layaTokenizer;
    private bool _disposed;

    /// <summary>Loads an ONNX model and tokenizer from a validated bundle.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    public OnnxDecisionInferenceProvider(InferenceArtifactBundle bundle)
    {
        _bundle = bundle ?? throw new ArgumentNullException(nameof(bundle));
        if (!_bundle.Manifest.Runtime.Equals("onnx", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("OnnxDecisionInferenceProvider requires an onnx manifest runtime.");

        try
        {
            _session = new InferenceSession(_bundle.GetArtifactPath(_bundle.Manifest.OnnxModelFile!));
            _tokenizer = BpeTokenizerLoader.Load(_bundle.GetArtifactPath(_bundle.Manifest.TokenizerFile));
            _layaTokenizer = _bundle.Manifest.ContractType.Equals("laya-v1", StringComparison.OrdinalIgnoreCase)
                ? LayaTokenizer.Load(_bundle.GetArtifactPath(_bundle.Manifest.TokenizerFile))
                : null;
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            _bundle.Dispose();
            if (exception is NotSupportedException)
                throw;
            throw new InvalidDataException(
                $"ONNX model bundle '{_bundle.RootPath}' could not be loaded.",
                exception);
        }
    }

    /// <summary>Runs ONNX inference and maps typed logits to decision answers.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Model identifier requested by the router.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The typed decision response produced by the ONNX model.</returns>
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();
        if (!model.Equals(_bundle.Manifest.ModelId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Model '{model}' does not match bundle modelId '{_bundle.Manifest.ModelId}'.");

        var stopwatch = Stopwatch.StartNew();
        if (_bundle.Manifest.ContractType.Equals("laya-v1", StringComparison.OrdinalIgnoreCase))
            return WithLatency(await InferLayaAsync(request, cancellationToken), stopwatch);

        if (_bundle.Manifest.ContractType.Equals("transformers-sequence-classification-v1", StringComparison.OrdinalIgnoreCase))
            return WithLatency(await InferTransformersAsync(request, cancellationToken), stopwatch);

        var contract = _bundle.Manifest.TypedHeadsModelContract
            ?? throw new InvalidDataException("Typed-head ONNX manifests require typedHeadsModelContract.");
        var texts = request.Questions
            .Select(question => $"{request.CentralQuestion}\n{request.State}\n{question.Value.Instructions}")
            .ToArray();

        var sequenceLength = contract.SequenceLength;
        var ids = new long[texts.Length * sequenceLength];
        var masks = new long[ids.Length];
        var inputTokens = 0;
        for (var row = 0; row < texts.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tokens = _tokenizer.EncodeToIds(texts[row], false, false).Take(sequenceLength).ToArray();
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
            NamedOnnxValue.CreateFromTensor(contract.TokenIdsInput, new DenseTensor<long>(ids, inputShape)),
            NamedOnnxValue.CreateFromTensor(contract.AttentionMaskInput, new DenseTensor<long>(masks, inputShape))
        };

        if (contract.TokenTypeIdsInput is not null)
            inputs.Add(NamedOnnxValue.CreateFromTensor(
                contract.TokenTypeIdsInput,
                new DenseTensor<long>(new long[ids.Length], inputShape)));

        using var results = _session.Run(inputs);
        var choice = ReadOutput(results, contract.ChoiceLogitsOutput);
        var score = ReadOutput(results, contract.ScoreLogitsOutput);
        var noul = ReadOutput(results, contract.NoulLogitsOutput);
        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, question) in request.Questions)
        {
            var row = answers.Count;
            answers[questionId] = question.Type switch
            {
                QuestionType.Choice => CreateChoice(question, choice, row),
                QuestionType.Score => CreateScore(question, score, row),
                QuestionType.Noul => CreateNoul(noul, row),
                _ => throw new InvalidDataException($"Question '{questionId}' has unsupported type '{question.Type}'.")
            };
        }

        return WithLatency(new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(inputTokens, request.Questions.Count)), stopwatch);
    }

    private static DecisionResponse WithLatency(DecisionResponse response, Stopwatch stopwatch)
    {
        stopwatch.Stop();
        return response with
        {
            Usage = response.Usage with { LatencyMilliseconds = stopwatch.Elapsed.TotalMilliseconds }
        };
    }

    private Task<DecisionResponse> InferTransformersAsync(
        DecisionRequest request,
        CancellationToken cancellationToken)
    {
        var contract = _bundle.Manifest.TransformersModelContract
            ?? throw new InvalidDataException("Transformers ONNX manifests require transformersModelContract.");
        var texts = request.Questions
            .Select(question => $"{request.CentralQuestion}\n{request.State}\n{question.Value.Instructions}")
            .ToArray();
        var ids = new long[texts.Length * contract.SequenceLength];
        var masks = new long[ids.Length];
        var inputTokens = 0;
        for (var row = 0; row < texts.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tokens = _tokenizer.EncodeToIds(texts[row], false, false)
                .Take(contract.SequenceLength)
                .ToArray();
            inputTokens += tokens.Length;
            for (var column = 0; column < tokens.Length; column++)
            {
                ids[row * contract.SequenceLength + column] = tokens[column];
                masks[row * contract.SequenceLength + column] = 1;
            }
        }

        var inputShape = new[] { texts.Length, contract.SequenceLength };
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(contract.TokenIdsInput, new DenseTensor<long>(ids, inputShape)),
            NamedOnnxValue.CreateFromTensor(contract.AttentionMaskInput, new DenseTensor<long>(masks, inputShape))
        };
        if (contract.TokenTypeIdsInput is not null)
            inputs.Add(NamedOnnxValue.CreateFromTensor(
                contract.TokenTypeIdsInput,
                new DenseTensor<long>(new long[ids.Length], inputShape)));

        using var results = _session.Run(inputs);
        var logits = ReadOutput(results, contract.LogitsOutput);
        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, question) in request.Questions)
        {
            var row = answers.Count;
            answers[questionId] = question.Type switch
            {
                QuestionType.Choice => CreateChoice(question, logits, row),
                QuestionType.Score => CreateScore(question, logits, row),
                QuestionType.Noul => CreateNoul(logits, row),
                _ => throw new InvalidDataException($"Question '{questionId}' has unsupported type '{question.Type}'.")
            };
        }

        return Task.FromResult(new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(inputTokens, request.Questions.Count)));
    }

    private async Task<DecisionResponse> InferLayaAsync(
        DecisionRequest request,
        CancellationToken cancellationToken)
    {
        var contract = _bundle.Manifest.LayaModelContract
            ?? throw new InvalidDataException("Laya ONNX manifests require layaModelContract.");
        var tokenizer = _layaTokenizer
            ?? throw new InvalidDataException("Laya ONNX tokenizer was not initialized.");
        var rows = request.Questions
            .Select(question => BuildLayaRow(request.CentralQuestion, request.State, question.Value, contract, tokenizer))
            .ToArray();
        var inputTokens = rows.Sum(row => row.Attention.Count(value => value != 0));
        var markerCount = rows.Max(row => row.MarkerPositions.Count);
        if (markerCount > contract.MaxOptions)
            throw new InvalidDataException($"The request contains {markerCount} options; the bundle supports {contract.MaxOptions}.");

        var ids = new long[rows.Length * contract.SequenceLength];
        var attention = new long[ids.Length];
        var markerPositions = new long[rows.Length * markerCount];
        var markerMask = new bool[markerPositions.Length];
        var qtypes = new long[rows.Length];
        for (var row = 0; row < rows.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Copy(rows[row].Ids, 0, ids, row * contract.SequenceLength, contract.SequenceLength);
            Array.Copy(rows[row].Attention, 0, attention, row * contract.SequenceLength, contract.SequenceLength);
            for (var marker = 0; marker < rows[row].MarkerPositions.Count; marker++)
            {
                markerPositions[row * markerCount + marker] = rows[row].MarkerPositions[marker];
                markerMask[row * markerCount + marker] = true;
            }
            qtypes[row] = rows[row].QuestionType;
        }

        var inputShape = new[] { rows.Length, contract.SequenceLength };
        var markerShape = new[] { rows.Length, markerCount };
        var inputs = new[]
        {
            NamedOnnxValue.CreateFromTensor(contract.TokenIdsInput, new DenseTensor<long>(ids, inputShape)),
            NamedOnnxValue.CreateFromTensor(contract.AttentionMaskInput, new DenseTensor<long>(attention, inputShape)),
            NamedOnnxValue.CreateFromTensor(contract.MarkerPositionsInput, new DenseTensor<long>(markerPositions, markerShape)),
            NamedOnnxValue.CreateFromTensor(contract.MarkerMaskInput, new DenseTensor<bool>(markerMask, markerShape)),
            NamedOnnxValue.CreateFromTensor(contract.QuestionTypeInput, new DenseTensor<long>(qtypes, [rows.Length]))
        };
        using var results = _session.Run(inputs);
        var logits = ReadMarkerOutput(results, contract.DecisionLogitsOutput);
        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        var questionIds = request.Questions.Keys.ToArray();
        for (var index = 0; index < questionIds.Length; index++)
        {
            var question = request.Questions[questionIds[index]];
            var optionCount = question.Type == QuestionType.Noul
                ? 2
                : ExtractLayaLabels(question.Criteria).Count;
            var temperature = GetLayaTemperature(question.Type, optionCount, contract);
            var calibratedLogits = logits[index]
                .Select(value => (float)(value / temperature))
                .ToArray();
            answers[questionIds[index]] = question.Type switch
            {
                QuestionType.Choice => CreateChoice(
                    question,
                    ExtractLayaLabels(question.Criteria),
                    calibratedLogits),
                QuestionType.Score => CreateScore(
                    question,
                    ExtractLayaLabels(question.Criteria),
                    calibratedLogits),
                QuestionType.Noul => CreateLayaNoul(calibratedLogits.Take(2).ToArray()),
                _ => throw new InvalidDataException($"Question '{questionIds[index]}' has unsupported type '{question.Type}'.")
            };
        }

        return new DecisionResponse(
            answers,
            _bundle.Manifest.ModelId,
            new(inputTokens, request.Questions.Count));
    }

    private static double GetLayaTemperature(
        QuestionType questionType,
        int optionCount,
        LayaOnnxModelContract contract)
    {
        var typeName = questionType switch
        {
            QuestionType.Choice => "choice",
            QuestionType.Score => "score",
            QuestionType.Noul => "noul",
            _ => throw new InvalidDataException($"Unsupported Laya question type '{questionType}'.")
        };
        var key = $"{typeName}:{(optionCount <= 2 ? "2" : optionCount <= 5 ? "3-5" : optionCount <= 10 ? "6-10" : "11+")}";
        if (contract.TemperatureByOptions?.TryGetValue(key, out var byOptions) == true && byOptions > 0)
            return byOptions;
        var index = (int)questionType;
        if (contract.Temperature is not null && index >= 0 && index < contract.Temperature.Count &&
            contract.Temperature[index] > 0)
            return contract.Temperature[index];
        return 1d;
    }

    /// <summary>Releases the ONNX session, tokenizer, and bundle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _session.Dispose();
        _bundle.Dispose();
        _disposed = true;
    }

    private static float[][] ReadOutput(
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> results,
        string outputName)
    {
        return ReadFloatOutput(results, outputName);
    }

    private static float[][] ReadMarkerOutput(
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> results,
        string outputName)
    {
        return ReadFloatOutput(results, outputName);
    }

    private static float[][] ReadFloatOutput(
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> results,
        string outputName)
    {
        var output = results.FirstOrDefault(value => value.Name.Equals(outputName, StringComparison.Ordinal));
        if (output is null)
            throw new InvalidDataException($"ONNX output '{outputName}' was not returned by the model.");

        return output.Value switch
        {
            Tensor<float> tensor => ConvertTensor(tensor, outputName),
            Tensor<Half> tensor => ConvertTensor(tensor, outputName, static value => (float)value),
            Tensor<Float16> tensor => ConvertTensor(tensor, outputName, static value => value.ToFloat()),
            _ => throw new InvalidDataException(
                $"ONNX output '{outputName}' must be a float32 or float16 rank-2 tensor; " +
                $"runtime type was '{output.Value?.GetType().FullName ?? "null"}'.")
        };
    }

    private static float[][] ConvertTensor(
        Tensor<float> tensor,
        string outputName)
    {
        return ConvertTensor(tensor, outputName, static value => value);
    }

    private static float[][] ConvertTensor<T>(
        Tensor<T> tensor,
        string outputName,
        Func<T, float> convert)
    {
        if (tensor.Rank != 2)
            throw new InvalidDataException($"ONNX output '{outputName}' must have rank 2.");
        var values = tensor.ToArray();
        var width = tensor.Dimensions[1];
        return Enumerable.Range(0, tensor.Dimensions[0])
            .Select(row => values
                .Skip(row * width)
                .Take(width)
                .Select(convert)
                .ToArray())
            .ToArray();
    }

    private static LayaRow BuildLayaRow(
        string centralQuestion,
        System.Text.Json.JsonElement state,
        QuestionDefinition question,
        LayaOnnxModelContract contract,
        LayaTokenizer tokenizer)
    {
        var options = RenderOptions(question);
        var head = tokenizer.EncodeToIds(
            $"{centralQuestion}\n{question.Type.ToString().ToLowerInvariant()} question: {question.Instructions.Replace("[MASK]", " ")}");
        var optionTokens = options
            .Select(option => new[] { tokenizer.MaskTokenId }
                .Concat(tokenizer.EncodeToIds($" {option.Replace("[MASK]", " ")}").Take(48))
                .ToArray())
            .ToArray();
        var budget = 192 - optionTokens.Sum(option => option.Length);
        if (budget < 16)
        {
            var per = Math.Max(4, (192 - 16) / Math.Max(1, optionTokens.Length));
            optionTokens = optionTokens.Select(option => option.Take(per).ToArray()).ToArray();
            budget = 192 - optionTokens.Sum(option => option.Length);
        }

        var ids = new List<int> { tokenizer.ClsTokenId };
        ids.AddRange(head.Take(Math.Max(8, budget)));
        ids.Add(tokenizer.SepTokenId);
        var markers = new List<int>(optionTokens.Length);
        foreach (var option in optionTokens)
        {
            markers.Add(ids.Count);
            ids.AddRange(option);
        }
        ids.Add(tokenizer.SepTokenId);
        var stateTokens = tokenizer.EncodeToIds(state.ValueKind == System.Text.Json.JsonValueKind.String
            ? state.GetString() ?? string.Empty
            : state.GetRawText());
        var room = Math.Max(0, contract.SequenceLength - ids.Count - 1);
        ids.AddRange(stateTokens.Take(room));
        ids.Add(tokenizer.SepTokenId);
        ids = ids.Take(contract.SequenceLength).ToList();
        var padded = Enumerable.Repeat(tokenizer.PadTokenId, contract.SequenceLength).ToArray();
        var attention = new long[contract.SequenceLength];
        for (var index = 0; index < ids.Count; index++)
        {
            padded[index] = ids[index];
            attention[index] = 1;
        }
        return new LayaRow(
            padded.Select(value => (long)value).ToArray(),
            attention,
            markers.Where(marker => marker < contract.SequenceLength).ToArray(),
            question.Type switch
            {
                QuestionType.Choice => 0,
                QuestionType.Score => 1,
                QuestionType.Noul => 2,
                _ => throw new InvalidDataException($"Unsupported Laya question type '{question.Type}'.")
            });
    }

    private static IReadOnlyList<string> RenderOptions(QuestionDefinition question) =>
        question.Type switch
        {
            QuestionType.Choice => question.Criteria.EnumerateObject()
            .Select(property => property.Value.ValueKind is System.Text.Json.JsonValueKind.Null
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
            _ => throw new InvalidDataException($"Unsupported Laya question type '{question.Type}'.")
        };

    private static NoulAnswer CreateLayaNoul(IReadOnlyList<float> values)
    {
        if (values.Count != 2)
            throw new InvalidDataException("Laya noul logits must contain false and true values.");
        var probabilities = Softmax(values);
        return new NoulAnswer(probabilities[1], probabilities[1], Math.Max(probabilities[0], probabilities[1]));
    }

    private sealed record LayaRow(
        long[] Ids,
        long[] Attention,
        IReadOnlyList<int> MarkerPositions,
        long QuestionType);

    private static ChoiceAnswer CreateChoice(QuestionDefinition question, float[][] values, int row)
    {
        var labels = ExtractLabels(question.Criteria);
        if (values[row].Length != labels.Count)
            throw new InvalidDataException("Choice logits do not match the declared criteria.");
        var probabilities = Softmax(values[row]).Select((value, index) => (labels[index], value))
            .ToDictionary(item => item.Item1, item => item.value, StringComparer.Ordinal);
        var selected = probabilities.MaxBy(item => item.Value).Key;
        return new ChoiceAnswer(selected, probabilities, probabilities[selected]);
    }

    private static ChoiceAnswer CreateChoice(
        QuestionDefinition question,
        IReadOnlyList<string> labels,
        IReadOnlyList<float> values)
    {
        if (values.Count < labels.Count)
            throw new InvalidDataException("Choice logits do not contain enough values for the declared criteria.");
        var probabilities = Softmax(values.Take(labels.Count).ToArray())
            .Select((value, index) => (labels[index], value))
            .ToDictionary(item => item.Item1, item => item.value, StringComparer.Ordinal);
        var selected = probabilities.MaxBy(item => item.Value).Key;
        return new ChoiceAnswer(selected, probabilities, probabilities[selected]);
    }

    private static ScoreAnswer CreateScore(QuestionDefinition question, float[][] values, int row)
    {
        var legend = ExtractLabels(question.Criteria).ToArray();
        if (values[row].Length != legend.Length)
            throw new InvalidDataException("Score logits do not match the declared criteria.");
        var probabilities = Softmax(values[row]).Select((value, index) => (legend[index], value))
            .ToDictionary(item => item.Item1, item => item.value, StringComparer.Ordinal);
        var selected = probabilities.MaxBy(item => item.Value).Key;
        var score = Array.IndexOf(legend, selected);
        var expected = probabilities.Sum(item => item.Value * Array.IndexOf(legend, item.Key));
        return new ScoreAnswer(score, expected, probabilities, legend, probabilities[selected]);
    }

    private static ScoreAnswer CreateScore(
        QuestionDefinition question,
        IReadOnlyList<string> labels,
        IReadOnlyList<float> values)
    {
        if (values.Count < labels.Count)
            throw new InvalidDataException("Score logits do not contain enough values for the declared criteria.");
        var probabilities = Softmax(values.Take(labels.Count).ToArray())
            .Select((value, index) => (labels[index], value))
            .ToDictionary(item => item.Item1, item => item.value, StringComparer.Ordinal);
        var selected = probabilities.MaxBy(item => item.Value).Key;
        var score = Array.IndexOf(labels.ToArray(), selected);
        var expected = probabilities.Sum(item => item.Value * Array.IndexOf(labels.ToArray(), item.Key));
        return new ScoreAnswer(score, expected, probabilities, labels, probabilities[selected]);
    }

    private static NoulAnswer CreateNoul(float[][] values, int row)
    {
        if (values[row].Length != 1)
            throw new InvalidDataException("Noul logits must contain one value per row.");
        var probability = 1d / (1d + Math.Exp(-values[row][0]));
        return new NoulAnswer(probability, probability, Math.Max(probability, 1d - probability));
    }

    private static IReadOnlyList<string> ExtractLabels(System.Text.Json.JsonElement criteria)
    {
        if (criteria.ValueKind != System.Text.Json.JsonValueKind.Object)
            throw new InvalidDataException("Choice and score criteria must be JSON objects.");
        return criteria.EnumerateObject().Select(property => property.Name).ToArray();
    }

    private static IReadOnlyList<string> ExtractLayaLabels(System.Text.Json.JsonElement criteria) =>
        criteria.ValueKind switch
        {
            System.Text.Json.JsonValueKind.Object => criteria.EnumerateObject()
                .Select(property => property.Name)
                .ToArray(),
            System.Text.Json.JsonValueKind.Array => criteria.EnumerateArray()
                .Select((_, index) => $"level {index}")
                .ToArray(),
            _ => throw new InvalidDataException("Laya choice and score criteria must be an object or array.")
        };

    private static double[] Softmax(IReadOnlyList<float> values)
    {
        var maximum = values.Max();
        var exponentials = values.Select(value => Math.Exp(value - maximum)).ToArray();
        var total = exponentials.Sum();
        return exponentials.Select(value => value / total).ToArray();
    }
}

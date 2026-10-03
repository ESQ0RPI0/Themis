using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Requests;
using System.Text.Json;

namespace Rldc.Inference.Onnx;

/// <summary>Maps ONNX logits into the typed decision answers declared by each model contract.</summary>
internal static class OnnxDecisionAnswerMapper
{
    /// <summary>Maps logits from typed-head outputs to decision answers.</summary>
    /// <param name="request">Decision request associated with the logits.</param>
    /// <param name="choice">Choice logits grouped by question.</param>
    /// <param name="score">Score logits grouped by question.</param>
    /// <param name="noul">Noul logits grouped by question.</param>
    /// <returns>Answers keyed by question identifier.</returns>
    public static Dictionary<string, DecisionAnswer> MapTypedHeads(
        DecisionRequest request,
        float[][] choice,
        float[][] score,
        float[][] noul)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));
        ArgumentNullException.ThrowIfNull(choice, nameof(choice));
        ArgumentNullException.ThrowIfNull(score, nameof(score));
        ArgumentNullException.ThrowIfNull(noul, nameof(noul));

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, question) in request.Questions)
        {
            var row = answers.Count;
            answers[questionId] = question.Type switch
            {
                QuestionType.Choice => CreateChoice(ExtractLabels(question.Criteria), choice[row], false),
                QuestionType.Score => CreateScore(ExtractLabels(question.Criteria), score[row], false),
                QuestionType.Noul => CreateNoul(noul, row),
                _ => throw new InvalidDataException($"Question '{questionId}' has unsupported type '{question.Type}'.")
            };
        }

        return answers;
    }

    /// <summary>Maps one shared sequence-classification output to decision answers.</summary>
    /// <param name="request">Decision request associated with the logits.</param>
    /// <param name="logits">Sequence-classification logits grouped by question.</param>
    /// <returns>Answers keyed by question identifier.</returns>
    public static Dictionary<string, DecisionAnswer> MapSequenceClassification(
        DecisionRequest request,
        float[][] logits)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));
        ArgumentNullException.ThrowIfNull(logits, nameof(logits));

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, question) in request.Questions)
        {
            var row = answers.Count;
            answers[questionId] = question.Type switch
            {
                QuestionType.Choice => CreateChoice(ExtractLabels(question.Criteria), logits[row], false),
                QuestionType.Score => CreateScore(ExtractLabels(question.Criteria), logits[row], false),
                QuestionType.Noul => CreateNoul(logits, row),
                _ => throw new InvalidDataException($"Question '{questionId}' has unsupported type '{question.Type}'.")
            };
        }

        return answers;
    }

    /// <summary>Calibrates Laya logits and maps them to the declared decision answer types.</summary>
    /// <param name="request">Decision request associated with the logits.</param>
    /// <param name="logits">Laya logits grouped by question.</param>
    /// <param name="contract">Laya model contract containing calibration values.</param>
    /// <returns>Answers keyed by question identifier.</returns>
    public static Dictionary<string, DecisionAnswer> MapLaya(
        DecisionRequest request,
        float[][] logits,
        LayaOnnxModelContract contract)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));
        ArgumentNullException.ThrowIfNull(logits, nameof(logits));
        ArgumentNullException.ThrowIfNull(contract, nameof(contract));
        return MapLaya(request, logits, contract.Temperature, contract.TemperatureByOptions);
    }

    /// <summary>Calibrates Laya logits using the supplied bundle calibration and maps typed answers.</summary>
    public static Dictionary<string, DecisionAnswer> MapLaya(
        DecisionRequest request,
        float[][] logits,
        IReadOnlyList<double>? temperature,
        IReadOnlyDictionary<string, double>? temperatureByOptions)
    {
        ArgumentNullException.ThrowIfNull(request, nameof(request));
        ArgumentNullException.ThrowIfNull(logits, nameof(logits));

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        var questionIds = request.Questions.Keys.ToArray();
        for (var index = 0; index < questionIds.Length; index++)
        {
            var question = request.Questions[questionIds[index]];
            var optionCount = question.Type == QuestionType.Noul
                ? 2
                : ExtractLayaLabels(question.Criteria).Count;
            var calibrationTemperature = GetLayaTemperature(
                question.Type,
                optionCount,
                temperature,
                temperatureByOptions);
            var calibratedLogits = logits[index]
                .Select(value => (float)(value / calibrationTemperature))
                .ToArray();
            answers[questionIds[index]] = question.Type switch
            {
                QuestionType.Choice => CreateChoice(
                    ExtractLayaLabels(question.Criteria),
                    calibratedLogits,
                    true),
                QuestionType.Score => CreateScore(
                    ExtractLayaLabels(question.Criteria),
                    calibratedLogits,
                    true),
                QuestionType.Noul => CreateLayaNoul(calibratedLogits.Take(2).ToArray()),
                _ => throw new InvalidDataException(
                    $"Question '{questionIds[index]}' has unsupported type '{question.Type}'.")
            };
        }

        return answers;
    }

    private static double GetLayaTemperature(
        QuestionType questionType,
        int optionCount,
        IReadOnlyList<double>? temperature,
        IReadOnlyDictionary<string, double>? temperatureByOptions)
    {
        var typeName = questionType switch
        {
            QuestionType.Choice => "choice",
            QuestionType.Score => "score",
            QuestionType.Noul => "noul",
            _ => throw new InvalidDataException($"Unsupported Laya question type '{questionType}'.")
        };
        var key = $"{typeName}:{(optionCount <= 2 ? "2" : optionCount <= 5 ? "3-5" : optionCount <= 10 ? "6-10" : "11+")}";
        if (temperatureByOptions?.TryGetValue(key, out var byOptions) == true && byOptions > 0)
            return byOptions;
        var index = (int)questionType;
        if (temperature is not null && index >= 0 && index < temperature.Count &&
            temperature[index] > 0)
            return temperature[index];
        return 1d;
    }

    private static ChoiceAnswer CreateChoice(
        IReadOnlyList<string> labels,
        IReadOnlyList<float> values,
        bool allowExtraLogits)
    {
        if (allowExtraLogits && values.Count < labels.Count)
            throw new InvalidDataException("Choice logits do not contain enough values for the declared criteria.");
        if (!allowExtraLogits && values.Count != labels.Count)
            throw new InvalidDataException("Choice logits do not match the declared criteria.");
        var logits = allowExtraLogits ? values.Take(labels.Count).ToArray() : values;
        var probabilities = Softmax(logits)
            .Select((value, index) => (labels[index], value))
            .ToDictionary(item => item.Item1, item => item.value, StringComparer.Ordinal);
        var selected = probabilities.MaxBy(item => item.Value).Key;
        return new ChoiceAnswer(selected, probabilities, probabilities[selected]);
    }

    private static ScoreAnswer CreateScore(
        IReadOnlyList<string> labels,
        IReadOnlyList<float> values,
        bool allowExtraLogits)
    {
        if (allowExtraLogits && values.Count < labels.Count)
            throw new InvalidDataException("Score logits do not contain enough values for the declared criteria.");
        if (!allowExtraLogits && values.Count != labels.Count)
            throw new InvalidDataException("Score logits do not match the declared criteria.");
        var logits = allowExtraLogits ? values.Take(labels.Count).ToArray() : values;
        var probabilities = Softmax(logits)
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

    private static NoulAnswer CreateLayaNoul(IReadOnlyList<float> values)
    {
        if (values.Count != 2)
            throw new InvalidDataException("Laya noul logits must contain false and true values.");
        var probabilities = Softmax(values);
        return new NoulAnswer(probabilities[1], probabilities[1], Math.Max(probabilities[0], probabilities[1]));
    }

    private static IReadOnlyList<string> ExtractLabels(JsonElement criteria)
    {
        if (criteria.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Choice and score criteria must be JSON objects.");
        return criteria.EnumerateObject().Select(property => property.Name).ToArray();
    }

    private static IReadOnlyList<string> ExtractLayaLabels(JsonElement criteria) =>
        criteria.ValueKind switch
        {
            JsonValueKind.Object => criteria.EnumerateObject()
                .Select(property => property.Name)
                .ToArray(),
            JsonValueKind.Array => criteria.EnumerateArray()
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

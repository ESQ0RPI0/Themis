using System.Globalization;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;

namespace Themis.Inference.Remote.SystemOne.Mappers;

/// <summary>Validates System One responses and maps them to Themis typed answers.</summary>
internal static class SystemOneDecisionAnswerMapper
{
    private const double ProbabilityTolerance = 0.001;

    /// <summary>Maps System One answers to validated Themis decision answers.</summary>
    /// <param name="questions">Prepared question contracts used for response validation.</param>
    /// <param name="responseAnswers">System One answers keyed by question identifier.</param>
    /// <returns>Validated Themis answers keyed by question identifier.</returns>
    public static IReadOnlyDictionary<string, DecisionAnswer> Map(
        IReadOnlyDictionary<string, SystemOnePreparedQuestion> questions,
        JsonElement responseAnswers)
    {
        ArgumentNullException.ThrowIfNull(questions);
        if (responseAnswers.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException("System One returned invalid answers.");

        var answersById = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var answer in responseAnswers.EnumerateObject())
        {
            if (!answersById.TryAdd(answer.Name, answer.Value.Clone()))
                throw new InvalidDataException($"System One returned duplicate answer '{answer.Name}'.");
        }

        if (answersById.Count != questions.Count)
            throw new InvalidDataException(
                $"System One returned {answersById.Count} answers for {questions.Count} questions.");

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, question) in questions)
        {
            if (!answersById.TryGetValue(questionId, out var answer))
                throw new InvalidDataException($"System One omitted answer '{questionId}'.");

            var answerType = ReadRequiredString(answer, "type", questionId);
            DecisionAnswer mapped = (question.Type, answerType) switch
            {
                (QuestionType.Choice, "choice") => MapChoice(questionId, question, answer),
                (QuestionType.Score, "score") => MapScore(questionId, question, answer),
                (QuestionType.Noul, "noul") => MapNoul(questionId, answer),
                _ => throw new InvalidDataException(
                    $"System One returned an incompatible answer type for question '{questionId}'.")
            };
            answers.Add(questionId, mapped);
        }

        return answers;
    }

    private static ChoiceAnswer MapChoice(
        string questionId,
        SystemOnePreparedQuestion question,
        JsonElement answer)
    {
        var probabilities = ValidateProbabilities(
            questionId,
            question.Labels,
            ReadRequiredObject(answer, "probabilities", questionId));
        var choice = ReadRequiredString(answer, "choice", questionId);
        if (!probabilities.TryGetValue(choice, out var confidence))
            throw new InvalidDataException($"System One returned an unknown choice for question '{questionId}'.");
        return new ChoiceAnswer(choice, probabilities, confidence);
    }

    private static ScoreAnswer MapScore(
        string questionId,
        SystemOnePreparedQuestion question,
        JsonElement answer)
    {
        var probabilitiesElement = ReadRequiredObject(answer, "probabilities", questionId);
        var legendElement = ReadRequiredObject(answer, "legend", questionId);
        if (probabilitiesElement.EnumerateObject().Count() != question.Labels.Count ||
            legendElement.EnumerateObject().Count() != question.Labels.Count)
        {
            throw new InvalidDataException($"System One returned an incomplete score result for question '{questionId}'.");
        }

        var probabilities = new Dictionary<string, double>(StringComparer.Ordinal);
        var expectedScore = 0d;
        var selectedIndex = 0;
        for (var index = 0; index < question.Labels.Count; index++)
        {
            var indexKey = index.ToString(CultureInfo.InvariantCulture);
            if (!probabilitiesElement.TryGetProperty(indexKey, out var probabilityElement) ||
                !legendElement.TryGetProperty(indexKey, out var descriptionElement) ||
                descriptionElement.ValueKind is not JsonValueKind.String ||
                !string.Equals(
                    descriptionElement.GetString(),
                    question.ScoreDescriptions[index],
                    StringComparison.Ordinal))
            {
                throw new InvalidDataException($"System One returned an invalid score rubric for question '{questionId}'.");
            }

            var probability = ReadProbability(probabilityElement, questionId);
            probabilities.Add(question.Labels[index], probability);
            expectedScore += index * probability;
            if (probability > probabilities[question.Labels[selectedIndex]])
                selectedIndex = index;
        }

        var returnedScore = ReadRequiredNumber(answer, "score", questionId);
        if (Math.Abs(probabilities.Values.Sum() - 1d) > ProbabilityTolerance)
            throw new InvalidDataException(
                $"System One probabilities for score question '{questionId}' must sum to one.");
        if (returnedScore is < 0 ||
            returnedScore > question.Labels.Count - 1 ||
            Math.Abs(returnedScore - expectedScore) > ProbabilityTolerance)
        {
            throw new InvalidDataException($"System One returned an invalid expected score for question '{questionId}'.");
        }

        var selectedLabel = question.Labels[selectedIndex];
        return new ScoreAnswer(
            selectedIndex,
            returnedScore,
            probabilities,
            question.Labels,
            probabilities[selectedLabel]);
    }

    private static NoulAnswer MapNoul(string questionId, JsonElement answer)
    {
        var probability = ReadProbability(
            ReadRequiredProperty(answer, "noul", questionId),
            questionId);
        return new NoulAnswer(
            probability,
            probability,
            Math.Max(probability, 1 - probability));
    }

    private static Dictionary<string, double> ValidateProbabilities(
        string questionId,
        IReadOnlyList<string> labels,
        JsonElement response)
    {
        if (response.EnumerateObject().Count() != labels.Count)
            throw new InvalidDataException(
                $"System One returned an unexpected number of probabilities for question '{questionId}'.");

        var probabilities = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var label in labels)
        {
            if (!response.TryGetProperty(label, out var probabilityElement))
                throw new InvalidDataException($"System One omitted probability for '{label}' in question '{questionId}'.");
            probabilities.Add(label, ReadProbability(probabilityElement, questionId));
        }

        if (Math.Abs(probabilities.Values.Sum() - 1d) > ProbabilityTolerance)
            throw new InvalidDataException(
                $"System One probabilities for question '{questionId}' must sum to one.");
        return probabilities;
    }

    private static double ReadProbability(JsonElement element, string questionId)
    {
        if (element.ValueKind is not JsonValueKind.Number ||
            !element.TryGetDouble(out var probability) ||
            !double.IsFinite(probability) ||
            probability is < 0 or > 1)
        {
            throw new InvalidDataException($"System One returned an invalid probability for question '{questionId}'.");
        }

        return probability;
    }

    private static double ReadRequiredNumber(JsonElement parent, string name, string questionId)
    {
        var value = ReadRequiredProperty(parent, name, questionId);
        if (value.ValueKind is not JsonValueKind.Number ||
            !value.TryGetDouble(out var number) ||
            !double.IsFinite(number))
        {
            throw new InvalidDataException($"System One returned an invalid '{name}' for question '{questionId}'.");
        }

        return number;
    }

    private static string ReadRequiredString(JsonElement parent, string name, string questionId)
    {
        var value = ReadRequiredProperty(parent, name, questionId);
        if (value.ValueKind is not JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new InvalidDataException($"System One returned an invalid '{name}' for question '{questionId}'.");
        }

        return value.GetString()
            ?? throw new InvalidDataException($"System One returned an invalid '{name}' for question '{questionId}'.");
    }

    private static JsonElement ReadRequiredObject(JsonElement parent, string name, string questionId)
    {
        var value = ReadRequiredProperty(parent, name, questionId);
        if (value.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException($"System One returned an invalid '{name}' for question '{questionId}'.");
        return value;
    }

    private static JsonElement ReadRequiredProperty(JsonElement parent, string name, string questionId)
    {
        if (parent.ValueKind is not JsonValueKind.Object ||
            !parent.TryGetProperty(name, out var value))
        {
            throw new InvalidDataException(
                $"System One omitted '{name}' for question '{questionId}'.");
        }

        return value;
    }
}

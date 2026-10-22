using System.Text;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;

namespace Themis.Common;

/// <summary>Builds and validates the structured response contract for decision inference providers.</summary>
internal static class DecisionInferenceResponseContract
{
    private const double ProbabilityTolerance = 0.001;

    /// <summary>Prepares the questions and labels used by the model response contract.</summary>
    /// <param name="request">The typed decision request.</param>
    /// <returns>Questions indexed by their request identifiers.</returns>
    public static IReadOnlyDictionary<string, PreparedQuestion> PrepareQuestions(DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Questions);
        if (request.State.ValueKind is JsonValueKind.Undefined)
            throw new ArgumentException("The decision request state must be a JSON value.", nameof(request));
        if (request.Questions.Count == 0)
            throw new ArgumentException("The decision request must contain at least one question.", nameof(request));

        var questions = new Dictionary<string, PreparedQuestion>(StringComparer.Ordinal);
        foreach (var (questionId, definition) in request.Questions)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(questionId);
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentException.ThrowIfNullOrWhiteSpace(definition.Instructions);
            var question = definition.Type switch
            {
                QuestionType.Choice => PrepareChoiceQuestion(definition),
                QuestionType.Score => PrepareScoreQuestion(definition),
                QuestionType.Noul => PrepareNoulQuestion(definition),
                _ => throw new InvalidDataException(
                    $"Question type '{definition.Type}' is not supported by decision inference.")
            };
            questions.Add(questionId, question);
        }

        return questions;
    }

    /// <summary>Creates a question-specific JSON Schema for the model's probability output.</summary>
    /// <param name="questions">Questions and allowed answer labels.</param>
    /// <returns>The generated JSON Schema.</returns>
    public static string CreateResponseSchemaJson(
        IReadOnlyDictionary<string, PreparedQuestion> questions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "object");
            writer.WritePropertyName("properties");
            writer.WriteStartObject();
            writer.WritePropertyName("answers");
            writer.WriteStartObject();
            writer.WriteString("type", "object");
            writer.WritePropertyName("properties");
            writer.WriteStartObject();
            foreach (var (questionId, question) in questions)
            {
                writer.WritePropertyName(questionId);
                WriteAnswerSchema(writer, question);
            }
            writer.WriteEndObject();
            WriteRequired(writer, questions.Keys);
            writer.WriteBoolean("additionalProperties", false);
            writer.WriteEndObject();
            writer.WriteEndObject();
            WriteRequired(writer, ["answers"]);
            writer.WriteBoolean("additionalProperties", false);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Maps model probabilities to typed Themis answers and rejects invalid output.</summary>
    /// <param name="responseJson">The model's structured JSON response.</param>
    /// <param name="questions">Questions and allowed answer labels.</param>
    /// <returns>Typed decision answers indexed by question identifier.</returns>
    public static IReadOnlyDictionary<string, DecisionAnswer> ParseAnswers(
        string responseJson,
        IReadOnlyDictionary<string, PreparedQuestion> questions)
    {
        ArgumentNullException.ThrowIfNull(responseJson);
        ArgumentNullException.ThrowIfNull(questions);
        using var document = JsonDocument.Parse(responseJson);
        var root = RequireObject(document.RootElement, "response");
        EnsureOnlyProperties(root, ["answers"], "response");
        if (!root.TryGetProperty("answers", out var answersElement))
            throw new InvalidDataException("The inference response omitted the answers object.");

        var answerElements = RequireObject(answersElement, "answers");
        if (answerElements.EnumerateObject().Count() != questions.Count)
            throw new InvalidDataException(
                $"The inference provider returned {answerElements.EnumerateObject().Count()} answers for {questions.Count} questions.");

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, question) in questions)
        {
            if (!answerElements.TryGetProperty(questionId, out var answerElement))
                throw new InvalidDataException($"The inference provider omitted answer '{questionId}'.");

            var answer = RequireObject(answerElement, $"answer '{questionId}'");
            var type = GetRequiredString(answer, "type", questionId);
            if (!string.Equals(type, ToQuestionTypeName(question.Type), StringComparison.Ordinal))
                throw new InvalidDataException(
                    $"The inference provider returned answer type '{type}' for question '{questionId}' of type '{ToQuestionTypeName(question.Type)}'.");

            answers.Add(questionId, question.Type switch
            {
                QuestionType.Choice => MapChoiceAnswer(questionId, question, answer),
                QuestionType.Score => MapScoreAnswer(questionId, question, answer),
                QuestionType.Noul => MapNoulAnswer(questionId, answer),
                _ => throw new InvalidDataException(
                    $"Question type '{question.Type}' is not supported by decision inference.")
            });
        }

        EnsureOnlyProperties(answerElements, questions.Keys.ToArray(), "answers");
        return answers;
    }

    private static PreparedQuestion PrepareChoiceQuestion(QuestionDefinition definition)
    {
        if (definition.Criteria.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException("Choice criteria must be a JSON object.");

        var labels = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var criterion in definition.Criteria.EnumerateObject())
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(criterion.Name);
            if (criterion.Value.ValueKind is not JsonValueKind.String and not JsonValueKind.Null)
                throw new InvalidDataException(
                    $"Choice criterion '{criterion.Name}' must have a string or null description.");
            if (!seen.Add(criterion.Name))
                throw new InvalidDataException($"Choice criterion '{criterion.Name}' is duplicated.");
            labels.Add(criterion.Name);
        }

        if (labels.Count < 2)
            throw new InvalidDataException("Choice criteria must contain at least two labels.");
        return new PreparedQuestion(QuestionType.Choice, labels);
    }

    private static PreparedQuestion PrepareScoreQuestion(QuestionDefinition definition)
    {
        var labels = new List<string>();
        switch (definition.Criteria.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var criterion in definition.Criteria.EnumerateArray())
                {
                    if (criterion.ValueKind is not JsonValueKind.String)
                        throw new InvalidDataException("Score criteria arrays must contain only strings.");
                    var label = criterion.GetString();
                    ArgumentException.ThrowIfNullOrWhiteSpace(label);
                    labels.Add(label);
                }
                break;
            case JsonValueKind.Object:
                foreach (var criterion in definition.Criteria.EnumerateObject())
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(criterion.Name);
                    var label = criterion.Value.ValueKind switch
                    {
                        JsonValueKind.String => criterion.Value.GetString(),
                        JsonValueKind.Null => criterion.Name,
                        _ => throw new InvalidDataException(
                            $"Score criterion '{criterion.Name}' must have a string or null description.")
                    };
                    ArgumentException.ThrowIfNullOrWhiteSpace(label);
                    labels.Add(criterion.Name);
                }
                break;
            default:
                throw new InvalidDataException("Score criteria must be a JSON array or object.");
        }

        if (labels.Count < 2)
            throw new InvalidDataException("Score criteria must contain at least two labels.");
        if (labels.Distinct(StringComparer.Ordinal).Count() != labels.Count)
            throw new InvalidDataException("Score criteria must have unique labels.");
        return new PreparedQuestion(QuestionType.Score, labels);
    }

    private static PreparedQuestion PrepareNoulQuestion(QuestionDefinition definition)
    {
        if (definition.Criteria.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return new PreparedQuestion(QuestionType.Noul, []);
        if (definition.Criteria.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException("Noul criteria must be a JSON object when supplied.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var criterion in definition.Criteria.EnumerateObject())
        {
            if (criterion.Name is not "false" and not "true")
                throw new InvalidDataException(
                    $"Noul criterion '{criterion.Name}' must be 'false' or 'true'.");
            if (!seen.Add(criterion.Name))
                throw new InvalidDataException($"Noul criterion '{criterion.Name}' is duplicated.");
            if (criterion.Value.ValueKind is not JsonValueKind.String)
                throw new InvalidDataException(
                    $"Noul criterion '{criterion.Name}' must have a string description.");
        }

        return new PreparedQuestion(QuestionType.Noul, []);
    }

    private static void WriteAnswerSchema(Utf8JsonWriter writer, PreparedQuestion question)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "object");
        writer.WritePropertyName("properties");
        writer.WriteStartObject();
        writer.WritePropertyName("type");
        WriteSingleValueEnum(writer, ToQuestionTypeName(question.Type));
        switch (question.Type)
        {
            case QuestionType.Choice:
                writer.WritePropertyName("choice");
                WriteStringEnum(writer, question.Labels);
                writer.WritePropertyName("probabilities");
                WriteProbabilityMapSchema(writer, question.Labels);
                writer.WriteEndObject();
                WriteRequired(writer, ["type", "choice", "probabilities"]);
                break;
            case QuestionType.Score:
                writer.WritePropertyName("probabilities");
                WriteProbabilityMapSchema(writer, question.Labels);
                writer.WriteEndObject();
                WriteRequired(writer, ["type", "probabilities"]);
                break;
            case QuestionType.Noul:
                writer.WritePropertyName("probability");
                WriteProbabilitySchema(writer);
                writer.WriteEndObject();
                WriteRequired(writer, ["type", "probability"]);
                break;
            default:
                throw new InvalidDataException(
                    $"Question type '{question.Type}' is not supported by decision inference.");
        }

        writer.WriteBoolean("additionalProperties", false);
        writer.WriteEndObject();
    }

    private static void WriteProbabilityMapSchema(Utf8JsonWriter writer, IReadOnlyList<string> labels)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "object");
        writer.WritePropertyName("properties");
        writer.WriteStartObject();
        foreach (var label in labels)
        {
            writer.WritePropertyName(label);
            WriteProbabilitySchema(writer);
        }
        writer.WriteEndObject();
        WriteRequired(writer, labels);
        writer.WriteBoolean("additionalProperties", false);
        writer.WriteEndObject();
    }

    private static void WriteProbabilitySchema(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "number");
        writer.WriteNumber("minimum", 0);
        writer.WriteNumber("maximum", 1);
        writer.WriteEndObject();
    }

    private static void WriteStringEnum(Utf8JsonWriter writer, IReadOnlyList<string> values)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "string");
        writer.WritePropertyName("enum");
        writer.WriteStartArray();
        foreach (var value in values)
            writer.WriteStringValue(value);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteSingleValueEnum(Utf8JsonWriter writer, string value)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "string");
        writer.WritePropertyName("enum");
        writer.WriteStartArray();
        writer.WriteStringValue(value);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteRequired(Utf8JsonWriter writer, IEnumerable<string> propertyNames)
    {
        writer.WritePropertyName("required");
        writer.WriteStartArray();
        foreach (var propertyName in propertyNames)
            writer.WriteStringValue(propertyName);
        writer.WriteEndArray();
    }

    private static ChoiceAnswer MapChoiceAnswer(
        string questionId,
        PreparedQuestion question,
        JsonElement answer)
    {
        EnsureOnlyProperties(answer, ["type", "choice", "probabilities"], $"answer '{questionId}'");
        var choice = GetRequiredString(answer, "choice", questionId);
        if (!question.Labels.Contains(choice, StringComparer.Ordinal))
            throw new InvalidDataException(
                $"The inference provider returned unknown choice '{choice}' for question '{questionId}'.");

        var probabilities = ReadProbabilities(questionId, question.Labels, answer);
        return new ChoiceAnswer(choice, probabilities, probabilities[choice]);
    }

    private static ScoreAnswer MapScoreAnswer(
        string questionId,
        PreparedQuestion question,
        JsonElement answer)
    {
        EnsureOnlyProperties(answer, ["type", "probabilities"], $"answer '{questionId}'");
        var probabilities = ReadProbabilities(questionId, question.Labels, answer);
        var selectedIndex = 0;
        var expectedScore = 0d;
        for (var index = 0; index < question.Labels.Count; index++)
        {
            var probability = probabilities[question.Labels[index]];
            expectedScore += index * probability;
            if (probability > probabilities[question.Labels[selectedIndex]])
                selectedIndex = index;
        }

        return new ScoreAnswer(
            selectedIndex,
            expectedScore,
            probabilities,
            question.Labels,
            probabilities[question.Labels[selectedIndex]]);
    }

    private static NoulAnswer MapNoulAnswer(string questionId, JsonElement answer)
    {
        EnsureOnlyProperties(answer, ["type", "probability"], $"answer '{questionId}'");
        var probability = GetRequiredProbability(answer, "probability", questionId);
        return new NoulAnswer(probability, probability, Math.Max(probability, 1 - probability));
    }

    private static Dictionary<string, double> ReadProbabilities(
        string questionId,
        IReadOnlyList<string> labels,
        JsonElement answer)
    {
        if (!answer.TryGetProperty("probabilities", out var probabilityElement))
            throw new InvalidDataException($"The inference provider omitted probabilities for question '{questionId}'.");
        var probabilityObject = RequireObject(probabilityElement, $"probabilities for '{questionId}'");
        if (probabilityObject.EnumerateObject().Count() != labels.Count)
            throw new InvalidDataException(
                $"The inference provider returned an unexpected number of probabilities for question '{questionId}'.");

        var probabilities = new Dictionary<string, double>(StringComparer.Ordinal);
        var total = 0d;
        foreach (var label in labels)
        {
            if (!probabilityObject.TryGetProperty(label, out var value))
                throw new InvalidDataException(
                    $"The inference provider omitted probability for '{label}' in question '{questionId}'.");
            var probability = ReadProbability(value, $"'{label}' in question '{questionId}'");
            probabilities.Add(label, probability);
            total += probability;
        }
        EnsureOnlyProperties(probabilityObject, labels, $"probabilities for '{questionId}'");
        if (Math.Abs(total - 1d) > ProbabilityTolerance)
            throw new InvalidDataException(
                $"Inference provider probabilities for question '{questionId}' must sum to one.");

        return probabilities;
    }

    private static double GetRequiredProbability(JsonElement element, string name, string questionId)
    {
        if (!element.TryGetProperty(name, out var value))
            throw new InvalidDataException($"The inference provider omitted '{name}' for question '{questionId}'.");
        return ReadProbability(value, $"'{name}' for question '{questionId}'");
    }

    private static double ReadProbability(JsonElement value, string context)
    {
        if (value.ValueKind is not JsonValueKind.Number ||
            !value.TryGetDouble(out var probability) ||
            !double.IsFinite(probability) ||
            probability is < 0 or > 1)
        {
            throw new InvalidDataException($"The inference provider returned an invalid probability for {context}.");
        }

        return probability;
    }

    private static JsonElement RequireObject(JsonElement element, string context)
    {
        if (element.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException($"Inference provider {context} must be a JSON object.");
        return element;
    }

    private static string GetRequiredString(JsonElement element, string name, string questionId)
    {
        if (!element.TryGetProperty(name, out var value) ||
            value.ValueKind is not JsonValueKind.String ||
            value.GetString() is not { } text ||
            string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidDataException(
                $"The inference provider returned no valid '{name}' for question '{questionId}'.");
        }

        return text;
    }

    private static void EnsureOnlyProperties(
        JsonElement element,
        IReadOnlyCollection<string> allowedProperties,
        string context)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name))
                throw new InvalidDataException(
                    $"The inference provider returned duplicate property '{property.Name}' in {context}.");
            if (!allowedProperties.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException(
                    $"The inference provider returned unexpected property '{property.Name}' in {context}.");
        }
    }

    private static string ToQuestionTypeName(QuestionType type) =>
        type switch
        {
            QuestionType.Choice => "choice",
            QuestionType.Score => "score",
            QuestionType.Noul => "noul",
            _ => throw new InvalidDataException(
                $"Question type '{type}' is not supported by decision inference.")
        };

    /// <summary>Contains a question type and its allowed labels.</summary>
    /// <param name="Type">The answer type.</param>
    /// <param name="Labels">The allowed labels in request order.</param>
    public sealed record PreparedQuestion(QuestionType Type, IReadOnlyList<string> Labels);
}

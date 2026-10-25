using System.Text;
using System.Text.Json;
using Themis.Common.Requests;

namespace Themis.Common;

/// <summary>Builds the strict JSON Schema used for structured decision responses.</summary>
internal static class DecisionResponseSchemaBuilder
{
    /// <summary>Creates a question-specific schema for the model's probability output.</summary>
    /// <param name="questions">Questions and allowed answer labels.</param>
    /// <returns>The generated JSON Schema.</returns>
    internal static string CreateResponseSchemaJson(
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

    private static string ToQuestionTypeName(QuestionType type) =>
        type switch
        {
            QuestionType.Choice => "choice",
            QuestionType.Score => "score",
            QuestionType.Noul => "noul",
            _ => throw new InvalidDataException(
                $"Question type '{type}' is not supported by decision inference.")
        };
}

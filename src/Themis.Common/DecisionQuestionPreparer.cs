using System.Text.Json;
using Themis.Common.Requests;

namespace Themis.Common;

/// <summary>Validates and prepares question definitions for inference response handling.</summary>
internal static class DecisionQuestionPreparer
{
    /// <summary>Validates a request and returns its questions indexed by identifier.</summary>
    /// <param name="request">The typed decision request.</param>
    /// <returns>Prepared questions indexed by their request identifiers.</returns>
    internal static IReadOnlyDictionary<string, PreparedQuestion> PrepareQuestions(DecisionRequest request)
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
}

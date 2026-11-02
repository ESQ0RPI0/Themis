using System.Text.Json;
using System.Text.Json.Nodes;
using Themis.Common;
using Themis.Common.Requests;

namespace Themis.Inference.Remote.Jev.Mappers;

/// <summary>Maps Themis requests into Jev System One state and question inputs.</summary>
internal static class JevDecisionQuestionMapper
{
    /// <summary>Validates and maps each Themis question to its Jev representation.</summary>
    /// <param name="request">The decision request to map.</param>
    /// <returns>Prepared Jev questions keyed by Themis question identifier.</returns>
    public static IReadOnlyDictionary<string, JevPreparedQuestion> Map(DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var questions = new Dictionary<string, JevPreparedQuestion>(StringComparer.Ordinal);
        foreach (var (questionId, definition) in request.Questions)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(questionId);
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentException.ThrowIfNullOrWhiteSpace(definition.Instructions);
            questions.Add(questionId, definition.Type switch
            {
                QuestionType.Choice => MapChoice(definition),
                QuestionType.Score => MapScore(definition),
                QuestionType.Noul => MapNoul(definition),
                _ => throw new InvalidDataException(
                    $"Question type '{definition.Type}' is not supported by Jev decision inference.")
            });
        }

        return questions;
    }

    /// <summary>Projects state, extras, and the central question into Jev's JSON state format.</summary>
    /// <param name="request">The decision request to project.</param>
    /// <returns>The Jev-compatible state JSON value.</returns>
    public static JsonNode CreateState(DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var extras = new JsonObject();
        if (request.Extras is { ValueKind: JsonValueKind.Object } requestExtras)
        {
            foreach (var property in requestExtras.EnumerateObject())
            {
                if (!property.NameEquals("rldc"))
                {
                    extras[property.Name] = JsonNode.Parse(property.Value.GetRawText());
                    continue;
                }

                if (property.Value.ValueKind is not JsonValueKind.Object)
                    throw new InvalidDataException("Decision request extras 'rldc' must be a JSON object.");
                foreach (var themisProperty in property.Value.EnumerateObject())
                {
                    if (themisProperty.NameEquals("centralQuestion") ||
                        themisProperty.NameEquals("schemaVersion"))
                    {
                        continue;
                    }

                    if (extras["rldc"] is not JsonObject themisExtras)
                    {
                        themisExtras = new JsonObject();
                        extras["rldc"] = themisExtras;
                    }

                    themisExtras[themisProperty.Name] = JsonNode.Parse(themisProperty.Value.GetRawText());
                }
            }
        }

        var rldcExtras = extras["rldc"] as JsonObject ?? new JsonObject();
        rldcExtras["schemaVersion"] = 1;
        rldcExtras["centralQuestion"] = request.CentralQuestion;
        extras["rldc"] = rldcExtras;

        using var extrasDocument = JsonDocument.Parse(extras.ToJsonString());
        var projectedRequest = new DecisionRequest(
            request.State,
            request.CentralQuestion,
            request.Questions,
            request.Model,
            request.Task,
            request.Language,
            extrasDocument.RootElement.Clone());
        var projectedJson = DecisionRequestStateProjection.ToModelInputJson(projectedRequest);
        var projectedState = JsonNode.Parse(projectedJson)
            ?? throw new InvalidDataException("The projected Jev state was not a JSON value.");
        return projectedState;
    }

    /// <summary>Creates the Jev request body from a Themis decision request.</summary>
    /// <param name="request">The decision request to map.</param>
    /// <param name="model">The routed model identifier.</param>
    /// <returns>The Jev request body.</returns>
    public static JsonObject CreateRequestBody(DecisionRequest request, string model)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var preparedQuestions = Map(request);
        var questions = new JsonObject();
        foreach (var (questionId, preparedQuestion) in preparedQuestions)
            questions.Add(questionId, preparedQuestion.RequestQuestion.DeepClone());

        return new JsonObject
        {
            ["model"] = model,
            ["state"] = CreateState(request),
            ["questions"] = questions
        };
    }

    private static JevPreparedQuestion MapChoice(QuestionDefinition definition)
    {
        if (definition.Criteria.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException("Choice criteria must be a JSON object.");

        var criteria = new JsonObject();
        var seenLabels = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in definition.Criteria.EnumerateObject())
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(property.Name);
            if (!seenLabels.Add(property.Name))
                throw new InvalidDataException($"Choice criterion '{property.Name}' is duplicated.");
            if (property.Value.ValueKind is not JsonValueKind.String and not JsonValueKind.Null)
                throw new InvalidDataException(
                    $"Choice criterion '{property.Name}' must have a string or null description.");
            if (property.Value.ValueKind is JsonValueKind.Null)
            {
                criteria.Add(property.Name, null);
                continue;
            }

            var description = property.Value.GetString()
                ?? throw new InvalidDataException(
                    $"Choice criterion '{property.Name}' must not have a null description.");
            criteria.Add(property.Name, JsonValue.Create(description));
        }

        if (criteria.Count < 2)
            throw new InvalidDataException("Choice criteria must contain at least two labels.");
        return new JevPreparedQuestion(
            new JsonObject
            {
                ["type"] = "choice",
                ["instructions"] = definition.Instructions,
                ["criteria"] = criteria
            },
            QuestionType.Choice,
            criteria.Select(static pair => pair.Key).ToArray(),
            []);
    }

    private static JevPreparedQuestion MapScore(QuestionDefinition definition)
    {
        var labels = new List<string>();
        var descriptions = new List<string>();
        var criteria = new List<string>();
        switch (definition.Criteria.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var criterion in definition.Criteria.EnumerateArray())
                {
                    if (criterion.ValueKind is not JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(criterion.GetString()))
                    {
                        throw new InvalidDataException("Score criteria arrays must contain nonempty strings.");
                    }

                    var description = criterion.GetString()
                        ?? throw new InvalidDataException("Score criteria arrays must not contain null values.");
                    ArgumentException.ThrowIfNullOrWhiteSpace(description);
                    labels.Add(description);
                    descriptions.Add(description);
                    criteria.Add(description);
                }
                break;
            case JsonValueKind.Object:
                foreach (var criterion in definition.Criteria.EnumerateObject())
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(criterion.Name);
                    if (criterion.Value.ValueKind is not JsonValueKind.String and not JsonValueKind.Null)
                        throw new InvalidDataException(
                            $"Score criterion '{criterion.Name}' must have a string or null description.");
                    var description = criterion.Value.ValueKind is JsonValueKind.Null
                        ? criterion.Name
                        : criterion.Value.GetString()
                            ?? throw new InvalidDataException(
                                $"Score criterion '{criterion.Name}' must not have a null description.");
                    ArgumentException.ThrowIfNullOrWhiteSpace(description);
                    labels.Add(criterion.Name);
                    descriptions.Add(description);
                    criteria.Add(description);
                }
                break;
            default:
                throw new InvalidDataException("Score criteria must be a JSON array or object.");
        }

        if (labels.Count < 2)
            throw new InvalidDataException("Score criteria must contain at least two labels.");
        if (labels.Distinct(StringComparer.Ordinal).Count() != labels.Count)
            throw new InvalidDataException("Score criteria must have unique labels.");

        var criteriaArray = new JsonArray();
        foreach (var description in criteria)
            criteriaArray.Add(description);
        return new JevPreparedQuestion(
            new JsonObject
            {
                ["type"] = "score",
                ["instructions"] = definition.Instructions,
                ["criteria"] = criteriaArray
            },
            QuestionType.Score,
            labels,
            descriptions);
    }

    private static JevPreparedQuestion MapNoul(QuestionDefinition definition)
    {
        JsonObject? criteria = null;
        if (definition.Criteria.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null)
        {
            if (definition.Criteria.ValueKind is not JsonValueKind.Object)
                throw new InvalidDataException("Noul criteria must be a JSON object when supplied.");

            string? falseOutcome = null;
            string? trueOutcome = null;
            var seenCriteria = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in definition.Criteria.EnumerateObject())
            {
                if (property.Name is not "false" and not "true")
                    throw new InvalidDataException(
                        $"Noul criterion '{property.Name}' must be 'false' or 'true'.");
                if (!seenCriteria.Add(property.Name))
                    throw new InvalidDataException($"Noul criterion '{property.Name}' is duplicated.");
                if (property.Value.ValueKind is not JsonValueKind.String)
                    throw new InvalidDataException(
                        $"Noul criterion '{property.Name}' must have a string description.");

                var description = property.Value.GetString();
                ArgumentException.ThrowIfNullOrWhiteSpace(description);
                if (property.NameEquals("false"))
                    falseOutcome = description;
                else
                    trueOutcome = description;
            }

            criteria = new JsonObject();
            if (falseOutcome is not null)
                criteria["false"] = falseOutcome;
            if (trueOutcome is not null)
                criteria["true"] = trueOutcome;
        }

        var question = new JsonObject
        {
            ["type"] = "noul",
            ["instructions"] = definition.Instructions
        };
        if (criteria is not null)
            question["criteria"] = criteria;
        return new JevPreparedQuestion(
            question,
            QuestionType.Noul,
            [],
            []);
    }

}

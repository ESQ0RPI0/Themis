using System.Runtime.CompilerServices;
using System.Text.Json;
using Themis.Common.Answers;
using Themis.Common;
using Themis.Common.Interfaces;
using Themis.Common.Requests;

namespace Themis.Evaluation;

/// <summary>Reads versioned evaluation cases from a line-delimited JSON stream.</summary>
public static class DecisionEvaluationJsonl
{
    /// <summary>Reads versioned cases using Themis' default JSON settings.</summary>
    /// <param name="reader">Text reader for the JSONL dataset.</param>
    /// <param name="cancellationToken">Token used to cancel reading.</param>
    /// <returns>Validated cases in file order.</returns>
    public static IAsyncEnumerable<DecisionEvaluationCase> ReadAsync(
        TextReader reader,
        CancellationToken cancellationToken = default) =>
        ReadAsync(reader, JsonWrapper.ForDefaults(System.Text.Json.JsonSerializerDefaults.Web), cancellationToken);

    /// <summary>Reads non-empty lines as independently validated evaluation cases.</summary>
    /// <param name="reader">Text reader for the JSONL dataset.</param>
    /// <param name="json">JSON wrapper used to deserialize each record.</param>
    /// <param name="cancellationToken">Token used to cancel reading.</param>
    /// <returns>Validated cases in file order.</returns>
    public static async IAsyncEnumerable<DecisionEvaluationCase> ReadAsync(
        TextReader reader,
        IJsonWrapper json,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(json);
        var lineNumber = 0;
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            lineNumber++;
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line))
                continue;
            yield return ParseLine(line, lineNumber, json);
        }
    }

    /// <summary>Validates every non-empty JSONL record and returns privacy-safe aggregate findings.</summary>
    /// <param name="reader">Text reader for the JSONL dataset.</param>
    /// <param name="cancellationToken">Token used to cancel reading.</param>
    /// <returns>A preflight report containing line-level validation errors and aggregate counts.</returns>
    public static Task<DecisionEvaluationPreflightReport> PreflightAsync(
        TextReader reader,
        CancellationToken cancellationToken = default) =>
        PreflightAsync(reader, JsonWrapper.ForDefaults(JsonSerializerDefaults.Web), cancellationToken);

    /// <summary>Validates every non-empty JSONL record using the selected JSON settings.</summary>
    /// <param name="reader">Text reader for the JSONL dataset.</param>
    /// <param name="json">JSON wrapper used to deserialize each record.</param>
    /// <param name="cancellationToken">Token used to cancel reading.</param>
    /// <returns>A preflight report containing line-level validation errors and aggregate counts.</returns>
    public static async Task<DecisionEvaluationPreflightReport> PreflightAsync(
        TextReader reader,
        IJsonWrapper json,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(json);
        var lineNumber = 0;
        var totalCaseCount = 0;
        var validCaseCount = 0;
        var errors = new List<DecisionEvaluationPreflightError>();
        var questionKinds = new Dictionary<string, int>(StringComparer.Ordinal);
        var missingRequiredValues = new Dictionary<string, int>(StringComparer.Ordinal);
        var questions = new Dictionary<string, QuestionAccumulator>(StringComparer.Ordinal);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            lineNumber++;
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line))
                continue;

            totalCaseCount++;
            CountMissingRequiredValues(line, missingRequiredValues);
            try
            {
                var evaluationCase = ParseLine(line, lineNumber, json);
                ValidateForPreflight(evaluationCase);
                validCaseCount++;
                Aggregate(evaluationCase, questionKinds, questions);
            }
            catch (Exception exception) when (exception is
                InvalidDataException or
                ArgumentException or
                JsonException or
                NotSupportedException)
            {
                errors.Add(new(lineNumber, ToSafeErrorMessage(exception)));
            }
        }

        var questionReports = questions
            .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
            .Select(static (pair, index) => pair.Value.ToReport($"question-{index + 1}"))
            .ToArray();
        return new(
            totalCaseCount,
            validCaseCount,
            totalCaseCount - validCaseCount,
            errors,
            new Dictionary<string, int>(questionKinds, StringComparer.Ordinal),
            new Dictionary<string, int>(missingRequiredValues, StringComparer.Ordinal),
            questionReports);
    }

    private static DecisionEvaluationCase ParseLine(string line, int lineNumber, IJsonWrapper json)
    {
        DecisionEvaluationCase evaluationCase;
        try
        {
            evaluationCase = json.Deserialize<DecisionEvaluationCase>(line);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw new InvalidDataException($"Evaluation dataset line {lineNumber} is invalid JSON.", exception);
        }

        try
        {
            evaluationCase.Validate();
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException(
                $"Evaluation dataset line {lineNumber} is invalid: {exception.Message}",
                exception);
        }

        return evaluationCase;
    }

    private static void CountMissingRequiredValues(
        string line,
        IDictionary<string, int> missingRequiredValues)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            if (document.RootElement.ValueKind is not JsonValueKind.Object)
            {
                foreach (var propertyName in RequiredRootProperties)
                    Increment(missingRequiredValues, propertyName);
                return;
            }

            foreach (var propertyName in RequiredRootProperties)
            {
                if (!TryGetProperty(
                        document.RootElement,
                        propertyName,
                        StringComparison.OrdinalIgnoreCase,
                        out var value) ||
                    value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
                    value.ValueKind is JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()))
                {
                    Increment(missingRequiredValues, propertyName);
                }
            }
        }
        catch (JsonException)
        {
            // Syntax errors are reported independently without deriving schema information.
        }
    }

    private static void ValidateForPreflight(DecisionEvaluationCase evaluationCase)
    {
        var request = new DecisionRequest(
            evaluationCase.State,
            evaluationCase.CentralQuestion,
            evaluationCase.Questions,
            task: evaluationCase.Task,
            lang: evaluationCase.Language,
            extras: evaluationCase.Extras);
        request.ValidateEnvelope();
        foreach (var answer in evaluationCase.ConfirmedAnswers.Values)
        {
            if (!DecisionEvaluationAnswerValidator.IsValid(answer))
                throw new InvalidDataException("Case contains an invalid confirmed answer.");
        }
    }

    private static void Aggregate(
        DecisionEvaluationCase evaluationCase,
        IDictionary<string, int> questionKinds,
        IDictionary<string, QuestionAccumulator> questions)
    {
        foreach (var (questionId, definition) in evaluationCase.Questions)
        {
            var kind = ToKind(definition.Type);
            Increment(questionKinds, kind);
            if (!questions.TryGetValue(questionId, out var accumulator))
                questions.Add(questionId, accumulator = new());
            accumulator.Add(kind, GetAnswerClass(evaluationCase.ConfirmedAnswers[questionId]));
        }
    }

    private static string GetAnswerClass(DecisionAnswer answer) =>
        answer switch
        {
            ChoiceAnswer choice => choice.Choice,
            ScoreAnswer score when double.IsFinite(score.Score) &&
                                   score.Score == Math.Truncate(score.Score) &&
                                   score.Score >= 0 &&
                                   score.Score < score.Legend.Count =>
                score.Legend[(int)score.Score],
            ScoreAnswer => "<invalid-score>",
            NoulAnswer noul => noul.Noul >= 0.5 ? "true" : "false",
            _ => "<unknown>"
        };

    private static string ToKind(QuestionType type) =>
        type switch
        {
            QuestionType.Choice => "choice",
            QuestionType.Score => "score",
            QuestionType.Noul => "noul",
            _ => "unknown"
        };

    private static string ToSafeErrorMessage(Exception exception)
    {
        if (exception is InvalidDataException && exception.Message.Contains("invalid JSON", StringComparison.Ordinal))
            return "Invalid JSON.";
        if (exception is JsonException or NotSupportedException)
            return "Case could not be deserialized.";
        return "Case failed validation.";
    }

    private static bool TryGetProperty(
        JsonElement element,
        string propertyName,
        StringComparison comparison,
        out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
        if (!property.Name.Equals(propertyName, comparison))
            continue;

        value = property.Value;
        return true;
        }

        value = default;
        return false;
    }

    private static void Increment(IDictionary<string, int> counts, string key) =>
        counts[key] = counts.TryGetValue(key, out var count) ? count + 1 : 1;

    private static readonly string[] RequiredRootProperties =
    [
        "version",
        "state",
        "centralQuestion",
        "questions",
        "confirmedAnswers"
    ];

    private sealed class QuestionAccumulator
    {
        private readonly Dictionary<string, int> _questionKinds = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _classFrequencies = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Kind, string Value), string> _classNames = [];

        public void Add(string questionKind, string classValue)
        {
            Increment(_questionKinds, questionKind);
            if (!_classNames.TryGetValue((questionKind, classValue), out var className))
            {
                className = $"{questionKind}-class-{_classNames.Count + 1}";
                _classNames.Add((questionKind, classValue), className);
            }

            Increment(_classFrequencies, className);
        }

        public DecisionEvaluationPreflightQuestion ToReport(string questionId) =>
            new(
                questionId,
                new Dictionary<string, int>(_questionKinds, StringComparer.Ordinal),
                new Dictionary<string, int>(_classFrequencies, StringComparer.Ordinal));
    }
}

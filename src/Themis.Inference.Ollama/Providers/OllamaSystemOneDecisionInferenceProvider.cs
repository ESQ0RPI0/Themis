using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using OllamaSharp;
using OllamaSharp.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Inference.Providers;

/// <summary>Runs typed decision inference through Ollama's System One API.</summary>
public sealed class OllamaSystemOneDecisionInferenceProvider : IDecisionInferenceProvider
{
    private const double ProbabilityTolerance = 0.001;
    private const int MaximumQuestions = 64;
    private const int MaximumScoreCriteria = 10;
    private const int MaximumChoiceCriteria = 255;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _httpClientName;
    private readonly ILogger<OllamaSystemOneDecisionInferenceProvider> _logger;

    /// <summary>Creates a provider that uses the configured Ollama HTTP client factory.</summary>
    /// <param name="httpClientFactory">Factory that creates the named Ollama System One client.</param>
    /// <param name="logger">Optional logger for System One request events.</param>
    public OllamaSystemOneDecisionInferenceProvider(
        IHttpClientFactory httpClientFactory,
        ILogger<OllamaSystemOneDecisionInferenceProvider>? logger = null)
        : this(httpClientFactory, logger, nameof(OllamaSystemOneDecisionInferenceProvider))
    {
    }

    internal OllamaSystemOneDecisionInferenceProvider(
        IHttpClientFactory httpClientFactory,
        ILogger<OllamaSystemOneDecisionInferenceProvider>? logger,
        string httpClientName)
    {
        _httpClientFactory = httpClientFactory
            ?? throw new ArgumentNullException(nameof(httpClientFactory));
        ArgumentException.ThrowIfNullOrWhiteSpace(httpClientName);
        _httpClientName = httpClientName;
        _logger = logger ?? NullLogger<OllamaSystemOneDecisionInferenceProvider>.Instance;
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        request.ValidateEnvelope();
        if (request.Questions.Count > MaximumQuestions)
            throw new ArgumentException(
                $"Ollama System One accepts between 1 and {MaximumQuestions} questions per request.",
                nameof(request));

        var preparedQuestions = new Dictionary<string, PreparedQuestion>(StringComparer.Ordinal);
        foreach (var (questionId, definition) in request.Questions)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(questionId);
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentException.ThrowIfNullOrWhiteSpace(definition.Instructions);
            preparedQuestions.Add(questionId, PrepareQuestion(definition));
        }

        var systemOneRequest = new SystemOneRequest
        {
            Model = model,
            State = CreateStateEnvelope(request),
            Questions = preparedQuestions.ToDictionary(
                static pair => pair.Key,
                static pair => pair.Value.Question,
                StringComparer.Ordinal)
        };

        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var httpClient = _httpClientFactory.CreateClient(_httpClientName);
            var ollamaClient = new OllamaApiClient(httpClient, model);
            var response = await ollamaClient.SystemOneAsync(systemOneRequest, cancellationToken)
                .ConfigureAwait(false);
            var answers = MapAnswers(preparedQuestions, response.Answers);
            var usage = response.Usage
                ?? throw new InvalidDataException("The Ollama System One response did not contain usage data.");
            stopwatch.Stop();
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Ollama System One inference completed for {ModelId} with {QuestionCount} questions and {InputTokens}/{OutputTokens} tokens in {LatencyMilliseconds} ms",
                    string.IsNullOrWhiteSpace(response.Model) ? model : response.Model,
                    request.Questions.Count,
                    usage.InputTokens,
                    usage.OutputTokens,
                    stopwatch.Elapsed.TotalMilliseconds);

            return new DecisionResponse(
                answers,
                string.IsNullOrWhiteSpace(response.Model) ? model : response.Model,
                new DecisionUsage(
                    usage.InputTokens,
                    request.Questions.Count,
                    stopwatch.Elapsed.TotalMilliseconds,
                    usage.OutputTokens));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Ollama System One inference failed for {ModelId} with {QuestionCount} questions",
                model,
                request.Questions.Count);
            throw;
        }
    }

    private static Dictionary<string, object?> CreateStateEnvelope(DecisionRequest request)
    {
        var extras = new Dictionary<string, object?>(StringComparer.Ordinal);
        var themisExtras = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["schemaVersion"] = 1,
            ["centralQuestion"] = request.CentralQuestion
        };

        if (request.Extras is { ValueKind: JsonValueKind.Object } requestExtras)
        {
            foreach (var property in requestExtras.EnumerateObject())
            {
                if (property.NameEquals("themis"))
                {
                    foreach (var themisProperty in property.Value.EnumerateObject())
                    {
                        if (themisProperty.NameEquals("centralQuestion") ||
                            themisProperty.NameEquals("schemaVersion"))
                        {
                            continue;
                        }

                        themisExtras[themisProperty.Name] = themisProperty.Value.Clone();
                    }

                    continue;
                }

                extras[property.Name] = property.Value.Clone();
            }
        }

        extras["themis"] = themisExtras;
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["state"] = request.State,
            ["extras"] = extras
        };
    }

    private static PreparedQuestion PrepareQuestion(QuestionDefinition definition) =>
        definition.Type switch
        {
            QuestionType.Choice => PrepareChoiceQuestion(definition),
            QuestionType.Score => PrepareScoreQuestion(definition),
            QuestionType.Noul => PrepareNoulQuestion(definition),
            _ => throw new InvalidDataException($"Question type '{definition.Type}' is not supported by System One.")
        };

    private static PreparedQuestion PrepareChoiceQuestion(QuestionDefinition definition)
    {
        if (definition.Criteria.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException("Choice criteria must be a JSON object.");

        var criteria = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var property in definition.Criteria.EnumerateObject())
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(property.Name);
            var description = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Null => null,
                _ => throw new InvalidDataException(
                    $"Choice criterion '{property.Name}' must have a string or null description.")
            };
            if (!criteria.TryAdd(property.Name, description))
                throw new InvalidDataException($"Choice criterion '{property.Name}' is duplicated.");
        }

        if (criteria.Count is < 2 or > MaximumChoiceCriteria)
            throw new InvalidDataException(
                $"System One choice questions require between 2 and {MaximumChoiceCriteria} criteria.");

        return new PreparedQuestion(
            new SystemOneChoiceQuestion
            {
                Instructions = definition.Instructions,
                Criteria = criteria
            },
            QuestionType.Choice,
            criteria.Keys.ToArray(),
            null);
    }

    private static PreparedQuestion PrepareScoreQuestion(QuestionDefinition definition)
    {
        var labels = new List<string>();
        var descriptions = new List<string>();
        switch (definition.Criteria.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var criterion in definition.Criteria.EnumerateArray())
                {
                    if (criterion.ValueKind is not JsonValueKind.String)
                        throw new InvalidDataException("Score criteria arrays must contain only strings.");
                    var description = criterion.GetString();
                    ArgumentException.ThrowIfNullOrWhiteSpace(description);
                    labels.Add(description);
                    descriptions.Add(description);
                }
                break;
            case JsonValueKind.Object:
                foreach (var criterion in definition.Criteria.EnumerateObject())
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(criterion.Name);
                    var description = criterion.Value.ValueKind switch
                    {
                        JsonValueKind.String => criterion.Value.GetString(),
                        JsonValueKind.Null => criterion.Name,
                        _ => throw new InvalidDataException(
                            $"Score criterion '{criterion.Name}' must have a string or null description.")
                    };
                    ArgumentException.ThrowIfNullOrWhiteSpace(description);
                    if (labels.Contains(criterion.Name, StringComparer.Ordinal))
                        throw new InvalidDataException($"Score criterion '{criterion.Name}' is duplicated.");
                    labels.Add(criterion.Name);
                    descriptions.Add(description);
                }
                break;
            default:
                throw new InvalidDataException("Score criteria must be a JSON array or object.");
        }

        if (labels.Count is < 2 or > MaximumScoreCriteria)
            throw new InvalidDataException(
                $"System One score questions require between 2 and {MaximumScoreCriteria} criteria.");
        if (labels.Distinct(StringComparer.Ordinal).Count() != labels.Count)
            throw new InvalidDataException("Score criteria must have unique labels.");

        return new PreparedQuestion(
            new SystemOneScoreQuestion
            {
                Instructions = definition.Instructions,
                Criteria = descriptions
            },
            QuestionType.Score,
            labels,
            descriptions);
    }

    private static PreparedQuestion PrepareNoulQuestion(QuestionDefinition definition)
    {
        SystemOneNoulCriteria? criteria = null;
        if (definition.Criteria.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null)
        {
            if (definition.Criteria.ValueKind is not JsonValueKind.Object)
                throw new InvalidDataException("Noul criteria must be a JSON object when supplied.");

            string? no = null;
            string? yes = null;
            var seenCriteria = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in definition.Criteria.EnumerateObject())
            {
                if (!seenCriteria.Add(property.Name))
                    throw new InvalidDataException($"Noul criterion '{property.Name}' is duplicated.");
                var description = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString(),
                    _ => throw new InvalidDataException(
                        $"Noul criterion '{property.Name}' must have a string description.")
                };
                switch (property.Name)
                {
                    case "false":
                        no = description;
                        break;
                    case "true":
                        yes = description;
                        break;
                    default:
                        throw new InvalidDataException(
                            $"Noul criterion '{property.Name}' must be 'false' or 'true'.");
                }
            }

            criteria = new SystemOneNoulCriteria { No = no, Yes = yes };
        }

        return new PreparedQuestion(
            new SystemOneNoulQuestion
            {
                Instructions = definition.Instructions,
                Criteria = criteria
            },
            QuestionType.Noul,
            null,
            null);
    }

    private static Dictionary<string, DecisionAnswer> MapAnswers(
        IReadOnlyDictionary<string, PreparedQuestion> questions,
        Dictionary<string, SystemOneAnswer> responseAnswers)
    {
        ArgumentNullException.ThrowIfNull(responseAnswers);
        if (responseAnswers.Count != questions.Count)
            throw new InvalidDataException(
                $"Ollama System One returned {responseAnswers.Count} answers for {questions.Count} questions.");

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (questionId, question) in questions)
        {
            if (!responseAnswers.TryGetValue(questionId, out var response))
                throw new InvalidDataException($"Ollama System One omitted answer '{questionId}'.");

            DecisionAnswer answer = (question.Type, response) switch
            {
                (QuestionType.Choice, SystemOneChoiceAnswer choice) =>
                    MapChoiceAnswer(questionId, question, choice),
                (QuestionType.Score, SystemOneScoreAnswer score) =>
                    MapScoreAnswer(questionId, question, score),
                (QuestionType.Noul, SystemOneNoulAnswer noul) =>
                    MapNoulAnswer(questionId, noul),
                _ => throw new InvalidDataException(
                    $"Ollama System One returned an incompatible answer type for question '{questionId}'.")
            };
            answers.Add(questionId, answer);
        }

        return answers;
    }

    private static ChoiceAnswer MapChoiceAnswer(
        string questionId,
        PreparedQuestion question,
        SystemOneChoiceAnswer response)
    {
        var labels = question.Labels
            ?? throw new InvalidDataException($"Choice labels for '{questionId}' were not initialized.");
        var probabilities = MapLabelProbabilities(questionId, labels, response.Probabilities);
        if (string.IsNullOrWhiteSpace(response.Choice) ||
            !probabilities.TryGetValue(response.Choice, out var confidence))
        {
            throw new InvalidDataException(
                $"Ollama System One returned an unknown choice for question '{questionId}'.");
        }

        return new ChoiceAnswer(response.Choice, probabilities, confidence);
    }

    private static ScoreAnswer MapScoreAnswer(
        string questionId,
        PreparedQuestion question,
        SystemOneScoreAnswer response)
    {
        var labels = question.Labels
            ?? throw new InvalidDataException($"Score labels for '{questionId}' were not initialized.");
        var descriptions = question.Descriptions
            ?? throw new InvalidDataException($"Score descriptions for '{questionId}' were not initialized.");
        if (response.Legend is null || response.Legend.Count != labels.Count)
            throw new InvalidDataException($"Ollama System One returned an invalid score legend for '{questionId}'.");
        if (!double.IsFinite(response.Score) || response.Score < 0 || response.Score > labels.Count - 1)
            throw new InvalidDataException($"Ollama System One returned an invalid expected score for '{questionId}'.");

        var indexedProbabilities = response.Probabilities
            ?? throw new InvalidDataException($"Ollama System One returned no score probabilities for '{questionId}'.");
        var probabilities = new Dictionary<string, double>(StringComparer.Ordinal);
        var selectedIndex = 0;
        for (var index = 0; index < labels.Count; index++)
        {
            var key = index.ToString(CultureInfo.InvariantCulture);
            if (!response.Legend.TryGetValue(key, out var description) ||
                !string.Equals(description, descriptions[index], StringComparison.Ordinal) ||
                !indexedProbabilities.TryGetValue(key, out var probability))
            {
                throw new InvalidDataException(
                    $"Ollama System One returned an incomplete score result for '{questionId}'.");
            }
            ValidateProbability(probability, questionId);
            probabilities.Add(labels[index], probability);
            if (probability > probabilities[labels[selectedIndex]])
                selectedIndex = index;
        }
        if (indexedProbabilities.Count != labels.Count)
            throw new InvalidDataException(
                $"Ollama System One returned an unexpected number of score probabilities for '{questionId}'.");

        ValidateDistribution(probabilities, questionId);
        var expectedScore = probabilities
            .Select((probability, index) => probability.Value * index)
            .Sum();
        if (Math.Abs(response.Score - expectedScore) > ProbabilityTolerance)
            throw new InvalidDataException(
                $"Ollama System One returned an invalid expected score for '{questionId}'.");

        var selectedLabel = labels[selectedIndex];
        return new ScoreAnswer(
            selectedIndex,
            response.Score,
            probabilities,
            labels,
            probabilities[selectedLabel]);
    }

    private static NoulAnswer MapNoulAnswer(string questionId, SystemOneNoulAnswer response)
    {
        var probability = response.Noul;
        ValidateProbability(probability, questionId);
        return new NoulAnswer(
            probability,
            probability,
            Math.Max(probability, 1 - probability));
    }

    private static Dictionary<string, double> MapLabelProbabilities(
        string questionId,
        IReadOnlyList<string> labels,
        Dictionary<string, double> responseProbabilities)
    {
        ArgumentNullException.ThrowIfNull(responseProbabilities);
        if (responseProbabilities.Count != labels.Count)
            throw new InvalidDataException(
                $"Ollama System One returned an unexpected number of probabilities for '{questionId}'.");

        var probabilities = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var label in labels)
        {
            if (!responseProbabilities.TryGetValue(label, out var probability))
                throw new InvalidDataException(
                    $"Ollama System One omitted probability for '{label}' in question '{questionId}'.");
            ValidateProbability(probability, questionId);
            probabilities.Add(label, probability);
        }

        ValidateDistribution(probabilities, questionId);
        return probabilities;
    }

    private static void ValidateDistribution(
        IReadOnlyDictionary<string, double> probabilities,
        string questionId)
    {
        if (Math.Abs(probabilities.Values.Sum() - 1d) > ProbabilityTolerance)
            throw new InvalidDataException(
                $"Ollama System One probabilities for question '{questionId}' must sum to one.");
    }

    private static void ValidateProbability(double probability, string questionId)
    {
        if (!double.IsFinite(probability) || probability is < 0 or > 1)
            throw new InvalidDataException(
                $"Ollama System One returned an invalid probability for question '{questionId}'.");
    }

    private sealed record PreparedQuestion(
        SystemOneQuestion Question,
        QuestionType Type,
        IReadOnlyList<string>? Labels,
        IReadOnlyList<string>? Descriptions);
}

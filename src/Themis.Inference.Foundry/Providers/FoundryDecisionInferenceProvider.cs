using Azure.AI.Extensions.OpenAI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Inference.Foundry.Providers;

/// <summary>Runs typed Themis decisions through a remote Microsoft Foundry model.</summary>
public sealed class FoundryDecisionInferenceProvider : IDecisionInferenceProvider
{
    private readonly IFoundryResponsesClient _client;
    private readonly ILogger<FoundryDecisionInferenceProvider> _logger;
    private readonly bool _treatMafSystemMessagesAsInstructions;

    /// <summary>Creates a provider that calls the configured Foundry Responses API client.</summary>
    /// <param name="client">Client for remote model responses.</param>
    /// <param name="logger">Optional logger for request lifecycle events.</param>
    public FoundryDecisionInferenceProvider(
        ProjectResponsesClient client,
        ILogger<FoundryDecisionInferenceProvider>? logger = null)
        : this(new FoundryResponsesClient(client), logger)
    {
    }

    internal FoundryDecisionInferenceProvider(
        IFoundryResponsesClient client,
        ILogger<FoundryDecisionInferenceProvider>? logger = null,
        bool treatMafSystemMessagesAsInstructions = true)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _logger = logger ?? NullLogger<FoundryDecisionInferenceProvider>.Instance;
        _treatMafSystemMessagesAsInstructions = treatMafSystemMessagesAsInstructions;
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        request.Validate();
        cancellationToken.ThrowIfCancellationRequested();

        if (_treatMafSystemMessagesAsInstructions)
            ValidateMafExtras(request.Extras);
        var questions = DecisionInferenceResponseContract.PrepareQuestions(request);
        var requestJson = WriteRequest(request, _treatMafSystemMessagesAsInstructions);
        var schemaJson = DecisionInferenceResponseContract.CreateResponseSchemaJson(questions);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var response = await _client.CompleteAsync(
                model,
                requestJson,
                schemaJson,
                cancellationToken).ConfigureAwait(false);
            var answers = DecisionInferenceResponseContract.ParseAnswers(response.OutputText, questions);
            stopwatch.Stop();
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Foundry decision inference completed for {ModelId} with {QuestionCount} questions and {InputTokens}/{OutputTokens} tokens in {LatencyMilliseconds} ms",
                    string.IsNullOrWhiteSpace(response.Model) ? model : response.Model,
                    questions.Count,
                    response.InputTokens,
                    response.OutputTokens,
                    stopwatch.Elapsed.TotalMilliseconds);

            return new DecisionResponse(
                answers,
                string.IsNullOrWhiteSpace(response.Model) ? model : response.Model,
                new DecisionUsage(
                    response.InputTokens,
                    questions.Count,
                    stopwatch.Elapsed.TotalMilliseconds,
                    response.OutputTokens));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Foundry decision inference failed for {ModelId} with {QuestionCount} questions",
                model,
                questions.Count);
            throw;
        }
    }

    private static void ValidateMafExtras(JsonElement? extras)
    {
        if (extras is not { ValueKind: JsonValueKind.Object } extrasObject)
            return;

        var hasMaf = false;
        foreach (var property in extrasObject.EnumerateObject())
        {
            if (!property.NameEquals("maf"))
                continue;
            if (hasMaf)
                throw new InvalidDataException("Request extras must not contain duplicate 'maf' properties.");
            hasMaf = true;
            if (property.Value.ValueKind is not JsonValueKind.Object)
                throw new InvalidDataException("Request extras 'maf' value must be a JSON object.");

            var hasSystemMessages = false;
            foreach (var mafProperty in property.Value.EnumerateObject())
            {
                if (!mafProperty.NameEquals("systemMessages"))
                    continue;
                if (hasSystemMessages)
                    throw new InvalidDataException(
                        "Request extras 'maf.systemMessages' must not contain duplicate properties.");
                hasSystemMessages = true;
                if (mafProperty.Value.ValueKind is not JsonValueKind.Array)
                    throw new InvalidDataException(
                        "Request extras 'maf.systemMessages' must be an array of strings.");

                foreach (var message in mafProperty.Value.EnumerateArray())
                {
                    if (message.ValueKind is not JsonValueKind.String)
                        throw new InvalidDataException(
                            "Request extras 'maf.systemMessages' must be an array of strings.");
                }
            }
        }
    }

    private static string WriteRequest(
        DecisionRequest request,
        bool treatMafSystemMessagesAsInstructions)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("state");
            request.State.WriteTo(writer);
            writer.WriteString("centralQuestion", request.CentralQuestion);
            writer.WritePropertyName("questions");
            writer.WriteStartObject();
            foreach (var (questionId, definition) in request.Questions)
            {
                writer.WritePropertyName(questionId);
                writer.WriteStartObject();
                writer.WriteString("type", ToQuestionTypeName(definition.Type));
                writer.WriteString("instructions", definition.Instructions);
                if (definition.Criteria.ValueKind is not JsonValueKind.Undefined)
                {
                    writer.WritePropertyName("criteria");
                    definition.Criteria.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            writer.WriteEndObject();

            if (request.Extras is { ValueKind: not JsonValueKind.Null } extras)
            {
                writer.WritePropertyName("extras");
                if (treatMafSystemMessagesAsInstructions)
                    extras.WriteTo(writer);
                else
                    WriteExtrasWithoutMafSystemMessages(writer, extras);
            }
            if (request.Task is not null)
                writer.WriteString("task", request.Task);
            if (request.Language is not null)
                writer.WriteString("lang", request.Language);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteExtrasWithoutMafSystemMessages(
        Utf8JsonWriter writer,
        JsonElement extras)
    {
        writer.WriteStartObject();
        foreach (var extra in extras.EnumerateObject())
        {
            writer.WritePropertyName(extra.Name);
            if (!extra.NameEquals("maf") || extra.Value.ValueKind is not JsonValueKind.Object)
            {
                extra.Value.WriteTo(writer);
                continue;
            }

            writer.WriteStartObject();
            foreach (var mafProperty in extra.Value.EnumerateObject())
            {
                if (!mafProperty.NameEquals("systemMessages"))
                    mafProperty.WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        writer.WriteEndObject();
    }

    private static string ToQuestionTypeName(QuestionType type) =>
        type switch
        {
            QuestionType.Choice => "choice",
            QuestionType.Score => "score",
            QuestionType.Noul => "noul",
            _ => throw new InvalidDataException($"Question type '{type}' is not supported by Foundry decision inference.")
        };
}

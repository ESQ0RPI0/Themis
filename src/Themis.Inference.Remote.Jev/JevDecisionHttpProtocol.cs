using System.Net.Http.Json;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Remote.Http;
using Themis.Inference.Remote.Jev.Mappers;

namespace Themis.Inference.Remote.Jev;

/// <summary>Maps Jev System One requests and responses for the shared remote HTTP provider.</summary>
internal sealed class JevDecisionHttpProtocol : IRemoteDecisionHttpProtocol
{
    /// <inheritdoc />
    public HttpRequestMessage CreateRequest(
        DecisionRequest request,
        string model)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (request.State.ValueKind is JsonValueKind.Undefined)
            throw new ArgumentException("The decision request state must be a JSON value.", nameof(request));
        if (request.Questions.Count == 0)
            throw new ArgumentException("The decision request must contain at least one question.", nameof(request));

        return new HttpRequestMessage(HttpMethod.Post, "v1/systemone")
        {
            Content = JsonContent.Create(JevDecisionQuestionMapper.CreateRequestBody(request, model))
        };
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> ReadResponseAsync(
        DecisionRequest request,
        string model,
        HttpResponseMessage response,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(response);
        cancellationToken.ThrowIfCancellationRequested();

        JsonDocument document;
        try
        {
            await using var stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            document = await JsonDocument.ParseAsync(
                stream,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Jev returned invalid JSON.", exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind is not JsonValueKind.Object)
                throw new InvalidDataException("Jev returned an invalid response.");

            var preparedQuestions = JevDecisionQuestionMapper.Map(request);
            var answers = JevDecisionAnswerMapper.Map(
                preparedQuestions,
                ReadRequiredObject(root, "answers"));
            var usage = ReadRequiredObject(root, "usage");
            var inputTokens = ReadOptionalTokenCount(usage, "input_tokens") ?? 0;
            var outputTokens = ReadOptionalTokenCount(usage, "output_tokens");
            var returnedModel = ReadOptionalString(root, "model");
            var responseModel = string.IsNullOrWhiteSpace(returnedModel) ? model : returnedModel;

            return new DecisionResponse(
                answers,
                responseModel,
                new DecisionUsage(
                    inputTokens,
                    request.Questions.Count,
                    OutputTokens: outputTokens));
        }
    }

    private static JsonElement ReadRequiredObject(JsonElement parent, string name)
    {
        if (parent.ValueKind is not JsonValueKind.Object ||
            !parent.TryGetProperty(name, out var value) ||
            value.ValueKind is not JsonValueKind.Object)
        {
            throw new InvalidDataException($"Jev returned an invalid '{name}' object.");
        }

        return value;
    }

    private static string? ReadOptionalString(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) ||
            value.ValueKind is JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind is not JsonValueKind.String)
            throw new InvalidDataException($"Jev returned an invalid '{name}' value.");
        return value.GetString();
    }

    private static int? ReadOptionalTokenCount(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) ||
            value.ValueKind is JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind is not JsonValueKind.Number ||
            !value.TryGetInt32(out var count) ||
            count < 0)
        {
            throw new InvalidDataException($"Jev returned an invalid '{name}' token count.");
        }

        return count;
    }
}

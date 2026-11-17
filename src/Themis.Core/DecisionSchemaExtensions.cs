using System.Text.Json;
using Themis.Common;
using Themis.Common.Exceptions;
using Themis.Common.Interfaces;
using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Core;

/// <summary>Provides typed extensions for the existing decision-router contract.</summary>
public static class DecisionSchemaExtensions
{
    /// <summary>Runs a hand-written schema through the existing dynamic router and maps its response.</summary>
    /// <typeparam name="TSchema">Application-owned schema and result type.</typeparam>
    /// <typeparam name="TInput">Application-owned state type.</typeparam>
    /// <param name="router">Decision router used to perform inference.</param>
    /// <param name="context">Typed state and per-call routing values.</param>
    /// <param name="jsonWrapper">Optional JSON serializer; the default uses web JSON settings.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <param name="jsonSerializerDefaults">JSON defaults used when no wrapper is supplied.</param>
    /// <returns>The schema's mapped result.</returns>
    public static async Task<TSchema> PredictSchemaAsync<TSchema, TInput>(
        this ThemisDecisionRouter router,
        DecisionSchemaContext<TInput> context,
        IJsonWrapper? jsonWrapper = null,
        CancellationToken cancellationToken = default,
        JsonSerializerDefaults jsonSerializerDefaults = JsonSerializerDefaults.Web)
        where TSchema : IDecisionSchema<TSchema, TInput>
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(context);

        var json = jsonWrapper ?? JsonWrapper.ForDefaults(jsonSerializerDefaults);
        var state = SerializeToElement(json, context.State);
        JsonElement? extras = context.Extras is null
            ? null
            : SerializeToElement(json, context.Extras);
        var request = new DecisionRequest(
            state,
            TSchema.CentralQuestion,
            TSchema.Questions,
            context.Model,
            context.Task,
            context.Language,
            extras);
        DecisionResponse response = context.ProviderKey is null
            ? await router.PredictAsync(request, cancellationToken).ConfigureAwait(false)
            : await router.PredictRoutedAsync(
                new RouteRequest(request, context.ProviderKey),
                cancellationToken).ConfigureAwait(false);
        return TSchema.MapResponse(response);
    }

    /// <summary>Runs a hand-written schema with a positional cancellation token and default JSON settings.</summary>
    /// <typeparam name="TSchema">Application-owned schema and result type.</typeparam>
    /// <typeparam name="TInput">Application-owned state type.</typeparam>
    /// <param name="router">Decision router used to perform inference.</param>
    /// <param name="context">Typed state and per-call routing values.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The schema's mapped result.</returns>
    public static Task<TSchema> PredictSchemaAsync<TSchema, TInput>(
        this ThemisDecisionRouter router,
        DecisionSchemaContext<TInput> context,
        CancellationToken cancellationToken)
        where TSchema : IDecisionSchema<TSchema, TInput> =>
        PredictSchemaAsync<TSchema, TInput>(router, context, null, cancellationToken);

    /// <summary>Gets a required typed answer or reports a schema mapping error.</summary>
    /// <typeparam name="TAnswer">Expected answer type.</typeparam>
    /// <param name="response">Inference response containing the answer.</param>
    /// <param name="questionId">Question identifier defined by the schema.</param>
    /// <returns>The typed answer for the requested question.</returns>
    public static TAnswer GetRequiredAnswer<TAnswer>(
        this DecisionResponse response,
        string questionId)
        where TAnswer : DecisionAnswer
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentException.ThrowIfNullOrWhiteSpace(questionId);
        if (!response.Answers.TryGetValue(questionId, out var answer) || answer is null)
            throw new ThemisMappingException(
                $"Decision response is missing the required answer for question '{questionId}'.");
        if (answer is not TAnswer typedAnswer)
            throw new ThemisMappingException(
                $"Answer for question '{questionId}' is {answer.GetType().Name}; expected {typeof(TAnswer).Name}.");
        return typedAnswer;
    }

    private static JsonElement SerializeToElement<T>(IJsonWrapper json, T value)
    {
        using var document = JsonDocument.Parse(json.Serialize(value));
        return document.RootElement.Clone();
    }

}

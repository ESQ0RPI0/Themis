using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Attributes;
using Rldc.Common.Interfaces;
using Rldc.Common.Requests;
using Rldc.Engine.Interfaces;
using Rldc.Engine.Mapping;

namespace Rldc.Engine;

/// <summary>Evaluates mapping checks and attribute-driven execution rules.</summary>
/// <typeparam name="TInput">Input model type processed by the service.</typeparam>
/// <param name="attributeInspector">Inspector used to read mapping behavior attributes.</param>
/// <param name="jsonWrapper">Serializer used to add accumulated answer state.</param>
internal sealed class RldcCommandService<TInput>(
    MappingAttributeInspector attributeInspector,
    IJsonWrapper jsonWrapper) : IRldcCommandService<TInput>
{
    private readonly MappingAttributeInspector _attributeInspector =
        attributeInspector ?? throw new ArgumentNullException(nameof(attributeInspector));
    private readonly IJsonWrapper _jsonWrapper = jsonWrapper ?? throw new ArgumentNullException(nameof(jsonWrapper));

    /// <inheritdoc />
    public int GetRepetitionCount(RldcMappedDecision<TInput> decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return _attributeInspector.GetRepetitionCount(decision.Member);
    }

    /// <inheritdoc />
    public DecisionRequest PrepareRequest(
        RldcMappedDecision<TInput> decision,
        TInput input,
        IReadOnlyList<DecisionAnswer> currentResults)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(currentResults);

        var request = decision.Contract.Request;
        if (!_attributeInspector.IncludesPreviousResults(input.GetType()))
            return request;

        var json = _jsonWrapper.Serialize(
            new AccumulatedState(request.State, Array.AsReadOnly(currentResults.ToArray())));
        using var document = JsonDocument.Parse(json);
        return request with { State = document.RootElement.Clone() };
    }

    /// <inheritdoc />
    public DecisionAnswer AggregateAnswers(RldcMappedDecision<TInput> decision, IReadOnlyList<DecisionAnswer> answers)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(answers);
        if (answers.Count == 0)
            throw new InvalidOperationException("At least one decision answer is required.");
        if (GetRepetitionCount(decision) == 1)
            return answers[0];
        if (answers.Any(static answer => answer is not ScoreAnswer))
            throw new InvalidOperationException("RepeatAndAverageAttribute requires every response to be a ScoreAnswer.");

        var scores = answers.Cast<ScoreAnswer>().ToArray();
        var first = scores[0];
        if (scores.Any(score => !score.Legend.SequenceEqual(first.Legend, StringComparer.Ordinal) ||
                                !score.Probabilities.Keys.ToHashSet(StringComparer.Ordinal)
                                    .SetEquals(first.Probabilities.Keys)))
        {
            throw new InvalidOperationException("Repeated score answers must have matching legends and probability keys.");
        }

        var probabilityAverages = first.Probabilities.Keys.ToDictionary(
            key => key,
            key => scores.Average(score => score.Probabilities[key]),
            StringComparer.Ordinal);
        return new ScoreAnswer(
            scores.Average(static score => score.Score),
            scores.Average(static score => score.ExpectedScore),
            probabilityAverages,
            first.Legend,
            scores.Average(static score => score.Confidence));
    }

    /// <inheritdoc />
    public async ValueTask<bool> CanHandleAsync(
        RldcMappedDecision<TInput> decision,
        IServiceProvider serviceProvider,
        IReadOnlyList<DecisionAnswer> currentResults,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(currentResults);
        cancellationToken.ThrowIfCancellationRequested();

        var shouldHandle = await decision.Contract.PreHandling(
            serviceProvider,
            Array.AsReadOnly(currentResults.ToArray()),
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return shouldHandle;
    }

    /// <inheritdoc />
    public async ValueTask<RldcCommandDirective> AfterHandleAsync(
        RldcMappedDecision<TInput> decision,
        RldcMappingResult<TInput> result,
        IServiceProvider serviceProvider,
        IReadOnlyList<DecisionAnswer> currentResults,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(currentResults);
        cancellationToken.ThrowIfCancellationRequested();

        var directive = await result.PostHandling(
            result,
            serviceProvider,
            Array.AsReadOnly(currentResults.ToArray()),
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateDirective(directive);
        return directive;
    }

    private static void ValidateDirective(RldcCommandDirective directive)
    {
        if (!Enum.IsDefined(directive))
            throw new InvalidOperationException($"Unknown command directive '{directive}'.");
    }

    private sealed record AccumulatedState(
        [property: JsonPropertyName("state")] JsonElement State,
        [property: JsonPropertyName("currentResults")] IReadOnlyList<DecisionAnswer> CurrentResults);
}

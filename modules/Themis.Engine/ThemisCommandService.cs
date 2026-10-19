using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Attributes;
using Themis.Common.Interfaces;
using Themis.Common.Requests;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;
using Themis.Common.Exceptions;

namespace Themis.Engine;

/// <summary>Evaluates mapping checks and attribute-driven execution rules.</summary>
/// <typeparam name="TInput">Input model type processed by the service.</typeparam>
/// <param name="attributeInspector">Inspector used to read mapping behavior attributes.</param>
/// <param name="jsonWrapper">Serializer used to add accumulated answer state.</param>
internal sealed class ThemisCommandService<TInput>(
    MappingAttributeInspector attributeInspector,
    IJsonWrapper jsonWrapper) : IThemisCommandService<TInput>
{
    private readonly MappingAttributeInspector _attributeInspector =
        attributeInspector ?? throw new ArgumentNullException(nameof(attributeInspector));
    private readonly IJsonWrapper _jsonWrapper = jsonWrapper ?? throw new ArgumentNullException(nameof(jsonWrapper));

    /// <inheritdoc />
    public int GetRepetitionCount(ThemisMappedDecision<TInput> decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return _attributeInspector.GetRepetitionCount(decision.Member);
    }

    /// <inheritdoc />
    public DecisionRequest PrepareRequest(
        ThemisMappedDecision<TInput> decision,
        TInput input,
        IReadOnlyList<DecisionAnswer> currentResults)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(currentResults);

        var request = decision.Contract.Request;
        if (!_attributeInspector.IncludesPreviousResults(input.GetType()))
            return request;

        return request with { Extras = AddCurrentResults(request.Extras, currentResults) };
    }

    /// <inheritdoc />
    public DecisionAnswer AggregateAnswers(ThemisMappedDecision<TInput> decision, IReadOnlyList<DecisionAnswer> answers)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(answers);
        if (answers.Count == 0)
            throw new ThemisMappingException("At least one decision answer is required.");
        if (GetRepetitionCount(decision) == 1)
            return answers[0];
        if (answers.Any(static answer => answer is not ScoreAnswer))
            throw new ThemisMappingException("RepeatAndAverageAttribute requires every response to be a ScoreAnswer.");

        var scores = answers.Cast<ScoreAnswer>().ToArray();
        var first = scores[0];
        if (scores.Any(score => !score.Legend.SequenceEqual(first.Legend, StringComparer.Ordinal) ||
                                !score.Probabilities.Keys.ToHashSet(StringComparer.Ordinal)
                                    .SetEquals(first.Probabilities.Keys)))
        {
            throw new ThemisMappingException("Repeated score answers must have matching legends and probability keys.");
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
        ThemisMappedDecision<TInput> decision,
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
    public async ValueTask<ThemisCommandDirective> AfterHandleAsync(
        ThemisMappedDecision<TInput> decision,
        ThemisMappingResult<TInput> result,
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

    private static void ValidateDirective(ThemisCommandDirective directive)
    {
        if (!Enum.IsDefined(directive))
            throw new ThemisMappingException($"Unknown command directive '{directive}'.");
    }

    private JsonElement AddCurrentResults(
        JsonElement? existingExtras,
        IReadOnlyList<DecisionAnswer> currentResults)
    {
        var extras = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (existingExtras is { ValueKind: JsonValueKind.Object } existing)
        {
            foreach (var property in existing.EnumerateObject())
            {
                if (property.NameEquals("rldc"))
                    continue;
                extras.Add(property.Name, property.Value.Clone());
            }
        }

        var themisExtras = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (existingExtras is { ValueKind: JsonValueKind.Object } existingRoot &&
            existingRoot.TryGetProperty("rldc", out var existingFrameworkExtras))
        {
            foreach (var property in existingFrameworkExtras.EnumerateObject())
            {
                if (property.NameEquals("currentResults"))
                    continue;
                themisExtras.Add(property.Name, property.Value.Clone());
            }
        }

        using var resultsDocument = JsonDocument.Parse(
            _jsonWrapper.Serialize(Array.AsReadOnly(currentResults.ToArray())));
        themisExtras["currentResults"] = resultsDocument.RootElement.Clone();
        using var themisDocument = JsonDocument.Parse(_jsonWrapper.Serialize(themisExtras));
        extras["rldc"] = themisDocument.RootElement.Clone();
        using var extrasDocument = JsonDocument.Parse(_jsonWrapper.Serialize(extras));
        return extrasDocument.RootElement.Clone();
    }
}

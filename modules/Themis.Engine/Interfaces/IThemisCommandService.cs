using Themis.Common;
using Themis.Common.Requests;
using Themis.Engine.Mapping;

namespace Themis.Engine.Interfaces;

/// <summary>Applies mapping checks that control whether mapped requests proceed through handling.</summary>
/// <typeparam name="TInput">Input model type associated with the mapping checks.</typeparam>
internal interface IThemisCommandService<TInput>
{
    /// <summary>Gets the repetition count enforced by the mapped member's attributes.</summary>
    /// <param name="decision">Mapped request whose target member controls repetition.</param>
    /// <returns>The number of times inference should be run.</returns>
    int GetRepetitionCount(ThemisMappedDecision<TInput> decision);

    /// <summary>Applies class-level answer-history behavior to a mapped request.</summary>
    /// <param name="decision">Mapped request to prepare.</param>
    /// <param name="input">Input used to inspect runtime class attributes.</param>
    /// <param name="currentResults">Answers already handled in the current processor call.</param>
    /// <returns>The request with applicable attribute-driven state.</returns>
    DecisionRequest PrepareRequest(
        ThemisMappedDecision<TInput> decision,
        TInput input,
        IReadOnlyList<DecisionAnswer> currentResults);

    /// <summary>Aggregates answers according to the mapped member's attributes.</summary>
    /// <param name="decision">Mapped request whose target member controls aggregation.</param>
    /// <param name="answers">Answers produced for this mapping.</param>
    /// <returns>The final answer for this mapping.</returns>
    DecisionAnswer AggregateAnswers(ThemisMappedDecision<TInput> decision, IReadOnlyList<DecisionAnswer> answers);

    /// <summary>Checks whether a mapped request should be sent to inference.</summary>
    /// <param name="decision">Mapped request and its scoped services.</param>
    /// <param name="serviceProvider">Provider from the active processing scope.</param>
    /// <param name="currentResults">Answers already handled in the current processor call.</param>
    /// <param name="cancellationToken">Token used to cancel the check.</param>
    /// <returns><see langword="true"/> when the request should proceed.</returns>
    ValueTask<bool> CanHandleAsync(
        ThemisMappedDecision<TInput> decision,
        IServiceProvider serviceProvider,
        IReadOnlyList<DecisionAnswer> currentResults,
        CancellationToken cancellationToken = default);

    /// <summary>Runs post-handling checks and returns their command directive.</summary>
    /// <param name="decision">Mapped request and its scoped services.</param>
    /// <param name="result">Result produced by inference.</param>
    /// <param name="serviceProvider">Provider from the active processing scope.</param>
    /// <param name="currentResults">Answers handled through the current response.</param>
    /// <param name="cancellationToken">Token used to cancel the check.</param>
    /// <returns>The directive controlling the current command sequence.</returns>
    ValueTask<ThemisCommandDirective> AfterHandleAsync(
        ThemisMappedDecision<TInput> decision,
        ThemisMappingResult<TInput> result,
        IServiceProvider serviceProvider,
        IReadOnlyList<DecisionAnswer> currentResults,
        CancellationToken cancellationToken = default);
}

using System.Reflection;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Common.Exceptions;

namespace Themis.Engine.Mapping;

/// <summary>Describes a model request, its answer projection, and its handling checks.</summary>
/// <typeparam name="TInput">Input model type associated with the contract.</typeparam>
public sealed class ThemisMappingContract<TInput>
{
    private readonly MemberInfo? _targetMember;
    private static readonly Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>
        DefaultPreHandling = static (_, _, _) => ValueTask.FromResult(true);
    private static readonly Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>
        DefaultPostHandling = static (_, _, _, _) => ValueTask.FromResult(ThemisCommandDirective.Continue);

    /// <summary>Creates a mapping contract.</summary>
    /// <param name="request">Decision request sent to the configured model.</param>
    /// <param name="answerKey">Key used to select the typed answer.</param>
    /// <param name="answerSelector">Optional projection that selects or creates the answer subtype.</param>
    /// <param name="preHandling">Optional check that decides whether the mapped request proceeds.</param>
    /// <param name="postHandling">Optional check invoked after each answer with scoped services and handled answers.</param>
    public ThemisMappingContract(
        DecisionRequest request,
        string answerKey,
        Func<DecisionResponse, DecisionAnswer>? answerSelector = null,
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>? preHandling = null,
        Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>? postHandling = null)
    {
        Request = request ?? throw new ArgumentNullException(nameof(request));
        ArgumentException.ThrowIfNullOrWhiteSpace(answerKey);
        AnswerKey = answerKey;
        AnswerSelector = answerSelector ?? (response =>
            response.Answers.TryGetValue(answerKey, out var answer)
                ? answer
                : throw new ThemisMappingException($"Response does not contain answer '{answerKey}'."));
        PreHandling = preHandling ?? DefaultPreHandling;
        PostHandling = postHandling ?? DefaultPostHandling;
    }

    /// <summary>Gets the decision request sent to the model.</summary>
    public DecisionRequest Request { get; }

    private ThemisMappingContract(ThemisMappingContract<TInput> source, MemberInfo targetMember)
        : this(
            source.Request,
            source.AnswerKey,
            source.AnswerSelector,
            source.PreHandling,
            source.PostHandling)
    {
        _targetMember = targetMember;
    }

    private ThemisMappingContract(
        ThemisMappingContract<TInput> source,
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>? preHandling,
        Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>? postHandling)
        : this(
            source.Request,
            source.AnswerKey,
            source.AnswerSelector,
            preHandling ?? source.PreHandling,
            postHandling ?? source.PostHandling)
    {
        _targetMember = source._targetMember;
    }

    /// <summary>Gets the property or field mapped to this decision request after profile binding.</summary>
    public MemberInfo TargetMember => _targetMember
        ?? throw new ThemisMappingException("The mapping contract has not been bound to a target member.");

    /// <summary>Gets the answer key used by the default answer selector.</summary>
    public string AnswerKey { get; }

    /// <summary>Gets the function that creates the mapped answer subtype from a response.</summary>
    public Func<DecisionResponse, DecisionAnswer> AnswerSelector { get; }

    /// <summary>Gets the optional check that decides whether this mapped request should be handled.</summary>
    public Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>> PreHandling { get; }

    /// <summary>Gets the optional check invoked after each answer is produced.</summary>
    public Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>> PostHandling { get; }

    /// <summary>Returns a copy bound to the member selected by the mapping profile.</summary>
    /// <param name="targetMember">Property or field mapped to this request.</param>
    /// <returns>The contract associated with the selected member.</returns>
    internal ThemisMappingContract<TInput> BindTargetMember(MemberInfo targetMember)
    {
        ArgumentNullException.ThrowIfNull(targetMember);
        if (_targetMember is not null && _targetMember != targetMember)
            throw new ThemisMappingException("A mapping contract cannot be rebound to a different member.");
        return new ThemisMappingContract<TInput>(this, targetMember);
    }

    internal ThemisMappingContract<TInput> WithHandling(
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>? preHandling,
        Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>? postHandling) =>
        new(this, preHandling, postHandling);
}

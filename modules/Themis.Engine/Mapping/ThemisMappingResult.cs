using System.Reflection;
using Themis.Common;
using Themis.Common.Responses;

namespace Themis.Engine.Mapping;

/// <summary>Contains the typed input, answer, response, and checks for a mapped request.</summary>
/// <typeparam name="TInput">Input model type associated with the result.</typeparam>
public sealed record ThemisMappingResult<TInput>
{
    private static readonly Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>
        DefaultPreHandling = static (_, _, _) => ValueTask.FromResult(true);
    private static readonly Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>
        DefaultPostHandling = static (_, _, _, _) => ValueTask.FromResult(ThemisCommandDirective.Continue);

    /// <summary>Creates a result for one mapped model request.</summary>
    /// <param name="input">Input object that produced the request.</param>
    /// <param name="member">Mapped input member.</param>
    /// <param name="response">Model response.</param>
    /// <param name="answer">Typed answer selected from the response.</param>
    /// <param name="preHandling">Check that decided whether the mapped request should be handled.</param>
    /// <param name="postHandling">Check invoked after each answer is produced.</param>
    public ThemisMappingResult(
        TInput input,
        MemberInfo member,
        DecisionResponse response,
        DecisionAnswer answer,
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>? preHandling = null,
        Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>? postHandling = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        Input = input;
        Member = member ?? throw new ArgumentNullException(nameof(member));
        Response = response ?? throw new ArgumentNullException(nameof(response));
        Answer = answer ?? throw new ArgumentNullException(nameof(answer));
        PreHandling = preHandling ?? DefaultPreHandling;
        PostHandling = postHandling ?? DefaultPostHandling;
    }

    /// <summary>Gets the input object that produced the request.</summary>
    public TInput Input { get; init; }

    /// <summary>Gets the mapped input member.</summary>
    public MemberInfo Member { get; init; }

    /// <summary>Gets the model response.</summary>
    public DecisionResponse Response { get; init; }

    /// <summary>Gets the typed answer selected from the response.</summary>
    public DecisionAnswer Answer { get; init; }

    /// <summary>Gets the check that decides whether this mapped request should be handled.</summary>
    public Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>> PreHandling { get; init; }

    /// <summary>Gets the check invoked after each answer is produced.</summary>
    public Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>> PostHandling { get; init; }

}

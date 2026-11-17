using Themis.Common;
using Themis.Common.Responses;

namespace Themis.Core;

/// <summary>Defines an application-owned fixed decision request and its response mapping.</summary>
/// <typeparam name="TSelf">The application result type implementing this contract.</typeparam>
/// <typeparam name="TInput">Application-owned state type supplied to inference.</typeparam>
public interface IDecisionSchema<TSelf, TInput>
    where TSelf : IDecisionSchema<TSelf, TInput>
{
    /// <summary>Gets the central question used for this schema.</summary>
    static abstract string CentralQuestion { get; }

    /// <summary>Gets the fixed questions used for this schema.</summary>
    static abstract IReadOnlyDictionary<string, QuestionDefinition> Questions { get; }

    /// <summary>Maps a provider response to the application-owned result type.</summary>
    /// <param name="response">Response produced by the router.</param>
    /// <returns>The typed application result.</returns>
    static abstract TSelf MapResponse(DecisionResponse response);
}

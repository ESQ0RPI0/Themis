using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Maf;

/// <summary>Runs typed Themis decision requests through an MAF-oriented agent contract.</summary>
public interface IThemisDecisionAgent
{
    /// <summary>Evaluates a decision request using the agent's configured model.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The typed decision response.</returns>
    Task<DecisionResponse> RunAsync(DecisionRequest request, CancellationToken cancellationToken = default);
}

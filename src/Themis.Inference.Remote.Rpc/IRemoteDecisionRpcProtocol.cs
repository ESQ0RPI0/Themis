using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Inference.Remote.Rpc;

/// <summary>Executes and maps a service-specific RPC for a Themis decision request.</summary>
public interface IRemoteDecisionRpcProtocol
{
    /// <summary>Invokes the remote RPC and maps its result to a typed decision response.</summary>
    /// <param name="request">The decision request to send.</param>
    /// <param name="model">The routed model identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the RPC.</param>
    /// <returns>The mapped typed decision response.</returns>
    Task<DecisionResponse> InvokeAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default);
}

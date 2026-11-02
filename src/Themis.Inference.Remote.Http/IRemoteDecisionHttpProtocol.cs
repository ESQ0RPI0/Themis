using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Inference.Remote.Http;

/// <summary>Maps Themis decision requests and HTTP responses to a remote service protocol.</summary>
public interface IRemoteDecisionHttpProtocol
{
    /// <summary>Creates an HTTP request for the supplied Themis decision.</summary>
    /// <param name="request">The decision request to map.</param>
    /// <param name="model">The routed model identifier.</param>
    /// <returns>An HTTP request message owned and disposed by the provider.</returns>
    HttpRequestMessage CreateRequest(DecisionRequest request, string model);

    /// <summary>Maps a successful HTTP response to the Themis decision response contract.</summary>
    /// <param name="request">The original decision request.</param>
    /// <param name="model">The routed model identifier.</param>
    /// <param name="response">The successful HTTP response.</param>
    /// <param name="cancellationToken">Token used to cancel response processing.</param>
    /// <returns>The mapped typed decision response.</returns>
    Task<DecisionResponse> ReadResponseAsync(
        DecisionRequest request,
        string model,
        HttpResponseMessage response,
        CancellationToken cancellationToken = default);
}

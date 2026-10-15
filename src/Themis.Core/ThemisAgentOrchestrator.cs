using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Core;

/// <summary>Coordinates inference requests through the model router.</summary>
/// <param name="router">Router used to select providers.</param>
internal sealed class ThemisAgentOrchestrator(IModelRouter router)
{
    private readonly IModelRouter _router = router ?? throw new ArgumentNullException(nameof(router));

    /// <summary>Completes each request using its selected provider.</summary>
    /// <param name="requests">Requests to process in order.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>Responses corresponding to the input requests.</returns>
    public async Task<IReadOnlyList<InferenceResponse>> RunAsync(
        IReadOnlyList<InferenceRequest> requests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var result = new List<InferenceResponse>(requests.Count);
        foreach (var request in requests)
        {
            ArgumentNullException.ThrowIfNull(request);
            ContractValidator.Validate(request.Options);
            result.Add(await _router.Resolve(request.Model).CompleteAsync(request, cancellationToken).ConfigureAwait(false));
        }

        return result;
    }
}

using Rldc.Common;
namespace Rldc.Core;
public sealed class AgentOrchestrator(IModelRouter router)
{
    private readonly IModelRouter _router=router??throw new ArgumentNullException(nameof(router));
    public async Task<IReadOnlyList<InferenceResponse>> RunAsync(IReadOnlyList<InferenceRequest> requests,CancellationToken cancellationToken=default){ArgumentNullException.ThrowIfNull(requests);var result=new List<InferenceResponse>(requests.Count);foreach(var request in requests){ArgumentNullException.ThrowIfNull(request);ContractValidator.Validate(request.Options);result.Add(await _router.Resolve(request.Model).CompleteAsync(request,cancellationToken).ConfigureAwait(false));}return result;}
}

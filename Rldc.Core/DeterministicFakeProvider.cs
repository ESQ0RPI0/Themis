using Rldc.Common;
namespace Rldc.Core;
public sealed class DeterministicFakeProvider:IInferenceProvider,IDecisionInferenceProvider
{
    public Task<InferenceResponse> CompleteAsync(InferenceRequest request,CancellationToken cancellationToken=default){ArgumentNullException.ThrowIfNull(request);cancellationToken.ThrowIfCancellationRequested();ContractValidator.Validate(request.Options);var prompt=request.Messages.LastOrDefault()?.Content??string.Empty;var text=$"[{request.Model}] {prompt}".Trim();return Task.FromResult(new InferenceResponse(text,request.Model,1,new(prompt.Length,text.Length)));}
    public Task<DecisionResponse> InferAsync(DecisionRequest request,string model,CancellationToken cancellationToken=default)=>new DeterministicDecisionInferenceProvider().InferAsync(request,model,cancellationToken);
}

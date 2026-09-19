using Rldc.Common;
namespace Rldc.Core;
public interface IDecisionInferenceProvider { Task<DecisionResponse> InferAsync(DecisionRequest request,string model,CancellationToken cancellationToken=default); Task<DecisionResponse> PredictAsync(DecisionRequest request,string model,CancellationToken cancellationToken=default)=>InferAsync(request,model,cancellationToken); }

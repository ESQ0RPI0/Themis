using Rldc.Common;
namespace Rldc.Core;
public interface IInferenceProvider { Task<InferenceResponse> CompleteAsync(InferenceRequest request, CancellationToken cancellationToken = default); }

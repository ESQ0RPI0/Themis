using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Defines how an RLCD GGUF model prepares requests and maps outputs to Themis answers.</summary>
/// <remarks>The provider owns each created contract and disposes it after inference.</remarks>
public interface IRlcdGgufDecisionContract : IDisposable
{
    /// <summary>Gets the model identifier declared by the contract's bundle.</summary>
    string ModelId { get; }

    /// <summary>Runs contract-specific preparation and mapping using the supplied embedding runtime.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="embeddingClient">Runtime used to obtain token embeddings.</param>
    /// <param name="cancellationToken">Token used to cancel preparation or inference.</param>
    /// <returns>The typed decision response produced by the model.</returns>
    Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        IGgufEmbeddingClient embeddingClient,
        CancellationToken cancellationToken);
}

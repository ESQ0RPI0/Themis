namespace Themis.Inference.Foundry.Providers;

internal interface IFoundryResponsesClient
{
    /// <summary>Sends one structured decision request to a Foundry model.</summary>
    /// <param name="model">Foundry deployment name.</param>
    /// <param name="requestJson">Serialized Themis request context.</param>
    /// <param name="responseSchemaJson">Strict JSON Schema required for the response.</param>
    /// <param name="cancellationToken">Token used to cancel the remote request.</param>
    /// <returns>The model response and token usage.</returns>
    Task<FoundryModelResponse> CompleteAsync(
        string model,
        string requestJson,
        string responseSchemaJson,
        CancellationToken cancellationToken);
}

namespace Themis.Core.Interfaces;

/// <summary>Optionally prepares shared provider resources before a batch executes.</summary>
public interface IDecisionInferenceBatchInitializer
{
    /// <summary>Initializes shared resources for the routed models supported by the provider.</summary>
    /// <param name="models">Distinct model identifiers routed for the batch.</param>
    /// <param name="cancellationToken">Token used to cancel initialization.</param>
    /// <returns>A task that completes when shared provider resources are ready.</returns>
    Task PrepareBatchAsync(IReadOnlyList<string> models, CancellationToken cancellationToken = default);
}

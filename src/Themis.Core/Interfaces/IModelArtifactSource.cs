namespace Themis.Core.Interfaces;

/// <summary>Resolves remote model references into validated local artifacts.</summary>
public interface IModelArtifactSource
{
    /// <summary>Resolves a model reference and returns its local bundle directory.</summary>
    /// <param name="reference">Remote model reference.</param>
    /// <param name="cancellationToken">Token used to cancel acquisition.</param>
    /// <returns>The local directory containing the resolved model bundle.</returns>
    Task<string> ResolveAsync(ModelArtifactReference reference, CancellationToken cancellationToken = default);
}

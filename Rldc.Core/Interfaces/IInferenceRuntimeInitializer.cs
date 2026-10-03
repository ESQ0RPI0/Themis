namespace Rldc.Core.Interfaces;

/// <summary>Initializes runtime services required before inference sessions are created.</summary>
public interface IInferenceRuntimeInitializer
{
    /// <summary>Initializes the selected inference runtime.</summary>
    /// <param name="cancellationToken">Token used to cancel initialization.</param>
    /// <returns>A task that completes when the runtime is ready.</returns>
    Task InitializeAsync(CancellationToken cancellationToken = default);
}

namespace Themis.Core.Interfaces;

/// <summary>Initializes runtime services required before inference sessions are created.</summary>
public interface IInferenceRuntimeInitializer
{
    /// <summary>Gets the device-selection and profiling configuration for the selected runtime.</summary>
    InferenceRuntimeConfiguration Configuration => InferenceRuntimeConfiguration.Default;

    /// <summary>Initializes the selected inference runtime.</summary>
    /// <param name="cancellationToken">Token used to cancel initialization.</param>
    /// <returns>A task that completes when the runtime is ready.</returns>
    Task InitializeAsync(CancellationToken cancellationToken = default);
}

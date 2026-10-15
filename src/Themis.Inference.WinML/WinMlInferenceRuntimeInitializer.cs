using Microsoft.Windows.AI.MachineLearning;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Extensions;

/// <summary>Registers certified Windows ML execution providers before creating inference sessions.</summary>
internal sealed class WinMlInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly ILogger<WinMlInferenceRuntimeInitializer> _logger;
    private bool _initialized;

    public WinMlInferenceRuntimeInitializer(
        InferenceRuntimeConfiguration configuration,
        ILogger<WinMlInferenceRuntimeInitializer>? logger = null)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger ?? NullLogger<WinMlInferenceRuntimeInitializer>.Instance;
    }

    /// <inheritdoc />
    public InferenceRuntimeConfiguration Configuration { get; }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _initialized))
            return;

        await _initializationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _initialized))
                return;

            try
            {
                await ExecutionProviderCatalog.GetDefault()
                    .EnsureAndRegisterCertifiedAsync();
                cancellationToken.ThrowIfCancellationRequested();
                Volatile.Write(ref _initialized, true);
                if (_logger.IsEnabled(LogLevel.Information))
                    _logger.LogInformation(
                        "Registered certified Windows ML execution providers for preference {ExecutionPreference}",
                        Configuration.ExecutionPreference);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to register certified Windows ML execution providers");
                throw;
            }
        }
        finally
        {
            _initializationGate.Release();
        }
    }
}

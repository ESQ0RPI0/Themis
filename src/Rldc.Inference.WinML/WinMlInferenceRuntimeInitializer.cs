using Microsoft.Windows.AI.MachineLearning;
using Rldc.Core.Interfaces;

namespace Rldc.Inference.Extensions;

/// <summary>Registers certified Windows ML execution providers before creating inference sessions.</summary>
internal sealed class WinMlInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private bool _initialized;

    public WinMlInferenceRuntimeInitializer(InferenceRuntimeConfiguration configuration)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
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

            await ExecutionProviderCatalog.GetDefault()
                .EnsureAndRegisterCertifiedAsync();
            cancellationToken.ThrowIfCancellationRequested();
            Volatile.Write(ref _initialized, true);
        }
        finally
        {
            _initializationGate.Release();
        }
    }
}

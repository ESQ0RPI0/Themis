using System.Diagnostics;

namespace Rldc.Tests.Fixtures;

/// <summary>Captures managed and process memory values for a shared ONNX integration fixture.</summary>
/// <param name="ManagedHeapBytes">Bytes currently allocated on the managed heap.</param>
/// <param name="TotalAllocatedBytes">Total bytes allocated by the managed runtime.</param>
/// <param name="WorkingSetBytes">Process working-set size in bytes.</param>
/// <param name="PrivateBytes">Private process memory in bytes.</param>
/// <param name="Gen0Collections">Generation-zero collection count.</param>
/// <param name="Gen1Collections">Generation-one collection count.</param>
/// <param name="Gen2Collections">Generation-two collection count.</param>
internal readonly record struct OnnxIntegrationMemorySnapshot(
    long ManagedHeapBytes,
    long TotalAllocatedBytes,
    long WorkingSetBytes,
    long PrivateBytes,
    int Gen0Collections,
    int Gen1Collections,
    int Gen2Collections)
{
    /// <summary>Captures current managed heap, allocation, and process memory values.</summary>
    /// <param name="process">Process whose native memory metrics are sampled.</param>
    /// <returns>A memory snapshot at the current point in time.</returns>
    public static OnnxIntegrationMemorySnapshot Capture(Process process)
    {
        ArgumentNullException.ThrowIfNull(process, nameof(process));

        process.Refresh();
        return new(
            GC.GetTotalMemory(false),
            GC.GetTotalAllocatedBytes(false),
            process.WorkingSet64,
            process.PrivateMemorySize64,
            GC.CollectionCount(0),
            GC.CollectionCount(1),
            GC.CollectionCount(2));
    }
}

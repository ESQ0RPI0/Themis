using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides the ONNX Runtime Core ML provider selection and compute-unit policy.</summary>
internal sealed class CoreMlExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    private const int NeuralEngineSelectionPriority = 600;
    private const int GpuSelectionPriority = 500;
    private const string CpuAndNeuralEngineComputeUnits = "CPUAndNeuralEngine";
    private const string CpuAndGpuComputeUnits = "CPUAndGPU";

    internal const string ProviderName = "CoreMLExecutionProvider";

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.HardwareDevice.Type switch
        {
            OrtHardwareDeviceType.NPU => NeuralEngineSelectionPriority,
            OrtHardwareDeviceType.GPU => GpuSelectionPriority,
            _ => 0
        };
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> GetExecutionProviderOptions(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MLComputeUnits"] = GetComputeUnits(device.HardwareDevice.Type)
        };
    }

    internal static string GetComputeUnits(OrtHardwareDeviceType hardwareDeviceType) =>
        hardwareDeviceType switch
        {
            OrtHardwareDeviceType.NPU => CpuAndNeuralEngineComputeUnits,
            OrtHardwareDeviceType.GPU => CpuAndGpuComputeUnits,
            _ => throw new Themis.Common.Exceptions.ThemisException(
                $"Core ML requires a GPU or Neural Engine device, not '{hardwareDeviceType}'.")
        };
}

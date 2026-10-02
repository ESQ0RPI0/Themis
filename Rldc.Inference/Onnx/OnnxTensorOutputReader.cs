using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Rldc.Inference.Onnx;

/// <summary>Reads and validates floating-point outputs from ONNX Runtime values.</summary>
internal static class OnnxTensorOutputReader
{
    /// <summary>Reads a named rank-two float output from a standard ONNX result collection.</summary>
    /// <param name="results">ONNX results to inspect.</param>
    /// <param name="outputName">Expected output name.</param>
    /// <returns>Output values grouped by row.</returns>
    public static float[][] ReadOutput(
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> results,
        string outputName)
    {
        ArgumentNullException.ThrowIfNull(results, nameof(results));
        ArgumentException.ThrowIfNullOrWhiteSpace(outputName, nameof(outputName));

        var output = results.FirstOrDefault(value => value.Name.Equals(outputName, StringComparison.Ordinal));
        if (output is null)
            throw new InvalidDataException($"ONNX output '{outputName}' was not returned by the model.");

        return output.Value switch
        {
            Tensor<float> tensor => ConvertTensor(tensor, outputName),
            Tensor<Half> tensor => ConvertTensor(tensor, outputName, static value => (float)value),
            Tensor<Float16> tensor => ConvertTensor(tensor, outputName, static value => value.ToFloat()),
            _ => throw new InvalidDataException(
                $"ONNX output '{outputName}' must be a float32 or float16 rank-2 tensor; " +
                $"runtime type was '{output.Value?.GetType().FullName ?? "null"}'.")
        };
    }

    /// <summary>Reads a rank-two float output from an allocated ONNX runtime value.</summary>
    /// <param name="output">Allocated ONNX output value.</param>
    /// <param name="outputName">Expected output name for diagnostics.</param>
    /// <param name="shape">Expected output dimensions.</param>
    /// <param name="elementDataType">Runtime element type of the output.</param>
    /// <returns>Output values grouped by row.</returns>
    public static float[][] ReadMarkerOutput(
        OrtValue output,
        string outputName,
        long[] shape,
        TensorElementType elementDataType)
    {
        ArgumentNullException.ThrowIfNull(output, nameof(output));
        ArgumentException.ThrowIfNullOrWhiteSpace(outputName, nameof(outputName));
        ArgumentNullException.ThrowIfNull(shape, nameof(shape));

        if (shape.Length != 2)
            throw new InvalidDataException($"ONNX output '{outputName}' must have rank 2.");

        var rows = checked((int)shape[0]);
        var width = checked((int)shape[1]);
        return elementDataType switch
        {
            TensorElementType.Float => ConvertTensor(output.GetTensorDataAsSpan<float>().ToArray(), rows, width, static value => value),
            TensorElementType.Float16 => ConvertTensor(output.GetTensorDataAsSpan<Float16>().ToArray(), rows, width, static value => value.ToFloat()),
            _ => throw new InvalidDataException(
                $"ONNX output '{outputName}' must be a float32 or float16 rank-2 tensor; " +
                $"runtime element type was '{elementDataType}'.")
        };
    }

    private static float[][] ConvertTensor(
        Tensor<float> tensor,
        string outputName)
    {
        return ConvertTensor(tensor, outputName, static value => value);
    }

    private static float[][] ConvertTensor<T>(
        Tensor<T> tensor,
        string outputName,
        Func<T, float> convert)
    {
        if (tensor.Rank != 2)
            throw new InvalidDataException($"ONNX output '{outputName}' must have rank 2.");
        var values = tensor.ToArray();
        var width = tensor.Dimensions[1];
        return Enumerable.Range(0, tensor.Dimensions[0])
            .Select(row => values
                .Skip(row * width)
                .Take(width)
                .Select(convert)
                .ToArray())
            .ToArray();
    }

    private static float[][] ConvertTensor<T>(T[] values, int rows, int width, Func<T, float> convert)
    {
        var result = new float[rows][];
        for (var row = 0; row < rows; row++)
        {
            var rowValues = new float[width];
            for (var column = 0; column < width; column++)
                rowValues[column] = convert(values[row * width + column]);
            result[row] = rowValues;
        }

        return result;
    }
}

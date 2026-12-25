using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Themis.Inference.Onnx;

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
            Tensor<BFloat16> tensor => ConvertTensor(tensor, outputName, static value => value.ToFloat()),
            _ => throw new InvalidDataException(
                $"ONNX output '{outputName}' must be a float32, float16, or bfloat16 rank-2 tensor; " +
                $"runtime type was '{output.Value?.GetType().FullName ?? "null"}'.")
        };
    }

    /// <summary>Reads a named rank-three float output from a standard ONNX result collection.</summary>
    /// <param name="results">ONNX results to inspect.</param>
    /// <param name="outputName">Expected output name.</param>
    /// <returns>Output values grouped by batch and sequence position.</returns>
    public static float[][][] ReadRank3Output(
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
            Tensor<float> tensor => ConvertRank3Tensor(tensor, outputName, static value => value),
            Tensor<Half> tensor => ConvertRank3Tensor(tensor, outputName, static value => (float)value),
            Tensor<Float16> tensor => ConvertRank3Tensor(tensor, outputName, static value => value.ToFloat()),
            Tensor<BFloat16> tensor => ConvertRank3Tensor(tensor, outputName, static value => value.ToFloat()),
            _ => throw new InvalidDataException(
                $"ONNX output '{outputName}' must be a float32, float16, or bfloat16 rank-3 tensor; " +
                $"runtime type was '{output.Value?.GetType().FullName ?? "null"}'.")
        };
    }

    /// <summary>Reads a rank-two float output from an allocated ONNX Runtime value.</summary>
    /// <param name="output">Allocated ONNX output value.</param>
    /// <param name="outputName">Expected output name for diagnostics.</param>
    /// <param name="shape">Expected output dimensions.</param>
    /// <param name="elementDataType">Runtime element type of the output.</param>
    /// <returns>Output values grouped by row.</returns>
    public static float[][] ReadOrtOutput(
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
            TensorElementType.Float => ConvertTensor(output.GetTensorDataAsSpan<float>(), rows, width, static value => value),
            TensorElementType.Float16 => ConvertTensor(output.GetTensorDataAsSpan<Float16>(), rows, width, static value => value.ToFloat()),
            TensorElementType.BFloat16 => ConvertTensor(output.GetTensorDataAsSpan<BFloat16>(), rows, width, static value => value.ToFloat()),
            _ => throw new InvalidDataException(
                $"ONNX output '{outputName}' must be a float32, float16, or bfloat16 rank-2 tensor; " +
                $"runtime element type was '{elementDataType}'.")
        };
    }

    /// <summary>Reads a rank-three float output from an allocated ONNX Runtime value.</summary>
    /// <param name="output">Allocated ONNX output value.</param>
    /// <param name="outputName">Expected output name for diagnostics.</param>
    /// <param name="shape">Expected output dimensions.</param>
    /// <param name="elementDataType">Runtime element type of the output.</param>
    /// <returns>Output values grouped by batch and sequence position.</returns>
    public static float[][][] ReadOrtRank3Output(
        OrtValue output,
        string outputName,
        long[] shape,
        TensorElementType elementDataType)
    {
        ArgumentNullException.ThrowIfNull(output, nameof(output));
        ArgumentException.ThrowIfNullOrWhiteSpace(outputName, nameof(outputName));
        ArgumentNullException.ThrowIfNull(shape, nameof(shape));

        if (shape.Length != 3)
            throw new InvalidDataException($"ONNX output '{outputName}' must have rank 3.");

        var batchSize = checked((int)shape[0]);
        var sequenceLength = checked((int)shape[1]);
        var width = checked((int)shape[2]);
        return elementDataType switch
        {
            TensorElementType.Float => ConvertRank3Tensor(output.GetTensorDataAsSpan<float>(), batchSize, sequenceLength, width, static value => value),
            TensorElementType.Float16 => ConvertRank3Tensor(output.GetTensorDataAsSpan<Float16>(), batchSize, sequenceLength, width, static value => value.ToFloat()),
            TensorElementType.BFloat16 => ConvertRank3Tensor(output.GetTensorDataAsSpan<BFloat16>(), batchSize, sequenceLength, width, static value => value.ToFloat()),
            _ => throw new InvalidDataException(
                $"ONNX output '{outputName}' must be a float32, float16, or bfloat16 rank-3 tensor; " +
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
        return ConvertTensor(values, tensor.Dimensions[0], tensor.Dimensions[1], convert);
    }

    private static float[][] ConvertTensor<T>(
        ReadOnlySpan<T> values,
        int rows,
        int width,
        Func<T, float> convert)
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

    private static float[][][] ConvertRank3Tensor<T>(
        Tensor<T> tensor,
        string outputName,
        Func<T, float> convert)
    {
        if (tensor.Rank != 3)
            throw new InvalidDataException($"ONNX output '{outputName}' must have rank 3.");
        var values = tensor.ToArray();
        return ConvertRank3Tensor(
            values,
            tensor.Dimensions[0],
            tensor.Dimensions[1],
            tensor.Dimensions[2],
            convert);
    }

    private static float[][][] ConvertRank3Tensor<T>(
        ReadOnlySpan<T> values,
        int batchSize,
        int sequenceLength,
        int width,
        Func<T, float> convert)
    {
        var result = new float[batchSize][][];
        var batchStride = sequenceLength * width;
        for (var batch = 0; batch < batchSize; batch++)
        {
            var sequence = new float[sequenceLength][];
            var batchOffset = batch * batchStride;
            for (var position = 0; position < sequenceLength; position++)
            {
                var rowValues = new float[width];
                var rowOffset = batchOffset + position * width;
                for (var column = 0; column < width; column++)
                    rowValues[column] = convert(values[rowOffset + column]);
                sequence[position] = rowValues;
            }

            result[batch] = sequence;
        }

        return result;
    }
}

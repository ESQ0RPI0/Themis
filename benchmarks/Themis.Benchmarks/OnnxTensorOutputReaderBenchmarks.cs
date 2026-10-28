using BenchmarkDotNet.Attributes;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Themis.Inference.Onnx;

namespace Themis.Benchmarks;

/// <summary>Measures ONNX output conversion latency and managed allocations.</summary>
[MemoryDiagnoser]
[ShortRunJob]
public class OnnxTensorOutputReaderBenchmarks
{
    private const string OutputName = "logits";
    private float[] _tensorData = [];
    private long[] _shape = [];
    private OrtValue? _output;

    /// <summary>Gets or sets the number of rows in the output tensor.</summary>
    [Params(1, 64)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the number of values in each output row.</summary>
    [Params(8, 32)]
    public int Width { get; set; }

    /// <summary>Creates a managed ONNX tensor view before measurement begins.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _shape = [Rows, Width];
        _tensorData = Enumerable.Range(0, Rows * Width)
            .Select(static value => (float)value)
            .ToArray();
        _output = OrtValue.CreateTensorValueFromMemory(_tensorData, _shape);
    }

    /// <summary>Disposes the tensor view after measurement.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _output?.Dispose();
    }

    /// <summary>Converts the ONNX tensor to the provider's row-based output representation.</summary>
    /// <returns>The converted tensor values.</returns>
    [Benchmark]
    public float[][] ReadOutput()
    {
        var output = _output
            ?? throw new InvalidOperationException("Benchmark setup did not create the ONNX output value.");
        return OnnxTensorOutputReader.ReadOrtOutput(
            output,
            OutputName,
            _shape,
            TensorElementType.Float);
    }
}

using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Themis.Inference.Onnx;

namespace Themis.Tests;

/// <summary>Validates ONNX tensor output conversion.</summary>
[TestClass]
public sealed class OnnxTensorOutputReaderTests
{
    /// <summary>Checks that float32 outputs retain their row-major value order.</summary>
    [TestMethod]
    public void ReadOrtOutput_WhenTensorIsFloat32_PreservesRowMajorValues()
    {
        float[] tensorData = [1f, 2f, 3f, 4f, 5f, 6f];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [2, 3]);

        var result = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            "logits",
            [2, 3],
            TensorElementType.Float);

        CollectionAssert.AreEqual(tensorData, result.SelectMany(static row => row).ToArray());
    }
}

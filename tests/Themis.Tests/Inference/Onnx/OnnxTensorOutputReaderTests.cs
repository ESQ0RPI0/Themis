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

    /// <summary>Checks that float16 outputs convert to float32 in row-major order.</summary>
    [TestMethod]
    public void ReadOrtOutput_WhenTensorIsFloat16_ConvertsToFloat32()
    {
        Float16[] tensorData = [(Float16)1.5f, (Float16)(-2.0f), (Float16)0.5f, (Float16)3.0f];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [2, 2]);

        var result = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            "logits",
            [2, 2],
            TensorElementType.Float16);

        CollectionAssert.AreEqual(new[] { 1.5f, -2.0f, 0.5f, 3.0f }, result.SelectMany(static row => row).ToArray());
    }

    /// <summary>Checks that bfloat16 outputs convert to float32 in row-major order.</summary>
    [TestMethod]
    public void ReadOrtOutput_WhenTensorIsBFloat16_ConvertsToFloat32()
    {
        BFloat16[] tensorData = [(BFloat16)1.0f, (BFloat16)(-4.0f)];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [1, 2]);

        var result = OnnxTensorOutputReader.ReadOrtOutput(
            output,
            "logits",
            [1, 2],
            TensorElementType.BFloat16);

        CollectionAssert.AreEqual(new[] { 1.0f, -4.0f }, result[0]);
    }

    /// <summary>Checks that non-rank-2 shapes throw InvalidDataException.</summary>
    [TestMethod]
    public void ReadOrtOutput_WhenShapeIsNotRank2_ThrowsInvalidDataException()
    {
        float[] tensorData = [1f, 2f];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [2]);

        Assert.ThrowsExactly<InvalidDataException>(() =>
            OnnxTensorOutputReader.ReadOrtOutput(
                output,
                "logits",
                [2],
                TensorElementType.Float));
    }

    /// <summary>Checks that unsupported element types throw InvalidDataException.</summary>
    [TestMethod]
    public void ReadOrtOutput_WhenElementTypeIsUnsupported_ThrowsInvalidDataException()
    {
        long[] tensorData = [1L, 2L];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [1, 2]);

        Assert.ThrowsExactly<InvalidDataException>(() =>
            OnnxTensorOutputReader.ReadOrtOutput(
                output,
                "logits",
                [1, 2],
                TensorElementType.Int64));
    }

    /// <summary>Checks that rank-3 float32 outputs preserve batch, sequence, and width order.</summary>
    [TestMethod]
    public void ReadOrtRank3Output_WhenTensorIsFloat32_PreservesLayout()
    {
        float[] tensorData = [1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [2, 2, 2]);

        var result = OnnxTensorOutputReader.ReadOrtRank3Output(
            output,
            "logits",
            [2, 2, 2],
            TensorElementType.Float);

        Assert.AreEqual(2, result.Length);
        CollectionAssert.AreEqual(new[] { 1f, 2f }, result[0][0]);
        CollectionAssert.AreEqual(new[] { 7f, 8f }, result[1][1]);
    }

    /// <summary>Checks that rank-3 bfloat16 outputs convert to float32.</summary>
    [TestMethod]
    public void ReadOrtRank3Output_WhenTensorIsBFloat16_ConvertsToFloat32()
    {
        BFloat16[] tensorData = [(BFloat16)2.0f, (BFloat16)(-1.0f)];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [1, 1, 2]);

        var result = OnnxTensorOutputReader.ReadOrtRank3Output(
            output,
            "logits",
            [1, 1, 2],
            TensorElementType.BFloat16);

        CollectionAssert.AreEqual(new[] { 2.0f, -1.0f }, result[0][0]);
    }

    /// <summary>Checks that rank-3 reader rejects non-rank-3 shapes.</summary>
    [TestMethod]
    public void ReadOrtRank3Output_WhenShapeIsNotRank3_ThrowsInvalidDataException()
    {
        float[] tensorData = [1f, 2f];
        using var output = OrtValue.CreateTensorValueFromMemory(tensorData, [1, 2]);

        Assert.ThrowsExactly<InvalidDataException>(() =>
            OnnxTensorOutputReader.ReadOrtRank3Output(
                output,
                "logits",
                [1, 2],
                TensorElementType.Float));
    }
}

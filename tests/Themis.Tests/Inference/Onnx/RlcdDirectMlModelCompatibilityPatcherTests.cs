using Themis.Inference.Onnx;

namespace Themis.Tests.Inference.Onnx;

/// <summary>Validates DirectML shape compatibility patching for RLCD ONNX graphs.</summary>
[TestClass]
public sealed class RlcdDirectMlModelCompatibilityPatcherTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public void EnsurePatched_WhenModelPathIsBlank_ThrowsArgumentException()
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(" ", 512));
    }

    [TestMethod]
    public void EnsurePatched_WhenSequenceLengthIsNotPositive_ThrowsArgumentOutOfRangeException()
    {
        var modelPath = Path.Combine(_root, "model.onnx");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 0));
    }

    [TestMethod]
    public void EnsurePatched_WhenKnownRlcdSubgraphIsPresent_PatchesAndIsIdempotent()
    {
        var modelPath = Path.Combine(_root, "rlcd.onnx");
        File.WriteAllBytes(modelPath, SyntheticOnnxModelBuilder.CreateDirectMlPatchableRlcdModel());

        var firstResult = RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 512);
        var patchedBytes = File.ReadAllBytes(modelPath);
        var secondResult = RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 512);

        Assert.IsTrue(firstResult);
        Assert.IsTrue(secondResult);
        CollectionAssert.AreEqual(patchedBytes, File.ReadAllBytes(modelPath));
    }

    [TestMethod]
    public void EnsurePatched_WhenProjectionTensorsUseRawData_PatchesSuccessfully()
    {
        var modelPath = Path.Combine(_root, "rlcd-raw.onnx");
        File.WriteAllBytes(
            modelPath,
            SyntheticOnnxModelBuilder.CreateDirectMlPatchableRlcdModel(useRawDataForProjections: true));

        var result = RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 256);

        Assert.IsTrue(result);
    }

    [TestMethod]
    public void EnsurePatched_WhenAlreadyPatchedWithDifferentSequenceLength_ReturnsFalse()
    {
        var modelPath = Path.Combine(_root, "rlcd-mismatch.onnx");
        File.WriteAllBytes(modelPath, SyntheticOnnxModelBuilder.CreateDirectMlPatchableRlcdModel());
        Assert.IsTrue(RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 512));

        var result = RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 256);

        Assert.IsFalse(result);
    }

    [TestMethod]
    public void EnsurePatched_WhenGraphHasOtherLayout_ReturnsFalseWithoutModifyingFile()
    {
        var modelPath = Path.Combine(_root, "other.onnx");
        var original = SyntheticOnnxModelBuilder.CreateTransformersModel();
        File.WriteAllBytes(modelPath, original);

        var result = RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 128);

        Assert.IsFalse(result);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(modelPath));
    }

    [TestMethod]
    public void EnsurePatched_WhenOnlyPartOfShapeSubgraphExists_ThrowsInvalidDataException()
    {
        var modelPath = Path.Combine(_root, "partial.onnx");
        File.WriteAllBytes(
            modelPath,
            SyntheticOnnxModelBuilder.CreateDirectMlPatchableRlcdModel(includeAllProducers: false));

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 512));
    }

    [TestMethod]
    public void EnsurePatched_WhenProjectionInitializersAreMissing_ThrowsInvalidDataException()
    {
        var modelPath = Path.Combine(_root, "missing-proj.onnx");
        File.WriteAllBytes(
            modelPath,
            SyntheticOnnxModelBuilder.CreateDirectMlPatchableRlcdModel(includeProjectionInitializers: false));

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 512));
    }

    [TestMethod]
    public void EnsurePatched_WhenProtobufIsTruncated_ThrowsInvalidDataException()
    {
        var modelPath = Path.Combine(_root, "corrupt.onnx");
        File.WriteAllBytes(modelPath, [0x3A, 0x0A, 0x01]);

        Assert.ThrowsExactly<InvalidDataException>(() =>
            RlcdDirectMlModelCompatibilityPatcher.EnsurePatched(modelPath, 512));
    }
}

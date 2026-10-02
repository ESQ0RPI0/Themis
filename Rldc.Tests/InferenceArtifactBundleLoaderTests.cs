using System.Text.Json;
using Rldc.Inference;
using Rldc.Inference.Artifacts;

namespace Rldc.Tests;

[TestClass]
public sealed class InferenceArtifactBundleLoaderTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), "rldc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public void Load_WhenBundleIsValid_ReturnsValidatedManifest()
    {
        WriteBundle();

        var bundle = new InferenceArtifactBundleLoader().Load(_root);

        Assert.AreEqual("fixture", bundle.Manifest.ModelId);
        Assert.AreEqual(Path.Combine(_root, "model.onnx"), bundle.GetArtifactPath("model.onnx"));
        bundle.Dispose();
    }

    [TestMethod]
    public void Load_WhenArtifactEscapesRoot_ThrowsInvalidDataException()
    {
        WriteBundle();
        var manifest = JsonSerializer.Deserialize<Dictionary<string, object>>(
            File.ReadAllText(Path.Combine(_root, "manifest.json")))!;
        manifest["weightsFile"] = "../outside.bin";
        File.WriteAllText(
            Path.Combine(_root, "manifest.json"),
            JsonSerializer.Serialize(manifest));

        Assert.ThrowsExactly<InvalidDataException>(() => new InferenceArtifactBundleLoader().Load(_root));
    }

    [TestMethod]
    public void Load_WhenDirectoryDoesNotExist_ThrowsDirectoryNotFoundException()
    {
        var missingPath = Path.Combine(_root, "missing");

        Assert.ThrowsExactly<DirectoryNotFoundException>(
            () => new InferenceArtifactBundleLoader().Load(missingPath));
    }

    [TestMethod]
    public void Load_WhenContractIsUnsupported_ThrowsInvalidDataException()
    {
        WriteBundle();
        var manifestPath = Path.Combine(_root, "manifest.json");
        var manifest = JsonSerializer.Deserialize<Dictionary<string, object>>(
            File.ReadAllText(manifestPath))!;
        manifest["contractType"] = "unknown-v1";
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest));

        Assert.ThrowsExactly<InvalidDataException>(
            () => new InferenceArtifactBundleLoader().Load(_root));
    }

    private void WriteBundle()
    {
        File.WriteAllText(Path.Combine(_root, "model.onnx"), "not-an-onnx-model");
        File.WriteAllText(Path.Combine(_root, "weights.bin"), "fixture");
        File.WriteAllText(
            Path.Combine(_root, "tokenizer.json"),
            """
            {
              "model": {
                "type": "BPE",
                "vocab": {"<unk>": 0},
                "merges": []
              }
            }
            """);

        var manifest = new
        {
            schemaVersion = 1,
            modelId = "fixture",
            architecture = "onnx-decision-fixture",
            runtime = "onnx",
            weightsFile = "weights.bin",
            tokenizerFile = "tokenizer.json",
            tokenizerFormat = "huggingface-tokenizer-json",
            onnxModelFile = "model.onnx",
            typedHeadsModelContract = new
            {
                tokenIdsInput = "input_ids",
                attentionMaskInput = "attention_mask",
                tokenTypeIdsInput = (string?)null,
                sequenceLength = 8,
                choiceLogitsOutput = "choice",
                scoreLogitsOutput = "score",
                noulLogitsOutput = "noul"
            },
            inputShape = new[] { 1L, 8L },
            outputShapes = new Dictionary<string, long[]>
            {
                ["choice"] = [1, 1],
                ["score"] = [1, 1],
                ["noul"] = [1, 1]
            },
            files = new[]
            {
                new { path = "weights.bin" },
                new { path = "tokenizer.json" },
                new { path = "model.onnx" }
            }
        };

        File.WriteAllText(
            Path.Combine(_root, "manifest.json"),
            JsonSerializer.Serialize(manifest));
    }
}

using System.Text.Json;
using Themis.Inference.Artifacts;
using Themis.Inference.Onnx;

namespace Themis.Tests;

[TestClass]
public sealed class InferenceArtifactBundleLoaderTests
{
    [TestMethod]
    public void Load_WhenCanonicalRlcdManifestIsProvided_AcceptsRlcdContract()
    {
        var bundleDirectory = CreateBundle("rlcdModelContract", "rlcd-v1", includeRlcdContractType: true);
        try
        {
            var bundle = new InferenceArtifactBundleLoader().Load(bundleDirectory);

            Assert.IsNotNull(bundle.Manifest.RlcdModelContract);
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void Load_WhenLegacyLayaManifestIsProvided_RejectsLegacyContract()
    {
        var bundleDirectory = CreateBundle("layaModelContract", "laya-v1", includeRlcdContractType: false);
        try
        {
            Assert.ThrowsExactly<InvalidDataException>(
                () => new InferenceArtifactBundleLoader().Load(bundleDirectory));
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void Load_WhenCustomFactoryClaimsContract_AcceptsManifest()
    {
        var bundleDirectory = CreateBundle("rlcdModelContract", "vela-render31-v1", includeRlcdContractType: false);
        try
        {
            var loader = new InferenceArtifactBundleLoader(
                manifest => manifest.ContractType.Equals("vela-render31-v1", StringComparison.Ordinal));

            using var bundle = loader.Load(bundleDirectory);

            Assert.AreEqual("vela-render31-v1", bundle.Manifest.ContractType);
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void Load_WhenNoCustomFactoryClaimsContract_RejectsManifest()
    {
        var bundleDirectory = CreateBundle("rlcdModelContract", "vela-render31-v1", includeRlcdContractType: false);
        try
        {
            var loader = new InferenceArtifactBundleLoader(_ => false);

            Assert.ThrowsExactly<InvalidDataException>(() => loader.Load(bundleDirectory));
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void Load_WhenArtifactUsesCaseDistinctSibling_RejectsEscape()
    {
        if (OperatingSystem.IsWindows())
            Assert.Inconclusive("This case-distinct path scenario requires a case-sensitive filesystem.");

        // Arrange
        var bundleDirectory = CreateBundle(
            "rlcdModelContract",
            "rlcd-v1",
            includeRlcdContractType: true);
        var siblingDirectory = ChangeFinalPathCasing(bundleDirectory);
        Directory.CreateDirectory(siblingDirectory);
        try
        {
            var manifestPath = Path.Combine(bundleDirectory, "manifest.json");
            var manifestText = File.ReadAllText(manifestPath)
                .Replace(
                    JsonSerializer.Serialize("model.onnx"),
                    JsonSerializer.Serialize(Path.Combine("..", Path.GetFileName(siblingDirectory), "model.onnx")),
                    StringComparison.Ordinal);
            File.Copy(
                Path.Combine(bundleDirectory, "model.onnx"),
                Path.Combine(siblingDirectory, "model.onnx"));
            File.WriteAllText(manifestPath, manifestText);

            // Act
            void Act() => new InferenceArtifactBundleLoader().Load(bundleDirectory);

            // Assert
            Assert.ThrowsExactly<InvalidDataException>(
                Act);
        }
        finally
        {
            Directory.Delete(siblingDirectory, recursive: true);
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [TestMethod]
    public void Load_WhenArtifactResolvesThroughSymbolicLink_RejectsEscape()
    {
        // Arrange
        var bundleDirectory = CreateBundle(
            "rlcdModelContract",
            "rlcd-v1",
            includeRlcdContractType: true);
        var externalDirectory = Path.Combine(
            Path.GetTempPath(),
            "themis-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(externalDirectory);
        File.WriteAllText(Path.Combine(externalDirectory, "model.onnx"), "outside");
        var modelPath = Path.Combine(bundleDirectory, "model.onnx");
        File.Delete(modelPath);

        try
        {
            try
            {
                File.CreateSymbolicLink(modelPath, Path.Combine(externalDirectory, "model.onnx"));
            }
            catch (UnauthorizedAccessException)
            {
                Assert.Inconclusive("The test process cannot create symbolic links.");
            }

            // Act
            void Act() => new InferenceArtifactBundleLoader().Load(bundleDirectory);

            // Assert
            Assert.ThrowsExactly<InvalidDataException>(
                Act);
        }
        finally
        {
            Directory.Delete(externalDirectory, recursive: true);
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    private static string CreateBundle(
        string contractPropertyName,
        string contractType,
        bool includeRlcdContractType)
    {
        var directory = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "model.onnx"), "fixture");
        File.WriteAllText(Path.Combine(directory, "weights.bin"), "fixture");
        File.WriteAllText(
            Path.Combine(directory, "tokenizer.json"),
            """
            {
              "model": {
                "type": "BPE",
                "vocab": {"<unk>": 0},
                "merges": []
              }
            }
            """);

        var manifest = new Dictionary<string, object?>
        {
            ["schemaVersion"] = 1,
            ["modelId"] = "rlcd-contract-fixture",
            ["architecture"] = "rlcd-fixture",
            ["runtime"] = "onnx",
            ["contractType"] = contractType,
            ["weightsFile"] = "weights.bin",
            ["tokenizerFile"] = "tokenizer.json",
            ["tokenizerFormat"] = "huggingface-tokenizer-json",
            ["onnxModelFile"] = "model.onnx",
            ["inputShape"] = new long[] { 1, 512 },
            ["outputShapes"] = new Dictionary<string, long[]>
            {
                ["decision"] = [1, 2]
            },
            ["files"] = new[]
            {
                new { path = "weights.bin" },
                new { path = "tokenizer.json" },
                new { path = "model.onnx" }
            },
            [contractPropertyName] = new RlcdOnnxModelContract
            {
                TokenIdsInput = "input_ids",
                AttentionMaskInput = "attention_mask",
                MarkerPositionsInput = "marker_pos",
                MarkerMaskInput = "marker_mask",
                QuestionTypeInput = "qtype",
                DecisionLogitsOutput = "decision",
                ActionLogitsOutput = "action",
                SequenceLength = 512,
                MaxOptions = 2
            }
        };
        if (includeRlcdContractType)
            manifest["rlcdContractType"] = "rlcd-v1";

        File.WriteAllText(
            Path.Combine(directory, "manifest.json"),
            JsonSerializer.Serialize(manifest));
        return directory;
    }

    private static string ChangeFinalPathCasing(string path)
    {
        var directoryName = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException($"Path '{path}' has no parent directory.");
        var fileName = Path.GetFileName(path);
        var upperName = fileName.ToUpperInvariant();
        return Path.Combine(directoryName, upperName == fileName ? fileName.ToLowerInvariant() : upperName);
    }
}

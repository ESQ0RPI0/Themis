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
}

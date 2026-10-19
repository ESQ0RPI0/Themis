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
        var bundleDirectory = CreateBundle("rlcdModelContract", "rlcd-v1", includeLegacyContractType: true);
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
    public void Load_WhenLegacyLayaManifestIsProvided_AcceptsLegacyContract()
    {
        var bundleDirectory = CreateBundle("layaModelContract", "laya-v1", includeLegacyContractType: false);
        try
        {
            var bundle = new InferenceArtifactBundleLoader().Load(bundleDirectory);

#pragma warning disable CS0618 // Assert the legacy manifest field remains readable.
            Assert.IsNotNull(bundle.Manifest.LayaModelContract);
#pragma warning restore CS0618
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    private static string CreateBundle(
        string contractPropertyName,
        string contractType,
        bool includeLegacyContractType)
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
            ["contractType"] = includeLegacyContractType ? "laya-v1" : contractType,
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
        if (includeLegacyContractType)
            manifest["rlcdContractType"] = contractType;

        File.WriteAllText(
            Path.Combine(directory, "manifest.json"),
            JsonSerializer.Serialize(manifest));
        return directory;
    }
}

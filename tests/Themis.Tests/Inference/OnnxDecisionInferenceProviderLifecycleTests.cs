using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Artifacts;
using Themis.Inference.Providers;
using Themis.Core.Interfaces;

namespace Themis.Tests.Inference;

[TestClass]
public sealed class OnnxDecisionInferenceProviderLifecycleTests
{
    [TestMethod]
    public void Constructor_WhenSessionExecutorInitializationFails_DisposesCreatedContractHandler()
    {
        var bundleDirectory = Path.Combine(
            Path.GetTempPath(),
            "themis-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bundleDirectory);
        try
        {
            File.WriteAllBytes(Path.Combine(bundleDirectory, "model.onnx"), [0x3A, 0x00]);
            var manifest = new InferenceArtifactManifest
            {
                SchemaVersion = 1,
                ModelId = "custom-model",
                Architecture = "custom",
                ContractType = "custom-test-v1",
                OnnxModelFile = "model.onnx",
                Files = [new InferenceArtifactFile { Path = "model.onnx" }]
            };
            File.WriteAllText(
                Path.Combine(bundleDirectory, "manifest.json"),
                JsonSerializer.Serialize(manifest));
            using var bundle = new InferenceArtifactBundleLoader(
                candidate => candidate.ContractType == "custom-test-v1").Load(bundleDirectory);
            var factory = new DisposalTrackingOnnxDecisionContractFactory();
            var duplicatePolicy = new DuplicateOnnxExecutionProviderPolicy();

            Assert.ThrowsExactly<InvalidDataException>(() =>
                new OnnxDecisionInferenceProvider(
                    bundle,
                    new RunOptions(),
                    new TestInferenceRuntimeInitializer(),
                    null,
                    [duplicatePolicy, duplicatePolicy],
                    null,
                    null,
                    [factory]));

            Assert.AreEqual(1, factory.DisposeCount);
        }
        finally
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }
}

using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Inference.Artifacts;
using Themis.Inference.Providers;
using Themis.Inference.Onnx;

namespace Themis.Tests.Inference;

[TestClass]
public sealed class RemoteModelDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenDisposedDuringBundleResolution_DoesNotCreateProvider()
    {
        // Arrange
        var bundleDirectory = CreateBundle();
        var resolverStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var resolverRelease = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var contractFactory = new DisposalTrackingOnnxDecisionContractFactory();
        var provider = new RemoteModelDecisionInferenceProvider(
            cancellationToken =>
            {
                resolverStarted.TrySetResult();
                return resolverRelease.Task;
            },
            "test-source",
            "test-revision",
            new TestInferenceRuntimeInitializer(),
            null,
            null,
            new RlcdInputOptions(),
            contractFactories: [contractFactory]);
        var inference = provider.InferAsync(
            CreateRequest(),
            "custom-model",
            CancellationToken.None);
        try
        {
            await resolverStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Act
            provider.Dispose();
            resolverRelease.TrySetResult(bundleDirectory);

            // Assert
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(
                async () => await inference);
            Assert.AreEqual(0, contractFactory.CreateCount);
            Assert.AreEqual(0, contractFactory.DisposeCount);
        }
        finally
        {
            provider.Dispose();
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    private static string CreateBundle()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "themis-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "model.onnx"), "fixture");
        var manifest = new InferenceArtifactManifest
        {
            SchemaVersion = 1,
            ModelId = "custom-model",
            Architecture = "custom",
            Runtime = "onnx",
            ContractType = "custom-test-v1",
            OnnxModelFile = "model.onnx",
            Files = [new InferenceArtifactFile { Path = "model.onnx" }]
        };
        File.WriteAllText(
            Path.Combine(directory, "manifest.json"),
            JsonSerializer.Serialize(manifest));
        return directory;
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Choose a response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Noul, "Is this urgent?")
            });
}

using System.Net;
using System.Text;
using Rldc.Core;
using Rldc.Inference;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class HuggingFaceModelArtifactSourceTests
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
    public async Task ResolveAsync_WhenBundleIsDownloaded_CachesValidatedFiles()
    {
        var handler = new FixtureHandler(CreateFiles());
        using var client = new HttpClient(handler);
        var source = new HuggingFaceModelArtifactSource(
            client,
            new HuggingFaceModelSourceOptions { CacheDirectory = _root });

        var reference = new ModelArtifactReference
        {
            RepositoryId = "owner/model",
            Revision = "revision"
        };
        var firstPath = await source.ResolveAsync(reference, CancellationToken.None);
        var requestCountAfterFirstResolve = handler.RequestCount;
        var secondPath = await source.ResolveAsync(reference, CancellationToken.None);

        Assert.AreEqual(firstPath, secondPath);
        Assert.AreEqual(requestCountAfterFirstResolve, handler.RequestCount);
        Assert.IsTrue(File.Exists(Path.Combine(firstPath, "manifest.json")));
        Assert.IsTrue(File.Exists(Path.Combine(firstPath, "tokenizer.json")));
    }

    [TestMethod]
    public async Task ResolveAsync_WhenRepositoryIsPrivateWithoutAccess_ThrowsInvalidDataException()
    {
        using var client = new HttpClient(new FixtureHandler(
            new Dictionary<string, string>(),
            HttpStatusCode.Unauthorized));
        var source = new HuggingFaceModelArtifactSource(
            client,
            new HuggingFaceModelSourceOptions { CacheDirectory = _root });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            source.ResolveAsync(
                new ModelArtifactReference { RepositoryId = "owner/private", Revision = "main" },
                CancellationToken.None));
    }

    private static IReadOnlyDictionary<string, string> CreateFiles()
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["manifest.json"] = """
            {
              "schemaVersion": 1,
              "modelId": "fixture",
              "architecture": "fixture",
              "runtime": "onnx",
              "weightsFile": "weights.bin",
              "tokenizerFile": "tokenizer.json",
              "tokenizerFormat": "huggingface-tokenizer-json",
              "onnxModelFile": "model.onnx",
              "typedHeadsModelContract": {
                "tokenIdsInput": "input_ids",
                "attentionMaskInput": "attention_mask",
                "sequenceLength": 8,
                "choiceLogitsOutput": "choice",
                "scoreLogitsOutput": "score",
                "noulLogitsOutput": "noul"
              },
              "inputShape": [1, 8],
              "outputShapes": {
                "choice": [1, 1],
                "score": [1, 1],
                "noul": [1, 1]
              },
              "files": [
                { "path": "weights.bin" },
                { "path": "tokenizer.json" },
                { "path": "model.onnx" }
              ]
            }
            """,
            ["weights.bin"] = "weights",
            ["model.onnx"] = "onnx",
            ["tokenizer.json"] = """
            {
              "model": {
                "type": "BPE",
                "vocab": {"<unk>": 0},
                "merges": []
              }
            }
            """
        };
    }

    private sealed class FixtureHandler(
        IReadOnlyDictionary<string, string> files,
        HttpStatusCode? failure = null) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            if (failure is HttpStatusCode failureCode)
                return Task.FromResult(new HttpResponseMessage(failureCode));

            var file = request.RequestUri?.AbsolutePath.Split('/').LastOrDefault();
            if (file is null || !files.TryGetValue(file, out var content))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(content, Encoding.UTF8)
            });
        }
    }
}

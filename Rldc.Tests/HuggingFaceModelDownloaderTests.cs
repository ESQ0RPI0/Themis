using System.Net;
using System.Text;
using Rldc.Core;
using Rldc.Inference.Artifacts;

namespace Rldc.Tests;

[TestClass]
public sealed class HuggingFaceModelDownloaderTests
{
    [TestMethod]
    public async Task ListFilesAsyncAndDownloadFileAsync_WhenHubResponds_ReadsAndWritesArtifacts()
    {
        var root = Path.Combine(Path.GetTempPath(), "rldc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var client = new HttpClient(new HubFixtureHandler())
            {
                BaseAddress = new Uri("https://huggingface.co/")
            };
            var downloader = new HuggingFaceModelDownloader(client);
            var reference = new ModelArtifactReference
            {
                RepositoryId = "owner/model",
                Revision = "revision"
            };

            var files = await downloader.ListFilesAsync(reference);
            var target = Path.Combine(root, "model.gguf");
            await downloader.DownloadFileAsync(reference, "model.gguf", target);

            CollectionAssert.AreEqual(new[] { "model.gguf", "tokenizer.json" }, files.ToArray());
            Assert.AreEqual("fixture-gguf", await File.ReadAllTextAsync(target));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public async Task DownloadFileAsync_WhenRepositoryIsPrivate_ThrowsActionableAccessError()
    {
        using var client = new HttpClient(new HubFixtureHandler(HttpStatusCode.Forbidden))
        {
            BaseAddress = new Uri("https://huggingface.co/")
        };
        var downloader = new HuggingFaceModelDownloader(client);

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            downloader.DownloadFileAsync(
                new ModelArtifactReference { RepositoryId = "owner/model", Revision = "main" },
                "model.gguf",
                Path.Combine(Path.GetTempPath(), "rldc-private-model.gguf")));

        StringAssert.Contains(exception.Message, "access was denied");
    }

    private sealed class HubFixtureHandler(HttpStatusCode? failure = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (failure is HttpStatusCode failureCode)
                return Task.FromResult(new HttpResponseMessage(failureCode));
            if (request.RequestUri?.AbsolutePath.Contains("/api/models/", StringComparison.Ordinal) is true)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """[{"type":"file","path":"model.gguf"},{"type":"file","path":"tokenizer.json"}]""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("fixture-gguf", Encoding.UTF8)
            });
        }
    }
}

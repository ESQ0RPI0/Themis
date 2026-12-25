using System.Net;
using System.Text;
using Themis.Core;
using Themis.Inference.Artifacts;

namespace Themis.Tests.Inference.Models;

[TestClass]
public sealed class HuggingFaceModelDownloaderTests
{
    private static readonly ModelArtifactReference Reference = new()
    {
        RepositoryId = "owner/model",
        Revision = "revision"
    };

    [TestMethod]
    public async Task ListFilesAsync_WhenListingIsValid_ReturnsOnlyFiles()
    {
        using var client = CreateClient(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """[{"type":"file","path":"config.json"},{"type":"directory","path":"nested"}]""",
                    Encoding.UTF8,
                    "application/json")
            });
        var downloader = new HuggingFaceModelDownloader(client);

        var result = await downloader.ListFilesAsync(Reference, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "config.json" }, result.ToArray());
    }

    [TestMethod]
    public async Task ListFilesAsync_WhenAccessIsDenied_ThrowsInvalidDataException()
    {
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.Forbidden));
        var downloader = new HuggingFaceModelDownloader(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            async () => await downloader.ListFilesAsync(Reference, CancellationToken.None));
    }

    [TestMethod]
    public async Task ListFilesAsync_WhenResponseIsNotAnArray_ThrowsInvalidDataException()
    {
        using var client = CreateClient(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            });
        var downloader = new HuggingFaceModelDownloader(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            async () => await downloader.ListFilesAsync(Reference, CancellationToken.None));
    }

    [TestMethod]
    public async Task ListFilesAsync_WhenFilePathIsMissing_ThrowsInvalidDataException()
    {
        using var client = CreateClient(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """[{"type":"file"}]""",
                    Encoding.UTF8,
                    "application/json")
            });
        var downloader = new HuggingFaceModelDownloader(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            async () => await downloader.ListFilesAsync(Reference, CancellationToken.None));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("owner")]
    [DataRow("/owner/model")]
    [DataRow("owner/model/")]
    [DataRow("owner/../model")]
    public async Task ListFilesAsync_WhenRepositoryIdIsInvalid_ThrowsArgumentException(
        string repositoryId)
    {
        var reference = new ModelArtifactReference
        {
            RepositoryId = repositoryId,
            Revision = "revision"
        };
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.OK));
        var downloader = new HuggingFaceModelDownloader(client);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            async () => await downloader.ListFilesAsync(reference, CancellationToken.None));
    }

    [TestMethod]
    public async Task DownloadFileAsync_WhenResponseIsValid_WritesFileAtomically()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var destination = Path.Combine(tempRoot, "nested", "model.bin");
            using var client = CreateClient(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent("binary-payload"u8.ToArray())
                });
            var downloader = new HuggingFaceModelDownloader(client);

            await downloader.DownloadFileAsync(Reference, "sub/model.bin", destination, CancellationToken.None);

            Assert.IsTrue(File.Exists(destination));
            Assert.AreEqual("binary-payload", File.ReadAllText(destination));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [TestMethod]
    public async Task DownloadFileAsync_WhenAccessIsUnauthorized_ThrowsInvalidDataException()
    {
        var destination = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"), "model.bin");
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var downloader = new HuggingFaceModelDownloader(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            async () => await downloader.DownloadFileAsync(Reference, "model.bin", destination, CancellationToken.None));
    }

    [TestMethod]
    public async Task DownloadFileAsync_WhenDestinationIsRelative_ThrowsArgumentException()
    {
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.OK));
        var downloader = new HuggingFaceModelDownloader(client);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            async () => await downloader.DownloadFileAsync(Reference, "model.bin", "relative/model.bin", CancellationToken.None));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("../secret.bin")]
    [DataRow("/absolute.bin")]
    public async Task DownloadFileAsync_WhenRelativePathIsInvalid_ThrowsInvalidDataException(string relativePath)
    {
        var destination = Path.Combine(Path.GetTempPath(), "themis-tests", Guid.NewGuid().ToString("N"), "model.bin");
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.OK));
        var downloader = new HuggingFaceModelDownloader(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            async () => await downloader.DownloadFileAsync(Reference, relativePath, destination, CancellationToken.None));
    }

    private static HttpClient CreateClient(HttpResponseMessage response) =>
        new(new FixtureHandler(response))
        {
            BaseAddress = new Uri("https://huggingface.co/")
        };

    private sealed class FixtureHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(response);
    }
}

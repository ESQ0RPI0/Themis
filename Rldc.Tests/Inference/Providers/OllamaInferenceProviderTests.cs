using System.Net;
using System.Text;
using System.Text.Json;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Inference.Models;
using Rldc.Inference.Providers;

namespace Rldc.Tests;

[TestClass]
public sealed class OllamaInferenceProviderTests
{
    [TestMethod]
    public async Task CompleteAsync_WhenDefaultModelIsConfigured_SendsChatRequestAndReturnsResponse()
    {
        string? requestBody = null;
        using var httpClient = CreateClient(new FixtureHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                {
                  "model": "qwen2.5:latest",
                  "message": { "role": "assistant", "content": "Hello from Ollama." },
                  "prompt_eval_count": 7,
                  "eval_count": 4
                }
                """);
        }));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });

        var response = await provider.CompleteAsync(
            new InferenceRequest(
                string.Empty,
                [new ChatMessage("user", "Hello")],
                new(0.25, 40, 0.8)),
            CancellationToken.None);

        Assert.AreEqual("Hello from Ollama.", response.Text);
        Assert.AreEqual("qwen2.5:latest", response.Model);
        Assert.AreEqual(new TokenUsage(7, 4), response.Usage);
        using var json = JsonDocument.Parse(requestBody ?? throw new InvalidOperationException(
            "Ollama inference did not send a request body."));
        var root = json.RootElement;
        Assert.AreEqual("qwen2.5:latest", root.GetProperty("model").GetString());
        Assert.IsFalse(root.GetProperty("stream").GetBoolean());
        Assert.AreEqual(0.25, root.GetProperty("options").GetProperty("temperature").GetDouble());
        Assert.AreEqual(40, root.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.AreEqual(0.8, root.GetProperty("options").GetProperty("top_p").GetDouble());
    }

    [TestMethod]
    public async Task CompleteAsync_WhenNoModelIsConfigured_ThrowsInvalidOperationException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called.")));
        var provider = new OllamaInferenceProvider(httpClient, new OllamaOptions());

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(string.Empty, [new ChatMessage("user", "Hello")], new()),
                CancellationToken.None));
    }

    [TestMethod]
    public async Task CompleteAsync_WhenRequestNamesAModel_OverridesTheConfiguredDefault()
    {
        string? requestBody = null;
        using var httpClient = CreateClient(new FixtureHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                {
                  "model": "llama3.2:latest",
                  "message": { "role": "assistant", "content": "Ready." }
                }
                """);
        }));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });

        await provider.CompleteAsync(
            new InferenceRequest(
                "llama3.2:latest",
                [new ChatMessage("user", "Ready?")],
                new()),
            CancellationToken.None);

        using var json = JsonDocument.Parse(requestBody ?? throw new InvalidOperationException(
            "Ollama inference did not send a request body."));
        Assert.AreEqual("llama3.2:latest", json.RootElement.GetProperty("model").GetString());
    }

    [TestMethod]
    public async Task CompleteAsync_WhenOllamaReturnsAnError_PropagatesHttpRequestException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });

        await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(
                    string.Empty,
                    [new ChatMessage("user", "Hello")],
                    new()),
                CancellationToken.None));
    }

    [TestMethod]
    public async Task CompleteAsync_WhenCancellationIsRequested_ThrowsTaskCanceledException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, cancellationToken) =>
            Task.FromCanceled<HttpResponseMessage>(cancellationToken)));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(
                    string.Empty,
                    [new ChatMessage("user", "Hello")],
                    new()),
                cancellationTokenSource.Token));
    }

    [TestMethod]
    public async Task ListModelsAsync_WhenOllamaReturnsModels_ListsTheirNames()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            Task.FromResult(JsonResponse("""
                {
                  "models": [
                    { "name": "qwen2.5:latest" },
                    { "name": "llama3.2:latest" }
                  ]
                }
                """))));
        var catalog = new OllamaModelCatalog(httpClient);

        var models = await catalog.ListModelsAsync(CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "qwen2.5:latest", "llama3.2:latest" }, models.ToArray());
    }

    private static HttpClient CreateClient(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("http://localhost:11434/") };

    private static HttpResponseMessage JsonResponse(string content) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };

    private sealed class FixtureHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            responseFactory(request, cancellationToken);
    }
}

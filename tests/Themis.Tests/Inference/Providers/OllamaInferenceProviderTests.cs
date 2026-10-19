using System.Net;
using System.Text;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Models;
using Themis.Inference.Providers;

namespace Themis.Tests;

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
    public async Task CompleteAsync_WhenNoModelIsConfigured_ThrowsThemisConfigurationException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called.")));
        var provider = new OllamaInferenceProvider(httpClient, new OllamaOptions());

        await Assert.ThrowsExactlyAsync<ThemisConfigurationException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(string.Empty, [new ChatMessage("user", "Hello")], new()),
                CancellationToken.None));
    }

    [TestMethod]
    public async Task CompleteAsync_WhenFrequencyPenaltyIsRequested_ThrowsNotSupportedException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called.")));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(
                    string.Empty,
                    [new ChatMessage("user", "Hello")],
                    new(FrequencyPenalty: 0.5)),
                CancellationToken.None));

        StringAssert.Contains(exception.Message, "frequency penalties");
    }

    [TestMethod]
    public async Task CompleteAsync_WhenSeedExceedsOllamaRange_ThrowsNotSupportedException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called.")));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });

        await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(
                    string.Empty,
                    [new ChatMessage("user", "Hello")],
                    new(Seed: (long)int.MaxValue + 1)),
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
    public async Task CompleteAsync_WhenToolsAndJsonFormatAreRequested_MapsRequestAndToolCalls()
    {
        string? requestBody = null;
        using var schemaDocument = JsonDocument.Parse("""{"type":"object","properties":{"city":{"type":"string"}}}""");
        using var httpClient = CreateClient(new FixtureHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                {
                  "model": "qwen2.5:latest",
                  "message": {
                    "role": "assistant",
                    "content": "",
                    "tool_calls": [
                      { "function": { "name": "lookup", "arguments": { "city": "Paris" } } }
                    ]
                  }
                }
                """);
        }));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });

        var response = await provider.CompleteAsync(
            new InferenceRequest(
                string.Empty,
                [new ChatMessage("user", "Weather?")],
                new(StopSequences: ["stop"], Seed: 42),
                [new InferenceTool("lookup", "Looks up a city.", schemaDocument.RootElement)],
                new InferenceResponseFormat(schemaDocument.RootElement)),
            CancellationToken.None);

        Assert.IsNotNull(response.ToolCalls);
        Assert.AreEqual("lookup", response.ToolCalls[0].Name);
        Assert.AreEqual("Paris", response.ToolCalls[0].Arguments.GetProperty("city").GetString());
        using var json = JsonDocument.Parse(requestBody ?? throw new InvalidOperationException(
            "Ollama inference did not send a request body."));
        var root = json.RootElement;
        Assert.AreEqual(42, root.GetProperty("options").GetProperty("seed").GetInt32());
        Assert.AreEqual("stop", root.GetProperty("options").GetProperty("stop")[0].GetString());
        Assert.AreEqual("lookup", root.GetProperty("tools")[0].GetProperty("function").GetProperty("name").GetString());
        Assert.AreEqual("object", root.GetProperty("format").GetProperty("type").GetString());
    }

    [TestMethod]
    public async Task CompleteAsync_WhenToolCallHistoryIsPresent_MapsCallAndResultMessages()
    {
        string? requestBody = null;
        using var arguments = JsonDocument.Parse("""{"city":"Paris"}""");
        using var httpClient = CreateClient(new FixtureHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                {
                  "model": "qwen2.5:latest",
                  "message": { "role": "assistant", "content": "The result is clear." }
                }
                """);
        }));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });

        await provider.CompleteAsync(
            new InferenceRequest(
                string.Empty,
                [
                    new ChatMessage("assistant", string.Empty)
                    {
                        ToolCalls = [new InferenceToolCall("lookup", arguments.RootElement, "call-1")]
                    },
                    new ChatMessage("tool", "Paris")
                    {
                        ToolName = "lookup",
                        ToolCallId = "call-1"
                    }
                ],
                new()),
            CancellationToken.None);

        using var json = JsonDocument.Parse(requestBody ?? throw new InvalidOperationException(
            "Ollama inference did not send a request body."));
        var messages = json.RootElement.GetProperty("messages");
        Assert.AreEqual(
            "lookup",
            messages[0].GetProperty("tool_calls")[0].GetProperty("function").GetProperty("name").GetString());
        Assert.AreEqual("Paris", messages[0].GetProperty("tool_calls")[0]
            .GetProperty("function").GetProperty("arguments").GetProperty("city").GetString());
        Assert.AreEqual("lookup", messages[1].GetProperty("tool_name").GetString());
    }

    [TestMethod]
    public async Task StreamAsync_WhenOllamaReturnsChunks_StreamsTextAndFinalUsage()
    {
        string? requestBody = null;
        using var httpClient = CreateClient(new FixtureHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {"model":"qwen2.5:latest","message":{"role":"assistant","content":"Hello"},"done":false}
                    {"model":"qwen2.5:latest","message":{"role":"assistant","content":"!"},"done":true,"prompt_eval_count":5,"eval_count":2}
                    """,
                    Encoding.UTF8,
                    "application/x-ndjson")
            };
        }));
        var provider = new OllamaInferenceProvider(
            httpClient,
            new OllamaOptions { DefaultModel = "qwen2.5:latest" });
        var updates = new List<InferenceResponseUpdate>();

        await foreach (var update in provider.StreamAsync(
            new InferenceRequest(
                string.Empty,
                [new ChatMessage("user", "hello")],
                new()),
            CancellationToken.None))
            updates.Add(update);

        Assert.HasCount(2, updates);
        Assert.AreEqual("Hello", updates[0].Text);
        Assert.AreEqual("!", updates[1].Text);
        Assert.IsTrue(updates[1].IsFinal);
        Assert.AreEqual(new TokenUsage(5, 2), updates[1].Usage);
        using var json = JsonDocument.Parse(requestBody ?? throw new InvalidOperationException(
            "Ollama inference did not send a request body."));
        Assert.IsTrue(json.RootElement.GetProperty("stream").GetBoolean());
        Assert.IsTrue(provider.Capabilities.SupportsTools);
        Assert.IsTrue(provider.Capabilities.SupportsStructuredOutput);
        Assert.IsTrue(provider.Capabilities.SupportsStreaming);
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

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Core.Interfaces;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests.Inference.Providers;

[TestClass]
public sealed class LlamaCppChatInferenceProviderTests
{
    [TestMethod]
    public void AddThemisLlamaCppChat_WhenResolved_RegistersInferenceProvider()
    {
        var services = new ServiceCollection()
            .AddThemisLlamaCppChat(options => options.DefaultModel = "local-model");
        using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<LlamaCppChatInferenceProvider>(
            provider.GetRequiredService<IInferenceProvider>());
    }

    [TestMethod]
    public async Task CompleteAsync_WhenRequestHasSamplingOptions_SendsOpenAiRequestAndReturnsResponse()
    {
        string? requestBody = null;
        string? requestPath = null;
        using var httpClient = CreateClient(async (request, cancellationToken) =>
        {
            requestPath = request.RequestUri?.AbsolutePath;
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                {
                  "model": "Qwen3-0.6B-GGUF",
                  "choices": [
                    { "message": { "role": "assistant", "content": "Hello from Qwen." } }
                  ],
                  "usage": { "prompt_tokens": 8, "completion_tokens": 3 }
                }
                """);
        });
        var provider = CreateProvider(httpClient, new LlamaCppChatOptions
        {
            DefaultModel = "Qwen3-0.6B-GGUF"
        });

        var response = await provider.CompleteAsync(
            new InferenceRequest(
                string.Empty,
                [new ChatMessage("user", "Hello")],
                new(
                    Temperature: 0.35,
                    MaxTokens: 48,
                    TopP: 0.82,
                    StopSequences: ["<|im_end|>"],
                    Seed: 19,
                    FrequencyPenalty: 0.1,
                    PresencePenalty: 0.2)),
            CancellationToken.None);

        Assert.AreEqual("/v1/chat/completions", requestPath);
        Assert.AreEqual("Hello from Qwen.", response.Text);
        Assert.AreEqual("Qwen3-0.6B-GGUF", response.Model);
        Assert.AreEqual(new TokenUsage(8, 3), response.Usage);
        using var json = JsonDocument.Parse(requestBody ?? throw new InvalidOperationException(
            "llama.cpp inference did not send a request body."));
        var root = json.RootElement;
        Assert.AreEqual("Qwen3-0.6B-GGUF", root.GetProperty("model").GetString());
        Assert.AreEqual("user", root.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.AreEqual(0.35, root.GetProperty("temperature").GetDouble());
        Assert.AreEqual(48, root.GetProperty("max_tokens").GetInt32());
        Assert.AreEqual(0.82, root.GetProperty("top_p").GetDouble());
        Assert.AreEqual(19, root.GetProperty("seed").GetInt32());
        Assert.AreEqual(0.1, root.GetProperty("frequency_penalty").GetDouble());
        Assert.AreEqual(0.2, root.GetProperty("presence_penalty").GetDouble());
        Assert.AreEqual("<|im_end|>", root.GetProperty("stop")[0].GetString());
    }

    [TestMethod]
    public async Task CompleteAsync_WhenToolsAndJsonSchemaAreRequested_MapsRequestAndToolCalls()
    {
        string? requestBody = null;
        using var schema = JsonDocument.Parse("""{"type":"object","properties":{"city":{"type":"string"}}}""");
        using var parameters = JsonDocument.Parse("""{"type":"object","properties":{"city":{"type":"string"}}}""");
        using var httpClient = CreateClient(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": null,
                        "tool_calls": [
                          {
                            "id": "call-1",
                            "type": "function",
                            "function": { "name": "lookup", "arguments": "{\"city\":\"Oslo\"}" }
                          }
                        ]
                      }
                    }
                  ]
                }
                """);
        });
        var provider = CreateProvider(httpClient, new LlamaCppChatOptions { DefaultModel = "local-model" });

        var response = await provider.CompleteAsync(
            new InferenceRequest(
                string.Empty,
                [new ChatMessage("user", "Weather in Oslo?")],
                new(),
                [new InferenceTool("lookup", "Look up a city.", parameters.RootElement.Clone())],
                new InferenceResponseFormat(schema.RootElement.Clone(), "weather", "Weather result")),
            CancellationToken.None);

        Assert.AreEqual(string.Empty, response.Text);
        var toolCalls = response.ToolCalls
            ?? throw new InvalidOperationException("The response did not contain tool calls.");
        Assert.HasCount(1, toolCalls);
        Assert.AreEqual("lookup", toolCalls[0].Name);
        Assert.AreEqual("call-1", toolCalls[0].CallId);
        Assert.AreEqual("Oslo", toolCalls[0].Arguments.GetProperty("city").GetString());
        using var json = JsonDocument.Parse(requestBody ?? throw new InvalidOperationException(
            "llama.cpp inference did not send a request body."));
        var root = json.RootElement;
        Assert.AreEqual("lookup", root.GetProperty("tools")[0].GetProperty("function").GetProperty("name").GetString());
        Assert.AreEqual(
            "json_schema",
            root.GetProperty("response_format").GetProperty("type").GetString());
        Assert.AreEqual(
            "weather",
            root.GetProperty("response_format").GetProperty("json_schema").GetProperty("name").GetString());
    }

    [TestMethod]
    public async Task CompleteAsync_WhenServerReturnsAnError_ThrowsHttpRequestExceptionWithStatusAndBody()
    {
        using var httpClient = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("model is not loaded", Encoding.UTF8, "text/plain")
        }));
        var provider = CreateProvider(httpClient, new LlamaCppChatOptions { DefaultModel = "local-model" });

        var exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(string.Empty, [new ChatMessage("user", "Hello")], new()),
                CancellationToken.None));

        Assert.AreEqual(HttpStatusCode.BadRequest, exception.StatusCode);
        StringAssert.Contains(exception.Message, "model is not loaded");
    }

    [TestMethod]
    public async Task CompleteAsync_WhenServerReturnsNoChoices_ThrowsInvalidDataException()
    {
        using var httpClient = CreateClient((_, _) => Task.FromResult(JsonResponse("""{"choices":[]}""")));
        var provider = CreateProvider(httpClient, new LlamaCppChatOptions { DefaultModel = "local-model" });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(string.Empty, [new ChatMessage("user", "Hello")], new()),
                CancellationToken.None));
    }

    [TestMethod]
    public async Task CompleteAsync_WhenSeedIsOutsideProtocolRange_ThrowsNotSupportedException()
    {
        using var httpClient = CreateClient((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called."));
        var provider = CreateProvider(httpClient, new LlamaCppChatOptions { DefaultModel = "local-model" });

        await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(
                    string.Empty,
                    [new ChatMessage("user", "Hello")],
                    new(Seed: (long)int.MaxValue + 1)),
                CancellationToken.None));
    }

    [TestMethod]
    public async Task CompleteAsync_WhenCancellationIsRequested_PropagatesCancellation()
    {
        using var httpClient = CreateClient(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return JsonResponse("{}");
        });
        var provider = CreateProvider(httpClient, new LlamaCppChatOptions { DefaultModel = "local-model" });
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() =>
            provider.CompleteAsync(
                new InferenceRequest(string.Empty, [new ChatMessage("user", "Hello")], new()),
                cancellation.Token));
    }

    private static LlamaCppChatInferenceProvider CreateProvider(
        HttpClient httpClient,
        LlamaCppChatOptions options) =>
        new(httpClient, Options.Create(options));

    private static HttpClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) =>
        new(new FixtureHandler(handler));

    private static HttpResponseMessage JsonResponse(string content) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };

    private sealed class FixtureHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}

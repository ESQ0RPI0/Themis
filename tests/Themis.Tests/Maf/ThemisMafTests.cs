using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Maf;
using Themis.Maf.Extensions;
using Themis.Tests.Models;
using InferenceToolCall = Themis.Common.InferenceToolCall;
using TokenUsage = Themis.Common.TokenUsage;

namespace Themis.Tests;

[TestClass]
public sealed class ThemisMafTests
{
    [TestMethod]
    public void Create_WhenConfigurationIsNull_ThrowsArgumentNullException()
    {
        var services = new ServiceCollection();
        services.AddThemisMaf(options => options.Model = "test");
        services.AddSingleton<IInferenceProvider, TestDeterministicProvider>();
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<ThemisMafAgentFactory>();

        // Intentional null-forgiving value to verify the public argument guard.
        Assert.ThrowsExactly<ArgumentNullException>(() => factory.Create(null!));
    }

    [TestMethod]
    public async Task AddThemisMaf_WhenTestProviderIsInjected_ResolvesChatClient()
    {
        var services = new ServiceCollection();
        services.AddThemisMaf(options => options.Model = "test");
        services.AddSingleton<IInferenceProvider, TestDeterministicProvider>();
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            cancellationToken: CancellationToken.None);

        Assert.AreEqual("[test] hello", response.Text);
    }

    [TestMethod]
    public async Task AddThemisMaf_WhenDefaultsAreConfigured_UsesMafAndThemisOptions()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider
        {
            Usage = new TokenUsage(9, 4)
        };
        services.AddThemisMaf(
            options =>
            {
                options.Model = "maf-model";
                options.Temperature = 0.4;
                options.MaxOutputTokens = 123;
                options.TopP = 0.7;
                options.StopSequences = ["configured-stop"];
                options.Seed = 11;
            },
            configureThemis: options => options.Model = "themis-model",
            configureServices: configuredServices =>
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            cancellationToken: CancellationToken.None);

        Assert.AreEqual("maf reply", response.Text);
        Assert.AreEqual(9L, response.Usage?.InputTokenCount);
        Assert.AreEqual(4L, response.Usage?.OutputTokenCount);
        Assert.AreEqual("themis-model", provider.GetRequiredService<IOptions<ThemisOptions>>().Value.Model);
        var request = inferenceProvider.Request;
        Assert.IsNotNull(request);
        Assert.AreEqual("maf-model", request.Model);
        Assert.AreEqual(0.4, request.Options.Temperature);
        Assert.AreEqual(123, request.Options.MaxTokens);
        Assert.AreEqual(0.7, request.Options.TopP);
        CollectionAssert.AreEqual(new[] { "configured-stop" }, request.Options.StopSequences?.ToArray());
        Assert.AreEqual(11L, request.Options.Seed);
        Assert.IsNotNull(provider.GetRequiredService<ThemisMafAgentFactory>());
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenChatOptionsAreProvided_OverridesConfiguredDefaults()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider();
        services.AddThemisMaf(
            options =>
            {
                options.Temperature = 0.4;
                options.MaxOutputTokens = 123;
                options.TopP = 0.7;
            },
            configureServices: configuredServices =>
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var chatOptions = new ChatOptions
        {
            Temperature = 0.9f,
            MaxOutputTokens = 321,
            TopP = 0.2f,
            StopSequences = ["finish"],
            Seed = 77,
            FrequencyPenalty = 0.1f,
            PresencePenalty = 0.3f
        };

        await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            chatOptions,
            CancellationToken.None);

        var request = inferenceProvider.Request;
        Assert.IsNotNull(request);
        Assert.AreEqual((double)0.9f, request.Options.Temperature);
        Assert.AreEqual(321, request.Options.MaxTokens);
        Assert.AreEqual((double)0.2f, request.Options.TopP);
        CollectionAssert.AreEqual(new[] { "finish" }, request.Options.StopSequences?.ToArray());
        Assert.AreEqual(77L, request.Options.Seed);
        Assert.AreEqual((double)0.1f, request.Options.FrequencyPenalty);
        Assert.AreEqual((double)0.3f, request.Options.PresencePenalty);
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenModelIdIsProvided_UsesRequestedModel()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider();
        services.AddThemisMaf(
            options => options.Model = "configured-model",
            configureServices: configuredServices =>
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            new ChatOptions { ModelId = "request-model" },
            CancellationToken.None);

        Assert.AreEqual("request-model", inferenceProvider.Request?.Model);
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenToolsAreEnabled_MapsFunctionSchema()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider(new(SupportsTools: true));
        services.AddThemisMaf(
            options => options.EnableToolCalls = true,
            configureServices: configuredServices =>
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var tool = AIFunctionFactory.Create(
            (string city) => city,
            "lookup",
            "Looks up a city.");

        await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "Weather?")],
            new ChatOptions { Tools = [tool] },
            CancellationToken.None);

        var request = inferenceProvider.Request;
        Assert.IsNotNull(request?.Tools);
        Assert.AreEqual("lookup", request.Tools[0].Name);
        Assert.AreEqual("Looks up a city.", request.Tools[0].Description);
        Assert.AreEqual(JsonValueKind.Object, request.Tools[0].Parameters.ValueKind);
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenToolsAreDisabled_ThrowsInformativeNotSupportedException()
    {
        var services = new ServiceCollection();
        services.AddThemisMaf(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(
                    new RecordingInferenceProvider(new(SupportsTools: true))));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var tool = AIFunctionFactory.Create((string city) => city, "lookup", "Looks up a city.");

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            client.GetResponseAsync(
                [new ChatMessage(ChatRole.User, "Weather?")],
                new ChatOptions { Tools = [tool] },
                CancellationToken.None));

        StringAssert.Contains(exception.Message, "EnableToolCalls");
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenProviderDoesNotSupportTools_ThrowsInformativeNotSupportedException()
    {
        var services = new ServiceCollection();
        services.AddThemisMaf(
            options => options.EnableToolCalls = true,
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(new RecordingInferenceProvider()));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var tool = AIFunctionFactory.Create((string city) => city, "lookup", "Looks up a city.");

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            client.GetResponseAsync(
                [new ChatMessage(ChatRole.User, "Weather?")],
                new ChatOptions { Tools = [tool] },
                CancellationToken.None));

        StringAssert.Contains(exception.Message, "does not support them");
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenJsonFormatIsEnabled_MapsSchema()
    {
        using var schemaDocument = JsonDocument.Parse("""{"type":"object","properties":{"ok":{"type":"boolean"}}}""");
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider(new(SupportsStructuredOutput: true));
        services.AddThemisMaf(
            options => options.EnableStructuredOutput = true,
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "Return JSON.")],
            new ChatOptions
            {
                ResponseFormat = ChatResponseFormat.ForJsonSchema(schemaDocument.RootElement)
            },
            CancellationToken.None);

        Assert.IsNotNull(inferenceProvider.Request?.ResponseFormat?.JsonSchema);
        Assert.AreEqual(
            "object",
            inferenceProvider.Request.ResponseFormat.JsonSchema.Value.GetProperty("type").GetString());
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenProviderDoesNotSupportJsonFormat_ThrowsInformativeNotSupportedException()
    {
        using var schemaDocument = JsonDocument.Parse("""{"type":"object"}""");
        var services = new ServiceCollection();
        services.AddThemisMaf(
            options => options.EnableStructuredOutput = true,
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(new RecordingInferenceProvider()));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            client.GetResponseAsync(
                [new ChatMessage(ChatRole.User, "Return JSON.")],
                new ChatOptions
                {
                    ResponseFormat = ChatResponseFormat.ForJsonSchema(schemaDocument.RootElement)
                },
                CancellationToken.None));

        StringAssert.Contains(exception.Message, "does not support it");
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenToolCallHistoryIsProvided_MapsCallsAndResults()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider();
        services.AddThemisMaf(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var assistantMessage = new ChatMessage(
            ChatRole.Assistant,
            [new FunctionCallContent(
                "call-1",
                "lookup",
                new Dictionary<string, object?> { ["city"] = "Paris" })]);
        var toolMessage = new ChatMessage(
            ChatRole.Tool,
            [new FunctionResultContent("call-1", new { temperature = 18 })])
        {
            AuthorName = "lookup"
        };

        await client.GetResponseAsync([assistantMessage, toolMessage], cancellationToken: CancellationToken.None);

        var request = inferenceProvider.Request;
        Assert.IsNotNull(request);
        Assert.AreEqual("lookup", request.Messages[0].ToolCalls?[0].Name);
        Assert.AreEqual("call-1", request.Messages[1].ToolCallId);
        Assert.AreEqual("lookup", request.Messages[1].ToolName);
        using var result = JsonDocument.Parse(request.Messages[1].Content);
        Assert.AreEqual(18, result.RootElement.GetProperty("temperature").GetInt32());
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenMultipleToolResultsAreProvided_MapsEachResultSeparately()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider();
        services.AddThemisMaf(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var assistantMessage = new ChatMessage(
            ChatRole.Assistant,
            [
                new FunctionCallContent(
                    "call-1",
                    "lookup",
                    new Dictionary<string, object?> { ["city"] = "Paris" }),
                new FunctionCallContent(
                    "call-2",
                    "lookup",
                    new Dictionary<string, object?> { ["city"] = "London" })
            ]);
        var toolMessage = new ChatMessage(
            ChatRole.Tool,
            [
                new FunctionResultContent("call-1", new { temperature = 18 }),
                new FunctionResultContent("call-2", new { humidity = 60 })
            ])
        {
            AuthorName = "lookup"
        };

        await client.GetResponseAsync(
            [assistantMessage, toolMessage, new ChatMessage(ChatRole.User, "continue")],
            cancellationToken: CancellationToken.None);

        var request = inferenceProvider.Request;
        Assert.IsNotNull(request);
        Assert.HasCount(4, request.Messages);
        Assert.AreEqual("call-1", request.Messages[0].ToolCalls?[0].CallId);
        Assert.AreEqual("call-2", request.Messages[0].ToolCalls?[1].CallId);
        Assert.AreEqual("call-1", request.Messages[1].ToolCallId);
        Assert.AreEqual("lookup", request.Messages[1].ToolName);
        using var firstResult = JsonDocument.Parse(request.Messages[1].Content);
        Assert.AreEqual(18, firstResult.RootElement.GetProperty("temperature").GetInt32());
        Assert.AreEqual("call-2", request.Messages[2].ToolCallId);
        Assert.AreEqual("lookup", request.Messages[2].ToolName);
        using var secondResult = JsonDocument.Parse(request.Messages[2].Content);
        Assert.AreEqual(60, secondResult.RootElement.GetProperty("humidity").GetInt32());
        Assert.AreEqual("continue", request.Messages[3].Content);
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_WhenStreamingIsEnabled_UsesProviderStream()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider(new(SupportsStreaming: true));
        services.AddThemisMaf(
            options => options.EnableStreaming = true,
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var updates = new List<ChatResponseUpdate>();

        await foreach (var update in client.GetStreamingResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            cancellationToken: CancellationToken.None))
            updates.Add(update);

        Assert.IsTrue(inferenceProvider.StreamingCalled);
        CollectionAssert.AreEqual(new[] { "Hello", "!" }, updates.Select(static update => update.Text).ToArray());
        var usage = updates[^1].AdditionalProperties?["rldc.usage"] as UsageDetails;
        Assert.IsNotNull(usage);
        Assert.AreEqual(5L, usage.InputTokenCount);
        Assert.AreEqual(2L, usage.OutputTokenCount);
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_WhenStreamingIsDisabled_UsesBufferedResponse()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider(new(SupportsStreaming: true));
        services.AddThemisMaf(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var updates = new List<ChatResponseUpdate>();

        await foreach (var update in client.GetStreamingResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            cancellationToken: CancellationToken.None))
            updates.Add(update);

        Assert.IsFalse(inferenceProvider.StreamingCalled);
        Assert.AreEqual("maf reply", string.Concat(updates.Select(static update => update.Text)));
    }

    [TestMethod]
    public async Task GetStreamingResponseAsync_WhenProviderDoesNotSupportStreaming_ThrowsInformativeNotSupportedException()
    {
        var services = new ServiceCollection();
        services.AddThemisMaf(
            options => options.EnableStreaming = true,
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(new RecordingInferenceProvider()));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            CollectUpdatesAsync(client.GetStreamingResponseAsync(
                [new ChatMessage(ChatRole.User, "hello")],
                cancellationToken: CancellationToken.None)));

        StringAssert.Contains(exception.Message, "does not support it");
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenProviderReturnsToolCall_MapsFunctionCallContent()
    {
        using var arguments = JsonDocument.Parse("""{"city":"Paris"}""");
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider
        {
            ToolCalls = [new InferenceToolCall("lookup", arguments.RootElement, "call-1")]
        };
        services.AddThemisMaf(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "Weather?")],
            cancellationToken: CancellationToken.None);

        Assert.HasCount(1, response.Messages);
        var responseMessage = response.Messages[0];
        Assert.IsNotNull(responseMessage);
        var functionCall = responseMessage.Contents.OfType<FunctionCallContent>().Single();
        Assert.AreEqual("lookup", functionCall.Name);
        Assert.AreEqual("call-1", functionCall.CallId);
        Assert.IsNotNull(functionCall.Arguments);
        Assert.IsTrue(functionCall.Arguments.ContainsKey("city"));
    }

    private sealed class RecordingInferenceProvider : IInferenceProvider
    {
        private readonly InferenceProviderCapabilities _capabilities;

        public RecordingInferenceProvider(InferenceProviderCapabilities? capabilities = null)
        {
            _capabilities = capabilities ?? InferenceProviderCapabilities.None;
        }

        public InferenceProviderCapabilities Capabilities => _capabilities;

        public InferenceRequest? Request { get; private set; }
        public bool StreamingCalled { get; private set; }
        public IReadOnlyList<InferenceToolCall>? ToolCalls { get; init; }
        public TokenUsage? Usage { get; init; }

        public Task<InferenceResponse> CompleteAsync(
            InferenceRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();
            Request = request;
            return Task.FromResult(new InferenceResponse(
                "maf reply",
                request.Model,
                Usage: Usage,
                ToolCalls: ToolCalls));
        }

        public async IAsyncEnumerable<InferenceResponseUpdate> StreamAsync(
            InferenceRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();
            StreamingCalled = true;
            Request = request;
            yield return new InferenceResponseUpdate("Hello", request.Model);
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new InferenceResponseUpdate(
                "!",
                request.Model,
                Usage: new TokenUsage(5, 2),
                IsFinal: true);
        }
    }

    private static async Task<List<ChatResponseUpdate>> CollectUpdatesAsync(
        IAsyncEnumerable<ChatResponseUpdate> updates)
    {
        var result = new List<ChatResponseUpdate>();
        await foreach (var update in updates)
            result.Add(update);
        return result;
    }
}

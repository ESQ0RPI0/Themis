using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

[TestClass]
public sealed class LlamaCppChatIntegrationTests
{
    [TestMethod]
    [TestCategory("LlamaCppChatIntegration")]
    public async Task CompleteAsync_WhenQwenServerIsConfigured_ReturnsChatText()
    {
        var endpoint = Environment.GetEnvironmentVariable("THEMIS_LLAMACPP_CHAT_ENDPOINT");
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            Assert.Inconclusive(
                "Set THEMIS_LLAMACPP_CHAT_ENDPOINT to a live llama.cpp OpenAI-compatible chat-completions endpoint.");
            return;
        }
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var configuredEndpoint) ||
            configuredEndpoint is null)
        {
            Assert.Fail("THEMIS_LLAMACPP_CHAT_ENDPOINT must be an absolute URI.");
            return;
        }

        var model = Environment.GetEnvironmentVariable("THEMIS_LLAMACPP_CHAT_MODEL");
        if (string.IsNullOrWhiteSpace(model))
            model = "Qwen3-0.6B-GGUF";

        using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        var provider = new LlamaCppChatInferenceProvider(
            httpClient,
            Options.Create(new LlamaCppChatOptions
            {
                ChatCompletionsEndpoint = configuredEndpoint,
                DefaultModel = model
            }));

        var response = await provider.CompleteAsync(
            new InferenceRequest(
                model,
                [new ChatMessage("user", "Reply with one short greeting.")],
                new(Temperature: 0, MaxTokens: 32, TopP: 1)),
            CancellationToken.None);

        Assert.IsFalse(string.IsNullOrWhiteSpace(response.Text));
        Assert.AreEqual(model, response.Model);
    }
}

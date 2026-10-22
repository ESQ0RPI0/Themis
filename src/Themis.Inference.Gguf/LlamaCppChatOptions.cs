namespace Themis.Inference.Gguf.Runtime;

/// <summary>Configures chat-completions requests to an externally managed llama.cpp server.</summary>
public sealed class LlamaCppChatOptions
{
    /// <summary>Gets or sets the OpenAI-compatible chat-completions endpoint.</summary>
    public Uri ChatCompletionsEndpoint { get; set; } =
        new("http://localhost:8080/v1/chat/completions");

    /// <summary>Gets or sets the model identifier used when a request does not specify one.</summary>
    public string? DefaultModel { get; set; }
}

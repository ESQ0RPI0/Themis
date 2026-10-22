using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Core.Interfaces;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Registers conversational inference through an external llama.cpp server.</summary>
public static class LlamaCppChatServiceCollectionExtensions
{
    private const string HttpClientName = "Themis.LlamaCppChat";

    /// <summary>Registers the llama.cpp chat-completions provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional endpoint and default-model configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisLlamaCppChat(
        this IServiceCollection services,
        Action<LlamaCppChatOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<LlamaCppChatOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.AddHttpClient(HttpClientName);
        services.TryAddTransient(provider => new LlamaCppChatInferenceProvider(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
            provider.GetRequiredService<IOptions<LlamaCppChatOptions>>(),
            provider.GetService<ILogger<LlamaCppChatInferenceProvider>>()));
        services.TryAddTransient<IInferenceProvider>(provider =>
            provider.GetRequiredService<LlamaCppChatInferenceProvider>());
        return services;
    }
}

#pragma warning disable CS0618 // This wrapper intentionally adapts the legacy options type.
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Themis.Inference.Gguf;

/// <summary>Legacy provider name for RLCD GGUF inference.</summary>
[Obsolete("This legacy API is deprecated and will be removed in a future major version. Use RlcdGgufDecisionInferenceProvider instead.")]
public sealed class LayaGgufDecisionInferenceProvider : RlcdGgufDecisionInferenceProvider
{
    /// <summary>Creates a provider using legacy GGUF configuration types.</summary>
    /// <param name="httpClient">HTTP client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for bundle lifecycle and inference events.</param>
    public LayaGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<LayaGgufOptions> options,
        ILogger<LayaGgufDecisionInferenceProvider>? logger = null)
        : base(httpClient, ConvertOptions(options), logger)
    {
    }

    private static IOptions<RlcdGgufOptions> ConvertOptions(IOptions<LayaGgufOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Options.Create<RlcdGgufOptions>(options.Value);
    }
}
#pragma warning restore CS0618

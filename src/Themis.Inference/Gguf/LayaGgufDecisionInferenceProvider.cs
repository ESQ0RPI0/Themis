using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Themis.Inference.Gguf;

#pragma warning disable CS0618 // Preserve the obsolete public compatibility provider.
/// <summary>Compatibility provider for legacy Laya GGUF decision inference.</summary>
[Obsolete("Replace this legacy Laya provider with Themis.Inference.Gguf.Runtime.RlcdGgufDecisionInferenceProvider from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public sealed class LayaGgufDecisionInferenceProvider : RlcdGgufDecisionInferenceProvider
{
    /// <summary>Creates a compatibility provider using legacy Laya options.</summary>
    /// <param name="httpClient">Client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for provider events.</param>
    public LayaGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<LayaGgufOptions> options,
        ILogger<LayaGgufDecisionInferenceProvider>? logger = null)
        : base(httpClient, Options.Create<RlcdGgufOptions>(ConvertOptions(options)), logger)
    {
    }

    private static RlcdGgufOptions ConvertOptions(IOptions<LayaGgufOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new RlcdGgufOptions
        {
            BundleDirectory = options.Value.BundleDirectory,
            EmbeddingsEndpoint = options.Value.EmbeddingsEndpoint
        };
    }
}
#pragma warning restore CS0618

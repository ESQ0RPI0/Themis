using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Themis.Inference.Gguf;

/// <summary>Compatibility provider for RLCD GGUF decision inference.</summary>
[Obsolete("Use Themis.Inference.Gguf.Runtime.RlcdGgufDecisionInferenceProvider from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public class RlcdGgufDecisionInferenceProvider : Runtime.RlcdGgufDecisionInferenceProvider
{
    /// <summary>Creates a compatibility provider using the legacy configuration type.</summary>
    /// <param name="httpClient">Client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for provider events.</param>
    public RlcdGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<RlcdGgufOptions> options,
        ILogger? logger = null)
        : base(httpClient, ConvertOptions(options), logger)
    {
    }

    private static IOptions<Runtime.RlcdGgufOptions> ConvertOptions(IOptions<RlcdGgufOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Options.Create<Runtime.RlcdGgufOptions>(new Runtime.RlcdGgufOptions
        {
            BundleDirectory = options.Value.BundleDirectory,
            EmbeddingsEndpoint = options.Value.EmbeddingsEndpoint
        });
    }
}

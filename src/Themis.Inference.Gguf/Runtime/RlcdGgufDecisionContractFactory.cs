using Themis.Inference.Tokenizers;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Creates the built-in RLCD GGUF contract for a resolved bundle.</summary>
internal sealed class RlcdGgufDecisionContractFactory : IRlcdGgufDecisionContractFactory
{
    /// <inheritdoc />
    public bool CanHandle(RlcdGgufModelManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return manifest.Runtime.Equals("llama.cpp-embeddings", StringComparison.OrdinalIgnoreCase) &&
               manifest.ContractType.Equals("rlcd-gguf-v1", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public IRlcdGgufDecisionContract Create(RlcdGgufDecisionContractContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var tokenizer = ThemisRlcdTokenizer.Load(
            context.TokenizerPath
            ?? throw new InvalidDataException("Built-in RLCD GGUF manifests require tokenizerFile."));
        var head = new RlcdGgufDecisionHead(
            context.HeadPath
                ?? throw new InvalidDataException("Built-in RLCD GGUF manifests require headFile."),
            context.Manifest.HiddenSize,
            context.Manifest.HeadLayers);
        return new RlcdGgufDecisionContract(context.Manifest, tokenizer, head);
    }
}

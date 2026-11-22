namespace Themis.Inference.Gguf.Runtime;

/// <summary>Provides resolved files and metadata used to create an RLCD GGUF decision contract.</summary>
/// <param name="Manifest">Validated RLCD GGUF manifest.</param>
/// <param name="ArtifactPaths">Resolved paths for all validated declared artifacts.</param>
/// <param name="ModelPath">Resolved GGUF backbone path, when the manifest declares one.</param>
/// <param name="TokenizerPath">Resolved tokenizer path, when the manifest declares one.</param>
/// <param name="HeadPath">Resolved decision-head path, when the manifest declares one.</param>
public sealed record RlcdGgufDecisionContractContext(
    RlcdGgufModelManifest Manifest,
    IReadOnlyDictionary<string, string> ArtifactPaths,
    string ModelPath,
    string? TokenizerPath,
    string? HeadPath);

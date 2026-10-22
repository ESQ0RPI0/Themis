namespace Themis.Inference.Gguf;

/// <summary>Compatibility manifest type for RLCD GGUF bundles.</summary>
[Obsolete("Use Themis.Inference.Gguf.Runtime.RlcdGgufModelManifest from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public record RlcdGgufModelManifest : Runtime.RlcdGgufModelManifest;

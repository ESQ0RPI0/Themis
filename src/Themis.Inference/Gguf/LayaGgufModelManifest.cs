namespace Themis.Inference.Gguf;

/// <summary>Legacy manifest type name for RLCD GGUF bundles.</summary>
[Obsolete("This legacy API is deprecated and will be removed in a future major version. Use RlcdGgufModelManifest instead.")]
public sealed record LayaGgufModelManifest : RlcdGgufModelManifest;

namespace Themis.Inference.Gguf;

/// <summary>Compatibility manifest type for legacy Laya GGUF bundles.</summary>
[Obsolete("Replace this legacy Laya manifest type with Themis.Inference.Gguf.Runtime.RlcdGgufModelManifest from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public sealed record LayaGgufModelManifest : RlcdGgufModelManifest;

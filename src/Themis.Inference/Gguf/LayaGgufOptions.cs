namespace Themis.Inference.Gguf;

/// <summary>Compatibility options type for legacy Laya GGUF inference.</summary>
[Obsolete("Replace this legacy Laya options type with Themis.Inference.Gguf.Runtime.RlcdGgufOptions from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public sealed class LayaGgufOptions : RlcdGgufOptions;

using Themis.Inference.Artifacts;

namespace Themis.Inference.Providers;

/// <summary>Provides resolved artifacts and manifest metadata for one ONNX decision contract.</summary>
/// <param name="Manifest">Validated artifact manifest.</param>
/// <param name="ModelPath">Resolved ONNX model file path.</param>
/// <param name="ArtifactPaths">Resolved paths for all validated declared artifacts, keyed by bundle-relative path.</param>
/// <param name="TokenizerPath">Resolved tokenizer path, when the manifest declares one.</param>
public sealed record OnnxDecisionContractContext(
    InferenceArtifactManifest Manifest,
    IReadOnlyDictionary<string, string> ArtifactPaths,
    string ModelPath,
    string? TokenizerPath);

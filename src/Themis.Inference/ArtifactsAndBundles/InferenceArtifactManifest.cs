using Themis.Inference.Models;
using Themis.Inference.Onnx;
using System.Text.Json.Serialization;

namespace Themis.Inference.Artifacts;

/// <summary>Defines the compatibility contract for a local ONNX model bundle.</summary>
public sealed record InferenceArtifactManifest
{
    /// <summary>Gets the manifest schema version.</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; }

    /// <summary>Gets the stable model identifier.</summary>
    [JsonPropertyName("modelId")]
    public required string ModelId { get; init; }

    /// <summary>Gets the model architecture identifier.</summary>
    [JsonPropertyName("architecture")]
    public required string Architecture { get; init; }

    /// <summary>Gets the runtime format used by the model file.</summary>
    [JsonPropertyName("runtime")]
    public string Runtime { get; init; } = "onnx";

    /// <summary>Gets the model contract kind.</summary>
    [JsonPropertyName("contractType")]
    public string ContractType { get; init; } = "typed-heads";

    /// <summary>Gets the RLCD-specific contract kind when present.</summary>
    [JsonPropertyName("rlcdContractType")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RlcdContractType { get; init; }

    /// <summary>Gets the weights file path relative to the bundle root.</summary>
    [JsonPropertyName("weightsFile")]
    public required string WeightsFile { get; init; }

    /// <summary>Gets the tokenizer file path relative to the bundle root.</summary>
    [JsonPropertyName("tokenizerFile")]
    public required string TokenizerFile { get; init; }

    /// <summary>Gets the tokenizer serialization format expected by the bundle.</summary>
    [JsonPropertyName("tokenizerFormat")]
    public string TokenizerFormat { get; init; } = "huggingface-tokenizer-json";

    /// <summary>Gets the ONNX model file path relative to the bundle root.</summary>
    [JsonPropertyName("onnxModelFile")]
    public required string OnnxModelFile { get; init; }

    /// <summary>Gets the typed-head ONNX input and output contract.</summary>
    [JsonPropertyName("typedHeadsModelContract")]
    public TypedHeadsModelContract? TypedHeadsModelContract { get; init; }

    /// <summary>Gets the optional RLCD ONNX tensor contract.</summary>
    [JsonPropertyName("rlcdModelContract")]
    public RlcdOnnxModelContract? RlcdModelContract { get; init; }

    /// <summary>Gets the legacy optional RLCD ONNX tensor contract.</summary>
    [JsonPropertyName("layaModelContract")]
    [Obsolete("Use Themis.Inference.Artifacts.InferenceArtifactManifest.RlcdModelContract from the Themis.Inference package for new code. This serialized Laya alias remains for compatibility and will be removed in the next major version.")]
#pragma warning disable CS0618 // Retain the legacy CLR type for compatibility with existing manifests.
    public LayaOnnxModelContract? LayaModelContract { get; init; }
#pragma warning restore CS0618

    /// <summary>Gets the optional standard Transformers ONNX contract.</summary>
    [JsonPropertyName("transformersModelContract")]
    public TransformersOnnxModelContract? TransformersModelContract { get; init; }

    /// <summary>Gets the expected input tensor shape.</summary>
    [JsonPropertyName("inputShape")]
    public required IReadOnlyList<long> InputShape { get; init; }

    /// <summary>Gets expected output tensor shapes keyed by typed decision head.</summary>
    [JsonPropertyName("outputShapes")]
    public required IReadOnlyDictionary<string, IReadOnlyList<long>> OutputShapes { get; init; }

    /// <summary>Gets the files whose presence and optional checksums are validated.</summary>
    [JsonPropertyName("files")]
    public required IReadOnlyList<InferenceArtifactFile> Files { get; init; }

    /// <summary>Gets the source metadata used to create the bundle.</summary>
    [JsonPropertyName("source")]
    public InferenceArtifactSource? Source { get; init; }
}

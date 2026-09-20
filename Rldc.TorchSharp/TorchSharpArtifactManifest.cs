using System.Text.Json.Serialization;

namespace Rldc.TorchSharp;

/// <summary>Defines the compatibility contract for a local TorchSharp model bundle.</summary>
public sealed record TorchSharpArtifactManifest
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
    public string Runtime { get; init; } = "torchscript";

    /// <summary>Gets the model contract kind.</summary>
    [JsonPropertyName("contractType")]
    public string ContractType { get; init; } = "typed-heads";

    /// <summary>Gets the weights file path relative to the bundle root.</summary>
    [JsonPropertyName("weightsFile")]
    public required string WeightsFile { get; init; }

    /// <summary>Gets the tokenizer file path relative to the bundle root.</summary>
    [JsonPropertyName("tokenizerFile")]
    public required string TokenizerFile { get; init; }

    /// <summary>Gets the tokenizer serialization format expected by the bundle.</summary>
    [JsonPropertyName("tokenizerFormat")]
    public string TokenizerFormat { get; init; } = "huggingface-tokenizer-json";

    /// <summary>Gets the TorchScript model file path relative to the bundle root.</summary>
    [JsonPropertyName("scriptedModelFile")]
    public string ScriptedModelFile { get; init; } = string.Empty;

    /// <summary>Gets the optional ONNX model file path relative to the bundle root.</summary>
    [JsonPropertyName("onnxModelFile")]
    public string? OnnxModelFile { get; init; }

    /// <summary>Gets the scripted model input and output contract.</summary>
    [JsonPropertyName("scriptedModelContract")]
    public TorchScriptModelContract? ScriptedModelContract { get; init; }

    /// <summary>Gets the optional Laya ONNX tensor contract.</summary>
    [JsonPropertyName("layaModelContract")]
    public LayaOnnxModelContract? LayaModelContract { get; init; }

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
    public required IReadOnlyList<TorchSharpArtifactFile> Files { get; init; }
}

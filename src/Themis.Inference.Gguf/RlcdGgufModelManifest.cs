using System.Text.Json;
using System.Text.Json.Serialization;
using Themis.Inference.Artifacts;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Describes the separate GGUF backbone and typed RLCD decision head.</summary>
public record RlcdGgufModelManifest
{
    /// <summary>Gets the manifest schema version.</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>Gets the model identifier returned by the provider.</summary>
    [JsonPropertyName("modelId")]
    public required string ModelId { get; init; }

    /// <summary>Gets the inference runtime expected by the bundle.</summary>
    [JsonPropertyName("runtime")]
    public string Runtime { get; init; } = "llama.cpp-embeddings";

    /// <summary>Gets the decision-contract kind declared by the bundle.</summary>
    [JsonPropertyName("contractType")]
    public string ContractType { get; init; } = "rlcd-gguf-v1";

    /// <summary>Gets the GGUF backbone path relative to the bundle root.</summary>
    [JsonPropertyName("modelFile")]
    public required string ModelFile { get; init; }

    /// <summary>Gets the safetensors decision head path relative to the bundle root.</summary>
    [JsonPropertyName("headFile")]
    public string? HeadFile { get; init; }

    /// <summary>Gets the Hugging Face tokenizer path relative to the bundle root.</summary>
    [JsonPropertyName("tokenizerFile")]
    public string? TokenizerFile { get; init; }

    /// <summary>Gets the model configuration path relative to the bundle root.</summary>
    [JsonPropertyName("configFile")]
    public string? ConfigFile { get; init; }

    /// <summary>Gets the maximum number of input tokens.</summary>
    [JsonPropertyName("sequenceLength")]
    public int SequenceLength { get; init; }

    /// <summary>Gets the maximum prompt-and-options budget used by the decision head.</summary>
    [JsonPropertyName("headSequenceLength")]
    public int HeadSequenceLength { get; init; }

    /// <summary>Gets the encoder hidden-state width.</summary>
    [JsonPropertyName("hiddenSize")]
    public int HiddenSize { get; init; }

    /// <summary>Gets the number of Transformer layers in the decision head.</summary>
    [JsonPropertyName("headLayers")]
    public int HeadLayers { get; init; }

    /// <summary>Gets the optional calibration temperatures by question type.</summary>
    [JsonPropertyName("temperature")]
    public IReadOnlyList<double>? Temperature { get; init; }

    /// <summary>Gets optional calibration temperatures by question type and option count.</summary>
    [JsonPropertyName("temperatureByOptions")]
    public IReadOnlyDictionary<string, double>? TemperatureByOptions { get; init; }

    /// <summary>Gets the files whose presence and optional checksums are validated.</summary>
    [JsonPropertyName("files")]
    public required IReadOnlyList<InferenceArtifactFile> Files { get; init; }

    /// <summary>Gets the source metadata used to create the bundle.</summary>
    [JsonPropertyName("source")]
    public InferenceArtifactSource? Source { get; init; }

    /// <summary>Gets contract-specific manifest properties not defined by the shared GGUF bundle schema.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? CustomMetadata { get; init; }
}

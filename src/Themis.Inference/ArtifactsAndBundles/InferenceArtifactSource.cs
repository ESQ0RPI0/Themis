using System.Text.Json.Serialization;

namespace Themis.Inference.Artifacts;

/// <summary>Describes the source repository and files used to create a model bundle.</summary>
public sealed record InferenceArtifactSource
{
    /// <summary>Gets the source repository identifier.</summary>
    [JsonPropertyName("repositoryId")]
    public required string RepositoryId { get; init; }

    /// <summary>Gets the source revision.</summary>
    [JsonPropertyName("revision")]
    public required string Revision { get; init; }

    /// <summary>Gets the source model file path.</summary>
    [JsonPropertyName("modelFile")]
    public required string ModelFile { get; init; }

    /// <summary>Gets the source tokenizer file path.</summary>
    [JsonPropertyName("tokenizerFile")]
    public required string TokenizerFile { get; init; }
}

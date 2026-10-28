using System.Text.Json.Serialization;

namespace Themis.Inference.Artifacts;

/// <summary>Describes one file required by a local model bundle.</summary>
public sealed record InferenceArtifactFile
{
    /// <summary>Gets the bundle-relative file path.</summary>
    [JsonPropertyName("path")]
    public required string Path { get; init; }

    /// <summary>Gets the expected SHA-256 hash, or <see langword="null"/> when unchecked.</summary>
    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }

    /// <summary>Gets the expected file length, or <see langword="null"/> when unchecked.</summary>
    [JsonPropertyName("byteLength")]
    public long? ByteLength { get; init; }
}

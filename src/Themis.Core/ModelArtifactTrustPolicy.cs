using System.Text.Json.Serialization;
using Themis.Common.Exceptions;

namespace Themis.Core;

/// <summary>Defines host-owned integrity requirements for a remotely acquired model artifact.</summary>
public sealed record ModelArtifactTrustPolicy
{
    /// <summary>Gets whether the reference revision must be a full immutable commit SHA.</summary>
    [JsonPropertyName("requireImmutableRevision")]
    public bool RequireImmutableRevision { get; init; } = true;

    /// <summary>Gets an optional exact revision that the model reference must use.</summary>
    [JsonPropertyName("expectedRevision")]
    public string? ExpectedRevision { get; init; }

    /// <summary>Gets an optional externally configured SHA-256 for the downloaded manifest.</summary>
    [JsonPropertyName("expectedManifestSha256")]
    public string? ExpectedManifestSha256 { get; init; }

    /// <summary>Gets externally configured SHA-256 values keyed by repository artifact path.</summary>
    [JsonPropertyName("expectedFileSha256")]
    public IReadOnlyDictionary<string, string> ExpectedFileSha256 { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Validates a model reference against this trust policy.</summary>
    /// <param name="reference">Model repository reference supplied to the acquisition source.</param>
    /// <exception cref="ThemisConfigurationException">The reference or trust policy is incomplete or inconsistent.</exception>
    public void Validate(ModelArtifactReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.RepositoryId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.Revision);

        if (!string.IsNullOrWhiteSpace(ExpectedRevision) &&
            !string.Equals(
                ExpectedRevision,
                reference.Revision,
                StringComparison.Ordinal))
        {
            throw new ThemisConfigurationException(
                $"Model artifact revision '{reference.Revision}' does not match the expected trust-policy revision '{ExpectedRevision}'.");
        }
        if (RequireImmutableRevision && !IsHexSha256(reference.Revision, allowCommitSha: true))
        {
            throw new ThemisConfigurationException(
                "The model artifact trust policy requires a full 40-character immutable commit revision.");
        }

        if (ExpectedManifestSha256 is not null &&
            !IsHexSha256(ExpectedManifestSha256, allowCommitSha: false))
        {
            throw new ThemisConfigurationException(
                "The model artifact expected manifest SHA-256 must contain 64 hexadecimal characters.");
        }
        if (ExpectedFileSha256 is null)
            throw new ThemisConfigurationException("The model artifact expected file hashes must not be null.");
        foreach (var (path, hash) in ExpectedFileSha256)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ThemisConfigurationException("Model artifact expected file paths must not be empty.");
            if (!IsHexSha256(hash, allowCommitSha: false))
            {
                throw new ThemisConfigurationException(
                    $"The expected SHA-256 for model artifact '{path}' must contain 64 hexadecimal characters.");
            }
        }
    }

    private static bool IsHexSha256(string value, bool allowCommitSha)
    {
        var requiredLength = allowCommitSha ? 40 : 64;
        return value.Length == requiredLength &&
               value.All(static character => Uri.IsHexDigit(character));
    }
}

namespace Themis.Core;

/// <summary>Identifies a remotely acquired model artifact.</summary>
public sealed record ModelArtifactReference
{
    /// <summary>Gets the model repository identifier.</summary>
    public required string RepositoryId { get; init; }

    /// <summary>Gets the revision or branch used for acquisition; strict trust policies require a commit SHA.</summary>
    public string Revision { get; init; } = "main";
}

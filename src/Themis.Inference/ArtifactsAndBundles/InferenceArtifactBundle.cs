namespace Themis.Inference.Artifacts;

/// <summary>Represents a validated local model bundle and its manifest.</summary>
public sealed class InferenceArtifactBundle : IDisposable
{
    private bool _disposed;

    /// <summary>Creates a bundle from a validated root path and manifest.</summary>
    /// <param name="rootPath">Absolute bundle root path.</param>
    /// <param name="manifest">Validated bundle manifest.</param>
    internal InferenceArtifactBundle(string rootPath, InferenceArtifactManifest manifest)
    {
        RootPath = rootPath;
        Manifest = manifest;
    }

    /// <summary>Gets the absolute bundle root path.</summary>
    public string RootPath { get; }

    /// <summary>Gets the validated bundle manifest.</summary>
    public InferenceArtifactManifest Manifest { get; }

    /// <summary>Gets an absolute path for a manifest-declared artifact.</summary>
    /// <param name="relativePath">Bundle-relative artifact path.</param>
    /// <returns>The absolute artifact path.</returns>
    public string GetArtifactPath(string relativePath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var fullPath = Path.GetFullPath(Path.Combine(RootPath, relativePath));
        var rootWithSeparator = RootPath.EndsWith(Path.DirectorySeparatorChar)
            ? RootPath
            : RootPath + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)
            ? fullPath
            : throw new InvalidDataException($"Artifact path '{relativePath}' escapes the bundle root.");
    }

    /// <summary>Releases the bundle handle.</summary>
    public void Dispose() => _disposed = true;
}

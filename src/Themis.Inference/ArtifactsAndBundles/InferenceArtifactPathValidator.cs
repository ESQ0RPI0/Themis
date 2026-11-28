namespace Themis.Inference.Artifacts;

/// <summary>Validates bundle-relative artifact paths against a canonical root.</summary>
internal static class InferenceArtifactPathValidator
{
    /// <summary>Returns a validated absolute artifact path, resolving filesystem links.</summary>
    /// <param name="rootPath">Absolute bundle root path.</param>
    /// <param name="relativePath">Artifact path relative to the bundle root.</param>
    /// <param name="role">Description used in validation errors.</param>
    /// <param name="requireExistingFile">Whether the artifact must exist.</param>
    /// <returns>The canonical path within the bundle root.</returns>
    internal static string ResolveFile(
        string rootPath,
        string relativePath,
        string role,
        bool requireExistingFile)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new InvalidDataException(
                $"{role} path must be a non-empty relative path.");

        var fullRoot = Path.GetFullPath(rootPath);
        var fullPath = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
        if (EscapesRoot(fullRoot, fullPath))
            throw new InvalidDataException(
                $"{role} path '{relativePath}' escapes the bundle root.");
        var exists = File.Exists(fullPath);
        if (requireExistingFile && !exists)
            throw new InvalidDataException(
                $"{role} file '{relativePath}' is missing.");

        var resolvedRoot = ResolveLinkTargets(fullRoot);
        var resolvedPath = ResolveLinkTargets(fullPath);
        if (EscapesRoot(resolvedRoot, resolvedPath))
            throw new InvalidDataException(
                $"{role} path '{relativePath}' resolves outside the bundle root.");

        return resolvedPath;
    }

    private static bool EscapesRoot(string rootPath, string fullPath)
    {
        var relativePath = Path.GetRelativePath(rootPath, fullPath);
        return Path.IsPathRooted(relativePath) ||
               relativePath.Equals("..", GetPathComparison()) ||
               relativePath.StartsWith(
                   $"..{Path.DirectorySeparatorChar}",
                   GetPathComparison()) ||
               relativePath.StartsWith(
                   $"..{Path.AltDirectorySeparatorChar}",
                   GetPathComparison());
    }

    private static string ResolveLinkTargets(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath)
            ?? throw new InvalidDataException($"Path '{path}' has no filesystem root.");
        var relativePath = Path.GetRelativePath(root, fullPath);
        var resolvedPath = root;

        foreach (var segment in relativePath.Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(resolvedPath, segment);
            var entry = FindEntry(candidate);
            if (entry?.LinkTarget is not null)
            {
                entry = entry.ResolveLinkTarget(returnFinalTarget: true)
                    ?? throw new InvalidDataException(
                        $"Filesystem link '{candidate}' cannot be resolved.");
            }

            resolvedPath = entry?.FullName ?? candidate;
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(resolvedPath));
    }

    private static FileSystemInfo? FindEntry(string path)
    {
        var file = new FileInfo(path);
        if (file.LinkTarget is not null || file.Exists)
            return file;

        var directory = new DirectoryInfo(path);
        return directory.LinkTarget is not null || directory.Exists ? directory : null;
    }

    internal static StringComparer GetPathComparer() =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static StringComparison GetPathComparison() =>
        OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
}

using Themis.Common.Exceptions;

namespace Themis.Inference.Artifacts;

/// <summary>Restricts model artifact input and output paths to the configured model-data root.</summary>
internal static class ModelArtifactPath
{
    /// <summary>Resolves a path beneath the required model-data root.</summary>
    /// <param name="path">Absolute path or path relative to the model-data root.</param>
    /// <param name="modelRoot">Environment-provided model-data root.</param>
    /// <param name="modelRootEnvironmentVariable">Environment variable name used in path validation errors.</param>
    /// <returns>The normalized path beneath the root.</returns>
    internal static string ResolveUnderRoot(
        string path,
        string? modelRoot,
        string modelRootEnvironmentVariable = "THEMIS_MODEL_PATH")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (string.IsNullOrWhiteSpace(modelRoot))
        {
            throw new ThemisConfigurationException(
                $"Set the {modelRootEnvironmentVariable} environment variable to an absolute directory for model data.");
        }

        if (!Path.IsPathRooted(modelRoot))
        {
            throw new ThemisConfigurationException(
                $"The {modelRootEnvironmentVariable} environment variable must contain an absolute directory path.");
        }

        var fullRoot = Path.GetFullPath(modelRoot);
        var fullPath = Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(fullRoot, path));
        if (EscapesRoot(fullRoot, fullPath))
        {
            throw new ArgumentException(
                $"Model artifact paths must remain inside the {modelRootEnvironmentVariable} directory.",
                nameof(path));
        }

        var resolvedRoot = ResolveLinkTargets(fullRoot);
        var resolvedPath = ResolveLinkTargets(fullPath);
        if (EscapesRoot(resolvedRoot, resolvedPath))
        {
            throw new ArgumentException(
                $"Model artifact paths must not resolve outside the {modelRootEnvironmentVariable} directory.",
                nameof(path));
        }

        return resolvedPath;
    }

    private static bool EscapesRoot(string rootPath, string fullPath)
    {
        var relativePath = Path.GetRelativePath(rootPath, fullPath);
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return Path.IsPathRooted(relativePath) ||
               relativePath.Equals("..", comparison) ||
               relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", comparison) ||
               relativePath.StartsWith($"..{Path.AltDirectorySeparatorChar}", comparison);
    }

    private static string ResolveLinkTargets(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath)
            ?? throw new ArgumentException($"Path '{path}' has no filesystem root.", nameof(path));
        var resolvedPath = root;
        var relativePath = Path.GetRelativePath(root, fullPath);
        foreach (var segment in relativePath.Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(resolvedPath, segment);
            var entry = FindEntry(candidate);
            if (entry?.LinkTarget is not null)
            {
                entry = entry.ResolveLinkTarget(returnFinalTarget: true)
                    ?? throw new ArgumentException(
                        $"Filesystem link '{candidate}' cannot be resolved.",
                        nameof(path));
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
}

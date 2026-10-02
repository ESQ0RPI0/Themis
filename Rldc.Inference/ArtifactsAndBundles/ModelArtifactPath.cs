namespace Rldc.Inference.Artifacts;

/// <summary>Restricts model artifact input and output paths to the configured model-data root.</summary>
internal static class ModelArtifactPath
{
    /// <summary>Resolves a path beneath the required model-data root.</summary>
    /// <param name="path">Absolute path or path relative to the model-data root.</param>
    /// <param name="modelRoot">Environment-provided model-data root.</param>
    /// <returns>The normalized path beneath the root.</returns>
    internal static string ResolveUnderRoot(string path, string? modelRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (string.IsNullOrWhiteSpace(modelRoot))
        {
            throw new InvalidOperationException(
                "Set the RLDC_MODEL_PATH environment variable to an absolute directory for model data.");
        }

        if (!Path.IsPathRooted(modelRoot))
        {
            throw new InvalidOperationException(
                "The RLDC_MODEL_PATH environment variable must contain an absolute directory path.");
        }

        var fullRoot = Path.GetFullPath(modelRoot);
        var fullPath = Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(fullRoot, path));
        var relativePath = Path.GetRelativePath(fullRoot, fullPath);
        if (relativePath == ".." ||
            relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException(
                "Model artifact paths must remain inside the RLDC_MODEL_PATH directory.",
                nameof(path));
        }

        return fullPath;
    }
}

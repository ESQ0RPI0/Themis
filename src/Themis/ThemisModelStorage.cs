using Themis.Common.Exceptions;

namespace Themis;

/// <summary>Validates the environment-owned root for model artifacts and cache files.</summary>
internal static class ThemisModelStorage
{
    /// <summary>The required environment variable containing the model-data root.</summary>
    internal const string EnvironmentVariable = "THEMIS_MODEL_PATH";

    /// <summary>The default subdirectory used for downloaded Hugging Face bundles.</summary>
    internal const string CacheDirectoryName = "huggingface-cache";

    /// <summary>Returns the required absolute environment path and validates any configured mirror.</summary>
    /// <param name="environmentDirectory">Path read from <see cref="EnvironmentVariable"/>.</param>
    /// <param name="configuredDirectory">Optional configuration value that must match the environment path.</param>
    /// <returns>The normalized model-data root.</returns>
    internal static string ResolveRequiredRoot(string? environmentDirectory, string? configuredDirectory)
    {
        if (string.IsNullOrWhiteSpace(environmentDirectory))
        {
            throw new ThemisConfigurationException(
                $"Set the {EnvironmentVariable} environment variable to an absolute directory for model data.");
        }

        if (!Path.IsPathRooted(environmentDirectory))
        {
            throw new ThemisConfigurationException(
                $"The {EnvironmentVariable} environment variable must contain an absolute directory path.");
        }

        var fullEnvironmentDirectory = Path.GetFullPath(environmentDirectory);
        if (configuredDirectory is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(configuredDirectory);
            if (!PathEquals(fullEnvironmentDirectory, Path.GetFullPath(configuredDirectory)))
            {
                throw new ThemisConfigurationException(
                    $"ThemisOptions.ModelStorageDirectory must match the {EnvironmentVariable} environment variable.");
            }
        }

        return fullEnvironmentDirectory;
    }

    /// <summary>Resolves a cache path and ensures it stays under the model-data root.</summary>
    /// <param name="storageDirectory">Environment-provided model-data root.</param>
    /// <param name="configuredCacheDirectory">Optional absolute path or root-relative cache path.</param>
    /// <returns>The normalized cache directory.</returns>
    internal static string ResolveCacheDirectory(string storageDirectory, string? configuredCacheDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageDirectory);
        if (configuredCacheDirectory is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(configuredCacheDirectory);

        var fullStorageDirectory = Path.GetFullPath(storageDirectory);
        var cacheDirectory = configuredCacheDirectory is null
            ? Path.Combine(fullStorageDirectory, CacheDirectoryName)
            : Path.IsPathRooted(configuredCacheDirectory)
                ? Path.GetFullPath(configuredCacheDirectory)
                : Path.GetFullPath(Path.Combine(fullStorageDirectory, configuredCacheDirectory));
        var relativePath = Path.GetRelativePath(fullStorageDirectory, cacheDirectory);
        if (relativePath == ".." ||
            relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException(
                $"Hugging Face cache path must be inside the {EnvironmentVariable} directory.",
                nameof(configuredCacheDirectory));
        }

        return cacheDirectory;
    }

    private static bool PathEquals(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(left),
            Path.TrimEndingDirectorySeparator(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}

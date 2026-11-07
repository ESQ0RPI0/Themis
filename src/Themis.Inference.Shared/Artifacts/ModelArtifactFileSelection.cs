namespace Themis.Inference.Artifacts;

internal static class ModelArtifactFileSelection
{
    public static bool IsIncluded(
        string repositoryPath,
        IReadOnlyCollection<string> includeNames,
        IReadOnlyCollection<string> includeExtensions,
        IReadOnlyCollection<string> excludeNames,
        IReadOnlyCollection<string> excludeExtensions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryPath);
        ArgumentNullException.ThrowIfNull(includeNames);
        ArgumentNullException.ThrowIfNull(includeExtensions);
        ArgumentNullException.ThrowIfNull(excludeNames);
        ArgumentNullException.ThrowIfNull(excludeExtensions);

        var normalizedPath = NormalizeRepositoryPath(repositoryPath);
        var fileName = normalizedPath[(normalizedPath.LastIndexOf('/') + 1)..];
        var extension = Path.GetExtension(fileName);
        if (Matches(excludeNames, normalizedPath, fileName) ||
            MatchesExtension(excludeExtensions, extension))
        {
            return false;
        }

        return (includeNames.Count == 0 && includeExtensions.Count == 0) ||
               Matches(includeNames, normalizedPath, fileName) ||
               MatchesExtension(includeExtensions, extension);
    }

    public static IReadOnlyDictionary<string, string> CreateFlatPathMap(
        IEnumerable<string> repositoryPaths,
        IReadOnlyCollection<string> includeNames,
        IReadOnlyCollection<string> includeExtensions,
        IReadOnlyCollection<string> excludeNames,
        IReadOnlyCollection<string> excludeExtensions)
    {
        ArgumentNullException.ThrowIfNull(repositoryPaths);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var destinationNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var repositoryPath in repositoryPaths.Distinct(StringComparer.Ordinal))
        {
            if (!IsIncluded(repositoryPath, includeNames, includeExtensions, excludeNames, excludeExtensions))
                continue;

            var normalizedPath = NormalizeRepositoryPath(repositoryPath);
            var fileName = normalizedPath[(normalizedPath.LastIndexOf('/') + 1)..];
            if (!destinationNames.Add(fileName))
            {
                throw new InvalidDataException(
                    $"Model repository contains multiple selected files named '{fileName}'; flat bundle names must be unique.");
            }

            result.Add(normalizedPath, fileName);
        }

        return result;
    }

    public static string NormalizeRepositoryPath(string repositoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryPath);
        if (Path.IsPathRooted(repositoryPath) ||
            repositoryPath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(static segment => segment is "." or ".."))
        {
            throw new InvalidDataException($"Unsafe model repository path '{repositoryPath}'.");
        }

        var normalized = repositoryPath.Replace('\\', '/').Trim('/');
        if (normalized.Length == 0)
            throw new InvalidDataException($"Unsafe model repository path '{repositoryPath}'.");

        return normalized;
    }

    private static bool Matches(
        IReadOnlyCollection<string> patterns,
        string normalizedPath,
        string fileName) =>
        patterns.Any(pattern =>
        {
            if (string.IsNullOrWhiteSpace(pattern))
                return false;

            var normalizedPattern = pattern.Replace('\\', '/').Trim('/');
            return normalizedPattern.Contains('/')
                ? normalizedPath.Equals(normalizedPattern, StringComparison.OrdinalIgnoreCase)
                : fileName.Equals(normalizedPattern, StringComparison.OrdinalIgnoreCase);
        });

    private static bool MatchesExtension(IReadOnlyCollection<string> extensions, string extension) =>
        extensions.Any(value =>
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var normalized = value.StartsWith('.') ? value : $".{value}";
            return extension.Equals(normalized, StringComparison.OrdinalIgnoreCase);
        });
}

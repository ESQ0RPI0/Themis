namespace Themis.Inference.Artifacts;

/// <summary>Selects repository-root files that commonly carry model license or notice text.</summary>
internal static class ModelLicenseNoticeFiles
{
    /// <summary>Returns top-level license and notice files recognized by the model packers.</summary>
    /// <param name="repositoryFiles">Repository-relative paths available from the model source.</param>
    /// <returns>Matching paths in their original form.</returns>
    internal static IReadOnlyList<string> Select(IReadOnlyCollection<string> repositoryFiles)
    {
        ArgumentNullException.ThrowIfNull(repositoryFiles);

        return repositoryFiles
            .Where(IsRootLicenseOrNotice)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsRootLicenseOrNotice(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('/') || path.Contains('\\'))
            return false;

        return HasStandardName(path, "LICENSE") ||
               HasStandardName(path, "LICENCE") ||
               HasStandardName(path, "NOTICE") ||
               HasStandardName(path, "COPYING") ||
               HasStandardName(path, "COPYRIGHT");
    }

    private static bool HasStandardName(string fileName, string prefix) =>
        fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
        (fileName.Length == prefix.Length || fileName[prefix.Length] is '.' or '-' or '_');
}

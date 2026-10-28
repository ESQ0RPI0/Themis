namespace Themis.Core.Interfaces;

/// <summary>Downloads files from a remote model repository.</summary>
public interface IModelDownloader
{
    /// <summary>Lists files available at a repository revision.</summary>
    /// <param name="reference">Repository and revision to inspect.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>Repository-relative file paths.</returns>
    Task<IReadOnlyList<string>> ListFilesAsync(
        ModelArtifactReference reference,
        CancellationToken cancellationToken = default);

    /// <summary>Downloads a repository file to a local destination.</summary>
    /// <param name="reference">Repository and revision containing the file.</param>
    /// <param name="relativePath">Repository-relative file path.</param>
    /// <param name="destinationPath">Absolute destination file path.</param>
    /// <param name="cancellationToken">Token used to cancel the download.</param>
    /// <returns>A task that completes when the file has been written.</returns>
    Task DownloadFileAsync(
        ModelArtifactReference reference,
        string relativePath,
        string destinationPath,
        CancellationToken cancellationToken = default);
}

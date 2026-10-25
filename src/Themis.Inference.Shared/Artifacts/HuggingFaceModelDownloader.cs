using System.Net;
using System.Text.Json;
using Themis.Core;
using Themis.Core.Interfaces;

namespace Themis.Inference.Artifacts;

/// <summary>Lists and downloads model files from Hugging Face Hub.</summary>
public sealed class HuggingFaceModelDownloader(HttpClient httpClient) : IModelDownloader
{
    private readonly HttpClient _httpClient =
        httpClient ?? throw new ArgumentNullException(nameof(httpClient));

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListFilesAsync(
        ModelArtifactReference reference,
        CancellationToken cancellationToken = default)
    {
        ValidateReference(reference);
        using var request = CreateAuthenticatedRequest(
            HttpMethod.Get,
            $"api/models/{reference.RepositoryId}/tree/{Uri.EscapeDataString(reference.Revision)}?recursive=true&limit=1000");
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidDataException($"Hugging Face access was denied for '{reference.RepositoryId}'.");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        if (document.RootElement.ValueKind is not JsonValueKind.Array)
            throw new InvalidDataException("Hugging Face repository listing was not a JSON array.");

        return document.RootElement.EnumerateArray()
            .Where(static item => item.TryGetProperty("type", out var type) &&
                                  type.GetString() == "file")
            .Select(static item => item.TryGetProperty("path", out var path) &&
                                   path.ValueKind is JsonValueKind.String
                ? path.GetString() ?? throw new InvalidDataException("Hugging Face repository file path is missing.")
                : throw new InvalidDataException("Hugging Face repository file path is missing."))
            .ToArray();
    }

    /// <inheritdoc />
    public async Task DownloadFileAsync(
        ModelArtifactReference reference,
        string relativePath,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        ValidateReference(reference);
        ValidateRelativePath(relativePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        if (!Path.IsPathRooted(destinationPath))
            throw new ArgumentException("Download destination must be an absolute path.", nameof(destinationPath));

        var requestPath =
            $"{reference.RepositoryId}/resolve/{Uri.EscapeDataString(reference.Revision)}/" +
            $"{string.Join("/", relativePath.Split('/').Select(Uri.EscapeDataString))}";
        using var request = CreateAuthenticatedRequest(HttpMethod.Get, requestPath);
        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidDataException($"Hugging Face access was denied for '{reference.RepositoryId}'.");
        response.EnsureSuccessStatusCode();

        var fullDestinationPath = Path.GetFullPath(destinationPath);
        var destinationDirectory = Path.GetDirectoryName(fullDestinationPath)
            ?? throw new InvalidDataException($"Download destination '{destinationPath}' has no parent directory.");
        Directory.CreateDirectory(destinationDirectory);
        var temporaryPath = $"{fullDestinationPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var output = File.Create(temporaryPath))
            {
                await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, fullDestinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static void ValidateReference(ModelArtifactReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.RepositoryId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.Revision);
        if (reference.RepositoryId.Contains("..", StringComparison.Ordinal) ||
            reference.RepositoryId.StartsWith('/') ||
            reference.RepositoryId.EndsWith('/') ||
            reference.RepositoryId.Split('/').Length != 2)
        {
            throw new ArgumentException("RepositoryId must use the 'owner/name' format.", nameof(reference));
        }
    }

    private static HttpRequestMessage CreateAuthenticatedRequest(HttpMethod method, string requestPath)
    {
        var request = new HttpRequestMessage(method, requestPath);
        var token = Environment.GetEnvironmentVariable("HF_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new("Bearer", token);
        return request;
    }

    private static void ValidateRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath) ||
            relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(static segment => segment is "." or ".."))
        {
            throw new InvalidDataException($"Unsafe model path '{relativePath}'.");
        }
    }
}

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rldc.Core;

namespace Rldc.TorchSharp;

/// <summary>Downloads and validates converted Rldc model bundles from Hugging Face Hub.</summary>
public sealed class HuggingFaceModelArtifactSource : IModelArtifactSource
{
    private readonly HttpClient _httpClient;
    private readonly HuggingFaceModelSourceOptions _options;
    private readonly TorchSharpArtifactBundleLoader _bundleLoader = new();

    /// <summary>Creates a Hugging Face artifact source.</summary>
    /// <param name="httpClient">HTTP client used for Hub downloads.</param>
    /// <param name="options">Hub acquisition options.</param>
    public HuggingFaceModelArtifactSource(HttpClient httpClient, HuggingFaceModelSourceOptions options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        if (_options.HubBaseUri is null)
            throw new ArgumentNullException(nameof(options), "A Hub base URI is required.");
    }

    /// <summary>Downloads a model repository revision into the local cache.</summary>
    /// <param name="reference">Hugging Face repository and revision.</param>
    /// <param name="cancellationToken">Token used to cancel downloads.</param>
    /// <returns>The validated local model bundle directory.</returns>
    public async Task<string> ResolveAsync(
        ModelArtifactReference reference,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ValidateRepositoryId(reference.RepositoryId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.Revision);

        var cacheRoot = Path.GetFullPath(_options.CacheDirectory);
        Directory.CreateDirectory(cacheRoot);
        var cacheKey = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes($"{reference.RepositoryId}@{reference.Revision}"))).ToLowerInvariant();
        var bundlePath = Path.Combine(cacheRoot, cacheKey);
        var manifestPath = Path.Combine(bundlePath, "manifest.json");

        if (Directory.Exists(bundlePath))
        {
            try
            {
                _bundleLoader.Load(bundlePath).Dispose();
                return bundlePath;
            }
            catch (InvalidDataException)
            {
                Directory.Delete(bundlePath, recursive: true);
            }
        }

        var stagingPath = Path.Combine(cacheRoot, $".{cacheKey}.{Guid.NewGuid():N}.staging");
        Directory.CreateDirectory(stagingPath);
        try
        {
            await DownloadFileAsync(reference, "manifest.json", stagingPath, cancellationToken).ConfigureAwait(false);
            var manifest = ReadManifest(Path.Combine(stagingPath, "manifest.json"));
            var files = manifest.Files
                .Select(file => file.Path)
                .Append(manifest.WeightsFile)
                .Append(manifest.TokenizerFile)
                .Append(manifest.Runtime.Equals("onnx", StringComparison.OrdinalIgnoreCase)
                    ? manifest.OnnxModelFile
                    : manifest.ScriptedModelFile)
                .Where(static path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            foreach (var file in files)
            {
                ValidateRelativePath(file!);
                await DownloadFileAsync(reference, file!, stagingPath, cancellationToken).ConfigureAwait(false);
            }

            _bundleLoader.Load(stagingPath).Dispose();
            Directory.Move(stagingPath, bundlePath);
            return bundlePath;
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidDataException(
                $"Hugging Face model '{reference.RepositoryId}@{reference.Revision}' could not be downloaded.",
                exception);
        }
        finally
        {
            if (Directory.Exists(stagingPath))
                Directory.Delete(stagingPath, recursive: true);
        }
    }

    private async Task DownloadFileAsync(
        ModelArtifactReference reference,
        string relativePath,
        string destinationRoot,
        CancellationToken cancellationToken)
    {
        ValidateRelativePath(relativePath);
        var relativeUri = $"{Uri.EscapeDataString(reference.RepositoryId).Replace("%2F", "/", StringComparison.OrdinalIgnoreCase)}/resolve/{Uri.EscapeDataString(reference.Revision)}/{string.Join("/", relativePath.Split('/').Select(Uri.EscapeDataString))}";
        var requestUri = new Uri(_options.HubBaseUri, relativeUri);
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        var token = _options.AccessToken;
        if (string.IsNullOrWhiteSpace(token) && _options.ReadTokenFromEnvironment)
            token = Environment.GetEnvironmentVariable("HF_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new("Bearer", token);

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidDataException($"Hugging Face access was denied for '{reference.RepositoryId}'.");
        response.EnsureSuccessStatusCode();

        var destinationPath = Path.GetFullPath(Path.Combine(destinationRoot, relativePath));
        var destinationDirectory = Path.GetDirectoryName(destinationPath)
            ?? throw new InvalidDataException($"Model file '{relativePath}' has no destination directory.");
        Directory.CreateDirectory(destinationDirectory);
        var temporaryPath = destinationPath + $".{Guid.NewGuid():N}.tmp";
        await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var output = File.Create(temporaryPath))
        {
            await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporaryPath, destinationPath, overwrite: true);
    }

    private static TorchSharpArtifactManifest ReadManifest(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<TorchSharpArtifactManifest>(
                       File.ReadAllText(path),
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new InvalidDataException("Hugging Face manifest is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The downloaded model must provide a valid Rldc manifest.json.",
                exception);
        }
    }

    private static void ValidateRepositoryId(string repositoryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryId);
        if (repositoryId.Contains("..", StringComparison.Ordinal) ||
            repositoryId.StartsWith('/') ||
            repositoryId.EndsWith('/') ||
            repositoryId.Split('/').Length != 2)
        {
            throw new ArgumentException("RepositoryId must use the 'owner/name' format.", nameof(repositoryId));
        }
    }

    private static void ValidateRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath) ||
            relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(static segment => segment == ".."))
        {
            throw new InvalidDataException($"Model file path '{relativePath}' is not a safe relative path.");
        }
    }
}

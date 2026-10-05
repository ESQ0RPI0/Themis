using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rldc.Core;
using Rldc.Core.Interfaces;
using Rldc.Inference.Models;

namespace Rldc.Inference.Artifacts;

/// <summary>Downloads and validates prepared Rldc ONNX bundles from Hugging Face Hub.</summary>
internal sealed class HuggingFaceModelArtifactSource : IModelArtifactSource
{
    private readonly HuggingFaceModelSourceOptions _options;
    private readonly IServiceProvider _services;
    private readonly InferenceArtifactBundleLoader _bundleLoader = new();

    /// <summary>Creates a Hugging Face artifact source.</summary>
    /// <param name="options">Hub acquisition options.</param>
    /// <param name="services">Services used to resolve the optional model downloader on a cache miss.</param>
    public HuggingFaceModelArtifactSource(
        HuggingFaceModelSourceOptions options,
        IServiceProvider services)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        ArgumentException.ThrowIfNullOrWhiteSpace(_options.CacheDirectory);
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

        ModelDownloaderResolution.EnsureDownloadsAllowed(_options.AllowModelDownloads);
        var downloader = ModelDownloaderResolution.Resolve(_services);
        var stagingPath = Path.Combine(cacheRoot, $".{cacheKey}.{Guid.NewGuid():N}.staging");
        Directory.CreateDirectory(stagingPath);
        try
        {
            await downloader.DownloadFileAsync(
                reference,
                "manifest.json",
                Path.Combine(stagingPath, "manifest.json"),
                cancellationToken).ConfigureAwait(false);
            var manifest = ReadManifest(Path.Combine(stagingPath, "manifest.json"));
            var files = manifest.Files
                .Select(file => file.Path)
                .Append(manifest.WeightsFile)
                .Append(manifest.TokenizerFile)
                .Append(manifest.OnnxModelFile)
                .Where(static path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            foreach (var file in files)
            {
                ValidateRelativePath(file!);
                await downloader.DownloadFileAsync(
                    reference,
                    file!,
                    Path.Combine(stagingPath, file!),
                    cancellationToken).ConfigureAwait(false);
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

    private static InferenceArtifactManifest ReadManifest(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<InferenceArtifactManifest>(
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

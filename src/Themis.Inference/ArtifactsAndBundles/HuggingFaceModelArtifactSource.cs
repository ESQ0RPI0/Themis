using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Common.Exceptions;
using Themis.Inference.Models;
using Themis.Inference.Onnx;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Inference.Artifacts;

/// <summary>Downloads and validates prepared Themis ONNX bundles from Hugging Face Hub.</summary>
internal sealed class HuggingFaceModelArtifactSource : IModelArtifactSource
{
    private static readonly JsonSerializerOptions ManifestSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    private readonly HuggingFaceModelSourceOptions _options;
    private readonly IServiceProvider _services;
    private readonly ILogger<HuggingFaceModelArtifactSource> _logger;
    private readonly IReadOnlyList<IOnnxDecisionContractFactory> _contractFactories;
    private readonly InferenceArtifactBundleLoader _bundleLoader;

    /// <summary>Creates a Hugging Face artifact source.</summary>
    /// <param name="options">Hub acquisition options.</param>
    /// <param name="services">Services used to resolve the optional model downloader on a cache miss.</param>
    /// <param name="logger">Optional logger for cache and download events.</param>
    /// <param name="contractFactories">Factories used to validate registered custom ONNX bundle contracts.</param>
    public HuggingFaceModelArtifactSource(
        HuggingFaceModelSourceOptions options,
        IServiceProvider services,
        ILogger<HuggingFaceModelArtifactSource>? logger = null,
        IEnumerable<IOnnxDecisionContractFactory>? contractFactories = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _logger = logger ?? NullLogger<HuggingFaceModelArtifactSource>.Instance;
        _contractFactories = contractFactories?.ToArray() ?? [];
        _bundleLoader = new InferenceArtifactBundleLoader(
            manifest => OnnxDecisionContractHandlerFactory.HasMatchingFactory(
                manifest,
                _contractFactories),
            manifest => OnnxDecisionContractHandlerFactory.ValidateCustomManifest(
                manifest,
                _contractFactories));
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
        var cacheKey = CreateCacheKey(reference);
        var bundlePath = Path.Combine(cacheRoot, cacheKey);
        var manifestPath = Path.Combine(bundlePath, "manifest.json");

        if (Directory.Exists(bundlePath))
        {
            try
            {
                _bundleLoader.Load(bundlePath).Dispose();
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug(
                        "Using cached model bundle for {RepositoryId} at revision {Revision}",
                        reference.RepositoryId,
                        reference.Revision);
                return bundlePath;
            }
            catch (InvalidDataException exception)
            {
                _logger.LogWarning(
                    exception,
                    "Discarding invalid cached bundle for {RepositoryId} at revision {Revision}",
                    reference.RepositoryId,
                    reference.Revision);
                Directory.Delete(bundlePath, recursive: true);
            }
        }

        ModelDownloaderResolution.EnsureDownloadsAllowed(_options.AllowModelDownloads);
        var downloader = ModelDownloaderResolution.Resolve(_services);
        if (_options.PackOnMissingManifest)
        {
            var repositoryFiles = await downloader.ListFilesAsync(reference, cancellationToken).ConfigureAwait(false);
            if (!repositoryFiles.Contains("manifest.json", StringComparer.Ordinal))
            {
                var packingStagingPath = Path.Combine(cacheRoot, $".{cacheKey}.{Guid.NewGuid():N}.staging");
                Directory.CreateDirectory(packingStagingPath);
                try
                {
                    var packer = _services.GetRequiredService<IModelPackerRegistry>()
                        .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey);
                    await packer.PackAsync(new ModelPackRequest
                    {
                        Source = reference.RepositoryId,
                        Revision = reference.Revision,
                        OutputDirectory = packingStagingPath,
                        ModelRootDirectory = cacheRoot,
                        AllowDownload = _options.AllowModelDownloads
                    }, cancellationToken).ConfigureAwait(false);
                    _bundleLoader.Load(packingStagingPath).Dispose();
                    Directory.Move(packingStagingPath, bundlePath);
                    return bundlePath;
                }
                finally
                {
                    if (Directory.Exists(packingStagingPath))
                        Directory.Delete(packingStagingPath, recursive: true);
                }
            }
        }

        var stagingPath = Path.Combine(cacheRoot, $".{cacheKey}.{Guid.NewGuid():N}.staging");
        Directory.CreateDirectory(stagingPath);
        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation(
                "Downloading model bundle for {RepositoryId} at revision {Revision}",
                reference.RepositoryId,
                reference.Revision);
        try
        {
            await downloader.DownloadFileAsync(
                reference,
                "manifest.json",
                Path.Combine(stagingPath, "manifest.json"),
                cancellationToken).ConfigureAwait(false);
            var manifest = ReadManifest(Path.Combine(stagingPath, "manifest.json"));
            var manifestFiles = manifest.Files
                .Select(file => file.Path)
                .Where(static path => !string.IsNullOrWhiteSpace(path))
                .Select(ModelArtifactFileSelection.NormalizeRepositoryPath)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var rolePaths = new[]
                {
                    manifest.WeightsFile,
                    manifest.TokenizerFile,
                    manifest.OnnxModelFile
                }
                .Where(static path => !string.IsNullOrWhiteSpace(path))
                .OfType<string>()
                .Select(static path => ModelArtifactFileSelection.NormalizeRepositoryPath(path))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            var sourceModelPath = ModelArtifactFileSelection.NormalizeRepositoryPath(manifest.OnnxModelFile);
            var stagedModelPath = Path.Combine(stagingPath, $".{Guid.NewGuid():N}.source-model");
            await downloader.DownloadFileAsync(
                reference,
                sourceModelPath,
                stagedModelPath,
                cancellationToken).ConfigureAwait(false);
            var externalDataPaths = OnnxExternalDataPathRewriter.GetExternalDataSourcePaths(
                stagedModelPath,
                sourceModelPath);
            var requiredPaths = rolePaths.Concat(externalDataPaths).Distinct(StringComparer.Ordinal).ToArray();
            var candidateFiles = manifestFiles.Concat(requiredPaths).Distinct(StringComparer.Ordinal).ToArray();
            var flatPathMap = ModelArtifactFileSelection.CreateFlatPathMap(
                candidateFiles,
                _options.IncludeFileNames,
                _options.IncludeExtensions,
                _options.ExcludeFileNames,
                _options.ExcludeExtensions);
            if (requiredPaths.Any(path => !flatPathMap.ContainsKey(path)))
            {
                var excluded = requiredPaths.First(path => !flatPathMap.ContainsKey(path));
                throw new ThemisConfigurationException(
                    $"The Hugging Face file filter excludes required bundle artifact '{excluded}'.");
            }
            if (flatPathMap.Values.Any(static path => path.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A model artifact cannot use the reserved flat-bundle name 'manifest.json'.");

            var flatModelPath = Path.Combine(stagingPath, flatPathMap[sourceModelPath]);
            File.Move(stagedModelPath, flatModelPath, overwrite: true);
            foreach (var (sourcePath, flatPath) in flatPathMap)
            {
                if (sourcePath.Equals(sourceModelPath, StringComparison.Ordinal))
                    continue;

                await downloader.DownloadFileAsync(
                    reference,
                    sourcePath,
                    Path.Combine(stagingPath, flatPath),
                    cancellationToken).ConfigureAwait(false);
            }

            OnnxExternalDataPathRewriter.RewriteLocations(
                flatModelPath,
                sourceModelPath,
                flatPathMap);
            var includedManifestFiles = manifest.Files
                .Where(file => flatPathMap.ContainsKey(ModelArtifactFileSelection.NormalizeRepositoryPath(file.Path)))
                .ToList();
            foreach (var requiredPath in requiredPaths)
            {
                if (includedManifestFiles.All(file =>
                        !ModelArtifactFileSelection.NormalizeRepositoryPath(file.Path)
                            .Equals(requiredPath, StringComparison.Ordinal)))
                {
                    includedManifestFiles.Add(new InferenceArtifactFile { Path = requiredPath });
                }
            }
            manifest = RewriteManifestPaths(
                manifest with { Files = includedManifestFiles },
                flatPathMap,
                stagingPath);
            await File.WriteAllTextAsync(
                Path.Combine(stagingPath, "manifest.json"),
                JsonSerializer.Serialize(manifest, ManifestSerializerOptions),
                cancellationToken).ConfigureAwait(false);
            _bundleLoader.Load(stagingPath).Dispose();
            Directory.Move(stagingPath, bundlePath);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Downloaded and validated model bundle for {RepositoryId} at revision {Revision}",
                    reference.RepositoryId,
                    reference.Revision);
            return bundlePath;
        }
        catch (HttpRequestException exception)
        {
            _logger.LogError(
                exception,
                "Failed to download model bundle for {RepositoryId} at revision {Revision}",
                reference.RepositoryId,
                reference.Revision);
            throw new InvalidDataException(
                $"Hugging Face model '{reference.RepositoryId}@{reference.Revision}' could not be downloaded.",
                exception);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to prepare model bundle for {RepositoryId} at revision {Revision}",
                reference.RepositoryId,
                reference.Revision);
            throw;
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
                       ManifestSerializerOptions)
                   ?? throw new InvalidDataException("Hugging Face manifest is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The downloaded model must provide a valid Themis manifest.json.",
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

    private string CreateCacheKey(ModelArtifactReference reference)
    {
        var cacheIdentity = JsonSerializer.Serialize(new
        {
            reference.RepositoryId,
            reference.Revision,
            IncludeFileNames = _options.IncludeFileNames.Order(StringComparer.OrdinalIgnoreCase),
            IncludeExtensions = _options.IncludeExtensions.Order(StringComparer.OrdinalIgnoreCase),
            ExcludeFileNames = _options.ExcludeFileNames.Order(StringComparer.OrdinalIgnoreCase),
            ExcludeExtensions = _options.ExcludeExtensions.Order(StringComparer.OrdinalIgnoreCase)
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cacheIdentity))).ToLowerInvariant();
    }

    private static InferenceArtifactManifest RewriteManifestPaths(
        InferenceArtifactManifest manifest,
        IReadOnlyDictionary<string, string> flatPathMap,
        string bundlePath)
    {
        var rewrittenFiles = manifest.Files.Select(file =>
        {
            var sourcePath = ModelArtifactFileSelection.NormalizeRepositoryPath(file.Path);
            var flatPath = flatPathMap[sourcePath];
            var fullPath = Path.Combine(bundlePath, flatPath);
            using var stream = File.OpenRead(fullPath);
            return file with
            {
                Path = flatPath,
                Sha256 = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(),
                ByteLength = stream.Length
            };
        }).ToArray();

        return manifest with
        {
            WeightsFile = string.IsNullOrWhiteSpace(manifest.WeightsFile)
                ? null
                : flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(manifest.WeightsFile)],
            TokenizerFile = string.IsNullOrWhiteSpace(manifest.TokenizerFile)
                ? null
                : flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(manifest.TokenizerFile)],
            OnnxModelFile = flatPathMap[ModelArtifactFileSelection.NormalizeRepositoryPath(manifest.OnnxModelFile)],
            Files = rewrittenFiles
        };
    }
}

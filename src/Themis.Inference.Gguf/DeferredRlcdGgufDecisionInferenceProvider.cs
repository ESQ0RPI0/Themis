using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Core.Packing;

namespace Themis.Inference.Gguf.Runtime;

internal sealed class DeferredRlcdGgufDecisionInferenceProvider : IDecisionInferenceProvider,
    IDecisionInferenceBatchInitializer,
    IDisposable
{
    private readonly IServiceProvider _services;
    private readonly RlcdGgufOptions _options;
    private readonly string _httpClientName;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly CancellationTokenSource _disposeCancellation = new();
    private readonly object _disposeLock = new();
    private readonly Task _initializationTask;
    private RlcdGgufDecisionInferenceProvider? _provider;
    private bool _disposed;

    public DeferredRlcdGgufDecisionInferenceProvider(
        IServiceProvider services,
        RlcdGgufOptions options,
        string httpClientName,
        ILoggerFactory? loggerFactory)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        ArgumentException.ThrowIfNullOrWhiteSpace(httpClientName);
        _httpClientName = httpClientName;
        _loggerFactory = loggerFactory;
        _initializationTask = InitializeAsync(_disposeCancellation.Token);
    }

    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _initializationTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        return await GetProvider().InferAsync(request, model, cancellationToken).ConfigureAwait(false);
    }

    public async Task PrepareBatchAsync(
        IReadOnlyList<string> models,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count == 0)
            return;

        await _initializationTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        _ = GetProvider();
    }

    public void Dispose()
    {
        RlcdGgufDecisionInferenceProvider? provider;
        lock (_disposeLock)
        {
            if (_disposed)
                return;
            _disposed = true;
            provider = _provider;
            _provider = null;
        }

        try
        {
            _disposeCancellation.Cancel();
        }
        finally
        {
            provider?.Dispose();
        }
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var (source, outputDirectory, modelRoot) = ResolvePaths(_options);
        var manifestName = RlcdGgufBundle.ManifestFileName;
        var contractFactories = _services.GetServices<IRlcdGgufDecisionContractFactory>().ToArray();
        var shouldPack = !File.Exists(Path.Combine(outputDirectory, manifestName));
        if (!shouldPack && _options.PackOnMissingManifest)
        {
            try
            {
                using var bundle = RlcdGgufBundle.Load(outputDirectory, contractFactories);
            }
            catch (InvalidDataException exception)
            {
                _loggerFactory?.CreateLogger<DeferredRlcdGgufDecisionInferenceProvider>()
                    .LogWarning(
                        exception,
                        "Repacking local GGUF artifacts at {BundlePath} because the existing manifest is invalid",
                        outputDirectory);
                shouldPack = true;
            }
        }

        if (shouldPack)
        {
            if (!_options.PackOnMissingManifest)
            {
                if (!string.IsNullOrWhiteSpace(_options.Model))
                {
                    throw new ThemisConfigurationException(
                        "RlcdGgufOptions.Model requires PackOnMissingManifest=true.");
                }

                throw new InvalidDataException(
                    $"RLCD GGUF bundle '{outputDirectory}' has no {manifestName}. " +
                    "Set PackOnMissingManifest=true to pack source artifacts automatically.");
            }

            var packer = _services.GetRequiredService<IModelPackerRegistry>()
                .Get(GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey);
            await packer.PackAsync(new ModelPackRequest
            {
                Source = source,
                OutputDirectory = outputDirectory,
                ModelRootDirectory = modelRoot,
                AllowDownload = _options.AllowModelDownloads
            }, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var resolvedOptions = new RlcdGgufOptions
        {
            BundleDirectory = outputDirectory,
            EmbeddingsEndpoint = _options.EmbeddingsEndpoint,
            TokenizerFile = _options.TokenizerFile,
            HeadFile = _options.HeadFile
        };
        var provider = new RlcdGgufDecisionInferenceProvider(
            _services.GetRequiredService<IHttpClientFactory>().CreateClient(_httpClientName),
            Options.Create(resolvedOptions),
            _loggerFactory?.CreateLogger<RlcdGgufDecisionInferenceProvider>(),
            contractFactories,
            _services.GetService<IGgufEmbeddingClient>());
        lock (_disposeLock)
        {
            if (_disposed)
            {
                provider.Dispose();
                throw new ObjectDisposedException(nameof(DeferredRlcdGgufDecisionInferenceProvider));
            }

            _provider = provider;
        }
    }

    private RlcdGgufDecisionInferenceProvider GetProvider()
    {
        lock (_disposeLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _provider
                ?? throw new ThemisConfigurationException("The deferred RLCD GGUF provider was not initialized.");
        }
    }

    private static (string Source, string OutputDirectory, string ModelRoot) ResolvePaths(
        RlcdGgufOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Model) &&
            !string.IsNullOrWhiteSpace(options.BundleDirectory))
        {
            throw new ThemisConfigurationException(
                "Configure a local GGUF BundleDirectory or Model, not both.");
        }

        if (!string.IsNullOrWhiteSpace(options.Model))
        {
            var source = options.Model;
            if (Directory.Exists(source))
            {
                var fullPath = Path.GetFullPath(source);
                var modelRoot = Path.GetDirectoryName(fullPath)
                    ?? throw new ThemisConfigurationException("The local GGUF model path must not be a filesystem root.");
                return (fullPath, fullPath, modelRoot);
            }

            var remoteRoot = ResolveModelRoot();
            if (Path.IsPathRooted(source))
                throw new DirectoryNotFoundException($"Local GGUF model directory '{source}' was not found.");

            if (!source.Contains('/') && !source.Contains('\\'))
            {
                var localPath = Path.GetFullPath(Path.Combine(remoteRoot, source));
                if (!localPath.StartsWith(
                        Path.TrimEndingDirectorySeparator(remoteRoot) + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new ThemisConfigurationException(
                        "RlcdGgufOptions.Model must be a model name inside the configured model storage directory.");
                }

                if (!Directory.Exists(localPath))
                    throw new DirectoryNotFoundException($"Local GGUF model directory '{localPath}' was not found.");
                return (localPath, localPath, remoteRoot);
            }

            var outputDirectory = Path.Combine(remoteRoot, $"gguf-{CreateCacheKey(source)}");
            return (source, outputDirectory, remoteRoot);
        }

        var configuredPath = options.BundleDirectory
            ?? Environment.GetEnvironmentVariable(RlcdGgufModelPacker.ModelPathEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            throw new ThemisConfigurationException(
                $"Set {RlcdGgufModelPacker.ModelPathEnvironmentVariable} or RlcdGgufOptions.BundleDirectory.");
        }

        if (!Path.IsPathRooted(configuredPath))
        {
            throw new ThemisConfigurationException(
                "RlcdGgufOptions.BundleDirectory must be an absolute path.");
        }

        var localDirectory = Path.GetFullPath(configuredPath);
        if (!Directory.Exists(localDirectory))
            throw new DirectoryNotFoundException($"Local GGUF source directory '{localDirectory}' does not exist.");
        var localRoot = Path.GetDirectoryName(localDirectory)
            ?? throw new ThemisConfigurationException("The local GGUF bundle path must not be a filesystem root.");
        return (localDirectory, localDirectory, localRoot);
    }

    private static string ResolveModelRoot()
    {
        var modelRoot = Environment.GetEnvironmentVariable(RlcdGgufModelPacker.ModelPathEnvironmentVariable);
        if (!Path.IsPathRooted(modelRoot))
        {
            throw new ThemisConfigurationException(
                $"{RlcdGgufModelPacker.ModelPathEnvironmentVariable} must contain an absolute directory path.");
        }

        return Path.GetFullPath(modelRoot);
    }

    private static string CreateCacheKey(string source)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(source));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

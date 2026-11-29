using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Interfaces;
using Themis.Core;
using Themis.Core.Configuration;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Core.Packing;
using Themis.Inference;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Models;
using Themis.Inference.Onnx;
using Themis.Inference.Providers;
using Themis.Common.Exceptions;

namespace Themis;

/// <summary>Provides dependency-injection registration extensions for Themis.</summary>
public static class ThemisServiceCollectionExtensions
{
    /// <summary>Registers Themis providers, routers, options, and orchestration services.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Themis services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemis(
        this IServiceCollection services,
        Action<ThemisOptions>? configure = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<ThemisOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }
        configureServices?.Invoke(services);
        services.AddThemisOnnxInferenceRuntime();
        services.AddHttpClient();
        services.AddThemisOnnxModelPackers(options =>
        {
            options.DefaultModelFile ??= "model.onnx";
            options.DefaultTokenizerFile ??= "tokenizer.json";
        });
        services.AddThemisHuggingFaceModelDownloader();
        services.AddThemisJsonWrapper();
        services.TryAddSingleton<IModelArtifactSource>(x =>
        {
            var options = x.GetRequiredService<IOptionsMonitor<ThemisOptions>>().CurrentValue;
            var modelStorageDirectory = ResolveModelStorageDirectory(options);
            var sourceOptions = new HuggingFaceModelSourceOptions
            {
                CacheDirectory = ThemisModelStorage.ResolveCacheDirectory(
                    modelStorageDirectory,
                    options.HuggingFaceCacheDirectory),
                AllowModelDownloads = options.AllowModelDownloads,
                PackOnMissingManifest = options.PackOnMissingManifest,
                IncludeFileNames = options.HuggingFaceIncludeFileNames,
                ExcludeFileNames = options.HuggingFaceExcludeFileNames,
                IncludeExtensions = options.HuggingFaceIncludeExtensions,
                ExcludeExtensions = options.HuggingFaceExcludeExtensions,
                TrustPolicy = options.ModelArtifactTrustPolicy
            };

            return new HuggingFaceModelArtifactSource(
                sourceOptions,
                x,
                x.GetService<ILogger<HuggingFaceModelArtifactSource>>(),
                x.GetServices<IOnnxDecisionContractFactory>());
        });
        services.TryAddSingleton<IDecisionInferenceProvider>(x =>
        {
            var options = x.GetRequiredService<IOptionsMonitor<ThemisOptions>>().CurrentValue;
            var rlcdInputOptions = options.Rlcd
                ?? throw new ThemisConfigurationException("ThemisOptions.Rlcd must not be null.");
            var configuredBundleDirectory = options.ModelBundleDirectory;

            if (!string.IsNullOrWhiteSpace(configuredBundleDirectory))
            {
                if (!string.IsNullOrWhiteSpace(options.Model))
                {
                    throw new ThemisConfigurationException(
                        "Configure a local ModelBundleDirectory or Model, not both.");
                }

                if (!Path.IsPathRooted(configuredBundleDirectory))
                {
                    throw new ThemisConfigurationException(
                        "ThemisOptions.ModelBundleDirectory must be an absolute path.");
                }

                if (options.PackOnMissingManifest)
                {
                    var fullPath = Path.GetFullPath(configuredBundleDirectory);
                    return CreateDeferredOnnxProvider(
                        x,
                        fullPath,
                        Path.GetDirectoryName(fullPath)
                            ?? throw new ThemisConfigurationException(
                                "ModelBundleDirectory must not be a filesystem root."),
                        fullPath,
                        "local",
                        rlcdInputOptions,
                        options.GetProviderConfiguration(ThemisOptions.DefaultOnnxProviderConfigurationKey));
                }

                return CreateOnnxProvider(
                    x,
                    CreateBundleLoader(x).Load(configuredBundleDirectory),
                    rlcdInputOptions,
                    options.GetProviderConfiguration(ThemisOptions.DefaultOnnxProviderConfigurationKey));
            }

            if (!string.IsNullOrWhiteSpace(options.Model))
            {
                if (Uri.TryCreate(options.Model, UriKind.Absolute, out var modelUri))
                {
                    var reference = ParseHuggingFaceReference(modelUri);
                    return new RemoteModelDecisionInferenceProvider(
                        x.GetRequiredService<IModelArtifactSource>(),
                        reference,
                        x.GetRequiredService<IInferenceRuntimeInitializer>(),
                        x.GetService<ILoggerFactory>(),
                        x.GetServices<IOnnxExecutionProviderPolicy>(),
                        rlcdInputOptions,
                        options.GetProviderConfiguration(ThemisOptions.DefaultOnnxProviderConfigurationKey),
                        x.GetServices<IOnnxDecisionContractFactory>());
                }

                var modelStorageDirectory = ResolveModelStorageDirectory(options);
                var localPath = ResolveLocalModelPath(options.Model, modelStorageDirectory);
                if (options.PackOnMissingManifest)
                {
                    return CreateDeferredOnnxProvider(
                        x,
                        localPath,
                        modelStorageDirectory,
                        options.Model,
                        "local",
                        rlcdInputOptions,
                        options.GetProviderConfiguration(ThemisOptions.DefaultOnnxProviderConfigurationKey));
                }

                return CreateOnnxProvider(
                    x,
                    CreateBundleLoader(x).Load(localPath),
                    rlcdInputOptions,
                    options.GetProviderConfiguration(ThemisOptions.DefaultOnnxProviderConfigurationKey));
            }

            throw new ThemisConfigurationException(
                "Themis requires ThemisOptions.ModelBundleDirectory to contain a local ONNX model " +
                "directory, or ThemisOptions.Model to contain a local model name or Hugging Face URL. " +
                "Register a custom IDecisionInferenceProvider when using a non-ONNX inference path.");
        });
        services.AddThemisDecisionRouter(x =>
        {
            var options = x.GetRequiredService<IOptionsMonitor<ThemisOptions>>().CurrentValue;
            var provider = x.GetRequiredService<IDecisionInferenceProvider>();
            var defaultModel = options.DefaultModel;
            var routeUnspecifiedRequestsToDefaultModel = options.RouteUnspecifiedRequestsToDefaultModel;
            if (provider is OnnxDecisionInferenceProvider onnxProvider)
            {
                if (!string.IsNullOrWhiteSpace(defaultModel) &&
                    !defaultModel.Equals(onnxProvider.ModelId, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ThemisConfigurationException(
                        $"ThemisOptions.DefaultModel '{defaultModel}' must match ONNX bundle modelId '{onnxProvider.ModelId}'.");
                }

                defaultModel = onnxProvider.ModelId;
                routeUnspecifiedRequestsToDefaultModel = true;
            }

            return new(
                string.IsNullOrWhiteSpace(defaultModel) ? "english" : defaultModel,
                options.AutoTaskDetection,
                options.ModelCacheCapacity)
            {
                RouteUnspecifiedRequestsToDefaultModel = routeUnspecifiedRequestsToDefaultModel
            };
        });
        return services;
    }

    /// <summary>Registers Themis' default JSON serializer without registering inference services.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisJsonWrapper(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IJsonWrapper, JsonWrapper>();
        return services;
    }

    private static string ResolveModelStorageDirectory(ThemisOptions options) =>
        ThemisModelStorage.ResolveRequiredRoot(
            Environment.GetEnvironmentVariable(ThemisModelStorage.EnvironmentVariable),
            options.ModelStorageDirectory);

    private static InferenceArtifactBundleLoader CreateBundleLoader(IServiceProvider services)
    {
        var contractFactories = services.GetServices<IOnnxDecisionContractFactory>().ToArray();
        return new InferenceArtifactBundleLoader(
            manifest => OnnxDecisionContractHandlerFactory.HasMatchingFactory(
                manifest,
                contractFactories),
            manifest => OnnxDecisionContractHandlerFactory.ValidateCustomManifest(
                manifest,
                contractFactories));
    }

    private static IDecisionInferenceProvider CreateOnnxProvider(
        IServiceProvider services,
        InferenceArtifactBundle bundle,
        RlcdInputOptions rlcdInputOptions,
        ThemisProviderConfiguration? providerConfiguration) =>
        new OnnxDecisionInferenceProvider(
            bundle,
            new Microsoft.ML.OnnxRuntime.RunOptions(),
            services.GetRequiredService<IInferenceRuntimeInitializer>(),
            services.GetService<ILoggerFactory>(),
            services.GetServices<IOnnxExecutionProviderPolicy>(),
            rlcdInputOptions,
            providerConfiguration,
            services.GetServices<IOnnxDecisionContractFactory>());

    private static IDecisionInferenceProvider CreateDeferredOnnxProvider(
        IServiceProvider services,
        string sourcePath,
        string modelRoot,
        string sourceName,
        string sourceRevision,
        RlcdInputOptions rlcdInputOptions,
        ThemisProviderConfiguration? providerConfiguration) =>
        new RemoteModelDecisionInferenceProvider(
            cancellationToken => ResolveLocalOnnxBundleAsync(
                services,
                sourcePath,
                modelRoot,
                cancellationToken),
            sourceName,
            sourceRevision,
            services.GetRequiredService<IInferenceRuntimeInitializer>(),
            services.GetService<ILoggerFactory>(),
            services.GetServices<IOnnxExecutionProviderPolicy>(),
            rlcdInputOptions,
            providerConfiguration,
            services.GetServices<IOnnxDecisionContractFactory>());

    private static async Task<string> ResolveLocalOnnxBundleAsync(
        IServiceProvider services,
        string sourcePath,
        string modelRoot,
        CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(sourcePath);
        if (!Directory.Exists(fullPath))
            throw new DirectoryNotFoundException($"Local ONNX model directory '{fullPath}' was not found.");

        if (File.Exists(Path.Combine(fullPath, "manifest.json")))
        {
            try
            {
                CreateBundleLoader(services).Load(fullPath).Dispose();
                return fullPath;
            }
            catch (InvalidDataException exception)
            {
                services.GetService<ILoggerFactory>()?
                    .CreateLogger("Themis.ModelBundleResolver")
                    .LogWarning(
                        exception,
                        "Repacking local ONNX artifacts at {BundlePath} because the existing manifest is invalid",
                        fullPath);
            }
        }

        var packer = services.GetRequiredService<IModelPackerRegistry>()
            .Get(Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey);
        await packer.PackAsync(new ModelPackRequest
        {
            Source = fullPath,
            OutputDirectory = fullPath,
            ModelRootDirectory = modelRoot
        }, cancellationToken).ConfigureAwait(false);
        return fullPath;
    }

    private static string ResolveLocalModelPath(string modelName, string storageDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelName);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageDirectory);
        if (Path.IsPathRooted(modelName) ||
            modelName.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(static segment => segment is "." or ".."))
        {
            throw new ArgumentException(
                "A local model name must be a relative name inside ModelStorageDirectory.",
                nameof(modelName));
        }

        var storagePath = Path.GetFullPath(storageDirectory);
        var modelPath = Path.GetFullPath(Path.Combine(storagePath, modelName));
        if (!modelPath.StartsWith(storagePath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The local model name escapes ModelStorageDirectory.", nameof(modelName));
        }

        return modelPath;
    }

    private static ModelArtifactReference ParseHuggingFaceReference(Uri modelUri)
    {
        if (!string.Equals(modelUri.Host, "huggingface.co", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Model URLs must point to huggingface.co.", nameof(modelUri));

        var segments = modelUri.AbsolutePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length < 2)
            throw new ArgumentException("A Hugging Face URL must contain an owner and model name.", nameof(modelUri));

        var revision = "main";
        if (segments.Length >= 4 &&
            (string.Equals(segments[2], "tree", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(segments[2], "resolve", StringComparison.OrdinalIgnoreCase)))
        {
            revision = segments[3];
        }

        return new ModelArtifactReference
        {
            RepositoryId = $"{segments[0]}/{segments[1]}",
            Revision = revision
        };
    }
}

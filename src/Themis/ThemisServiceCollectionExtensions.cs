using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Interfaces;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Inference;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Models;
using Themis.Inference.Ollama.Extensions;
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
        services.TryAddSingleton<IJsonWrapper, JsonWrapper>();
        services.TryAddSingleton<IModelArtifactSource>(x =>
        {
            var options = x.GetRequiredService<IOptions<ThemisOptions>>().Value;
            var modelStorageDirectory = ResolveModelStorageDirectory(options);
            var sourceOptions = new HuggingFaceModelSourceOptions
            {
                CacheDirectory = ThemisModelStorage.ResolveCacheDirectory(
                    modelStorageDirectory,
                    options.HuggingFaceCacheDirectory),
                AllowModelDownloads = options.AllowModelDownloads
            };

            return new HuggingFaceModelArtifactSource(
                sourceOptions,
                x,
                x.GetService<ILogger<HuggingFaceModelArtifactSource>>());
        });
        services.TryAddSingleton<IDecisionInferenceProvider>(x =>
        {
            var options = x.GetRequiredService<IOptions<ThemisOptions>>().Value;
            var rlcdInputOptions = options.Rlcd
                ?? throw new ThemisConfigurationException("ThemisOptions.Rlcd must not be null.");
            if (!string.IsNullOrWhiteSpace(options.ModelBundleDirectory))
            {
                if (!string.IsNullOrWhiteSpace(options.Model))
                {
                    throw new ThemisConfigurationException(
                        "Configure either ThemisOptions.ModelBundleDirectory or ThemisOptions.Model, not both.");
                }

                if (!Path.IsPathRooted(options.ModelBundleDirectory))
                {
                    throw new ThemisConfigurationException(
                        "ThemisOptions.ModelBundleDirectory must be an absolute path to a prepared ONNX bundle.");
                }

                var bundle = new InferenceArtifactBundleLoader().Load(options.ModelBundleDirectory);
                return new OnnxDecisionInferenceProvider(
                    bundle,
                    new Microsoft.ML.OnnxRuntime.RunOptions(),
                    x.GetRequiredService<IInferenceRuntimeInitializer>(),
                    x.GetService<ILoggerFactory>(),
                    x.GetServices<IOnnxExecutionProviderPolicy>(),
                    rlcdInputOptions);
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
                        rlcdInputOptions);
                }

                var modelStorageDirectory = ResolveModelStorageDirectory(options);
                var localPath = ResolveLocalModelPath(options.Model, modelStorageDirectory);
                return new OnnxDecisionInferenceProvider(
                    new InferenceArtifactBundleLoader().Load(localPath),
                    new Microsoft.ML.OnnxRuntime.RunOptions(),
                    x.GetRequiredService<IInferenceRuntimeInitializer>(),
                    x.GetService<ILoggerFactory>(),
                    x.GetServices<IOnnxExecutionProviderPolicy>(),
                    rlcdInputOptions);
            }

            throw new ThemisConfigurationException(
                "Themis requires ThemisOptions.ModelBundleDirectory to contain a prepared local ONNX bundle, or " +
                "ThemisOptions.Model to contain a local model name or Hugging Face URL. " +
                "Register a custom IDecisionInferenceProvider when using a non-ONNX inference path.");
        });
        services.TryAddSingleton<IModelRouter>(x => new ThemisModelRouter([], x.GetRequiredService<IInferenceProvider>()));
        services.TryAddSingleton<ThemisDecisionRouter>(x =>
        {
            var options = x.GetRequiredService<IOptions<ThemisOptions>>().Value;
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

            return new ThemisDecisionRouter(
                provider,
                new(
                    string.IsNullOrWhiteSpace(defaultModel) ? "english" : defaultModel,
                    options.AutoTaskDetection,
                    options.ModelCacheCapacity)
                {
                    RouteUnspecifiedRequestsToDefaultModel = routeUnspecifiedRequestsToDefaultModel
                },
                x.GetService<ILogger<ThemisDecisionRouter>>());
        });
        services.TryAddScoped<ThemisAgentOrchestrator>();
        return services;
    }

    /// <summary>Registers Ollama as the conversational inference provider and exposes its model catalog.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional Ollama endpoint and default-model configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisOllama(
        this IServiceCollection services,
        Action<OllamaOptions>? configure = null)
    {
        return OllamaServiceCollectionExtensions.AddThemisOllamaChat(services, configure);
    }

    private static string ResolveModelStorageDirectory(ThemisOptions options) =>
        ThemisModelStorage.ResolveRequiredRoot(
            Environment.GetEnvironmentVariable(ThemisModelStorage.EnvironmentVariable),
            options.ModelStorageDirectory);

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

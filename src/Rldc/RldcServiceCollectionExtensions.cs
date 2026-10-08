using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Rldc.Common;
using Rldc.Common.Interfaces;
using Rldc.Core;
using Rldc.Core.Interfaces;
using Rldc.Inference;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Extensions;
using Rldc.Inference.Models;
using Rldc.Inference.Providers;

namespace Rldc;

/// <summary>Provides dependency-injection registration extensions for Rldc.</summary>
public static class RldcServiceCollectionExtensions
{
    /// <summary>Registers Rldc providers, routers, options, and orchestration services.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional Rldc options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Rldc services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRldc(
        this IServiceCollection services,
        Action<RldcOptions>? configure = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<RldcOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }
        configureServices?.Invoke(services);
        services.AddRldcOnnxInferenceRuntime();
        services.AddHttpClient();
        services.TryAddSingleton<IJsonWrapper, JsonWrapper>();
        services.TryAddSingleton<IModelArtifactSource>(x =>
        {
            var options = x.GetRequiredService<IOptions<RldcOptions>>().Value;
            var modelStorageDirectory = ResolveModelStorageDirectory(options);
            var sourceOptions = new HuggingFaceModelSourceOptions
            {
                CacheDirectory = RldcModelStorage.ResolveCacheDirectory(
                    modelStorageDirectory,
                    options.HuggingFaceCacheDirectory),
                AllowModelDownloads = options.AllowModelDownloads
            };

            return new HuggingFaceModelArtifactSource(sourceOptions, x);
        });
        services.TryAddSingleton<IDecisionInferenceProvider>(x =>
        {
            var options = x.GetRequiredService<IOptions<RldcOptions>>().Value;
            if (!string.IsNullOrWhiteSpace(options.ModelBundleDirectory))
            {
                if (!string.IsNullOrWhiteSpace(options.Model))
                {
                    throw new InvalidOperationException(
                        "Configure either RldcOptions.ModelBundleDirectory or RldcOptions.Model, not both.");
                }

                if (!Path.IsPathRooted(options.ModelBundleDirectory))
                {
                    throw new InvalidOperationException(
                        "RldcOptions.ModelBundleDirectory must be an absolute path to a prepared ONNX bundle.");
                }

                var bundle = new InferenceArtifactBundleLoader().Load(options.ModelBundleDirectory);
                return new OnnxDecisionInferenceProvider(
                    bundle,
                    new Microsoft.ML.OnnxRuntime.RunOptions(),
                    x.GetRequiredService<IInferenceRuntimeInitializer>());
            }

            if (!string.IsNullOrWhiteSpace(options.Model))
            {
                if (Uri.TryCreate(options.Model, UriKind.Absolute, out var modelUri))
                {
                    var reference = ParseHuggingFaceReference(modelUri);
                    return new RemoteModelDecisionInferenceProvider(
                        x.GetRequiredService<IModelArtifactSource>(),
                        reference,
                        x.GetRequiredService<IInferenceRuntimeInitializer>());
                }

                var modelStorageDirectory = ResolveModelStorageDirectory(options);
                var localPath = ResolveLocalModelPath(options.Model, modelStorageDirectory);
                return new OnnxDecisionInferenceProvider(
                    new InferenceArtifactBundleLoader().Load(localPath),
                    new Microsoft.ML.OnnxRuntime.RunOptions(),
                    x.GetRequiredService<IInferenceRuntimeInitializer>());
            }

            throw new InvalidOperationException(
                "Rldc requires RldcOptions.ModelBundleDirectory to contain a prepared local ONNX bundle, or " +
                "RldcOptions.Model to contain a local model name or Hugging Face URL. " +
                "Register a custom IDecisionInferenceProvider when using a non-ONNX inference path.");
        });
        services.TryAddSingleton<IModelRouter>(x => new RldcModelRouter([], x.GetRequiredService<IInferenceProvider>()));
        services.TryAddSingleton<RldcDecisionRouter>(x =>
        {
            var options = x.GetRequiredService<IOptions<RldcOptions>>().Value;
            var provider = x.GetRequiredService<IDecisionInferenceProvider>();
            var defaultModel = options.DefaultModel;
            var routeUnspecifiedRequestsToDefaultModel = options.RouteUnspecifiedRequestsToDefaultModel;
            if (provider is OnnxDecisionInferenceProvider onnxProvider)
            {
                if (!string.IsNullOrWhiteSpace(defaultModel) &&
                    !defaultModel.Equals(onnxProvider.ModelId, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"RldcOptions.DefaultModel '{defaultModel}' must match ONNX bundle modelId '{onnxProvider.ModelId}'.");
                }

                defaultModel = onnxProvider.ModelId;
                routeUnspecifiedRequestsToDefaultModel = true;
            }

            return new RldcDecisionRouter(
                provider,
                new(
                    string.IsNullOrWhiteSpace(defaultModel) ? "english" : defaultModel,
                    options.AutoTaskDetection,
                    options.ModelCacheCapacity)
                {
                    RouteUnspecifiedRequestsToDefaultModel = routeUnspecifiedRequestsToDefaultModel
                });
        });
        services.TryAddScoped<RldcAgentOrchestrator>();
        return services;
    }

    /// <summary>Registers Ollama as the conversational inference provider and exposes its model catalog.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional Ollama endpoint and default-model configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRldcOllama(
        this IServiceCollection services,
        Action<OllamaOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<OllamaOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.AddHttpClient(nameof(OllamaInferenceProvider), ConfigureOllamaClient);
        services.AddHttpClient(nameof(OllamaModelCatalog), ConfigureOllamaClient);
        services.TryAddTransient(provider => new OllamaInferenceProvider(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(OllamaInferenceProvider)),
            provider.GetRequiredService<IOptions<OllamaOptions>>().Value));
        services.TryAddTransient(provider => new OllamaModelCatalog(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(OllamaModelCatalog))));
        services.TryAddTransient<IInferenceProvider>(provider =>
            provider.GetRequiredService<OllamaInferenceProvider>());
        services.TryAddTransient<IOllamaModelCatalog>(provider =>
            provider.GetRequiredService<OllamaModelCatalog>());
        return services;
    }

    private static void ConfigureOllamaClient(IServiceProvider services, HttpClient client)
    {
        var endpoint = services.GetRequiredService<IOptions<OllamaOptions>>().Value.Endpoint;
        if (endpoint is null ||
            !endpoint.IsAbsoluteUri ||
            (endpoint.Scheme is not "http" and not "https") ||
            !string.IsNullOrEmpty(endpoint.Query) ||
            !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new InvalidOperationException(
                "OllamaOptions.Endpoint must be an absolute HTTP or HTTPS base address without a query or fragment.");
        }

        var endpointBuilder = new UriBuilder(endpoint);
        if (!endpointBuilder.Path.EndsWith("/", StringComparison.Ordinal))
            endpointBuilder.Path += "/";
        client.BaseAddress = endpointBuilder.Uri;
    }

    private static string ResolveModelStorageDirectory(RldcOptions options) =>
        RldcModelStorage.ResolveRequiredRoot(
            Environment.GetEnvironmentVariable(RldcModelStorage.EnvironmentVariable),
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

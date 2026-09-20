using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Rldc.Common;
using Rldc.Core;
using Rldc.Core.Interfaces;
using Rldc.Inference;

namespace Rldc;

/// <summary>Provides dependency-injection registration extensions for Rldc.</summary>
public static class RldcServiceCollectionExtensions
{
    /// <summary>Registers Rldc providers, routers, options, and orchestration services.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional options configuration callback.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRldc(this IServiceCollection services, Action<RldcOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<RldcOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }
        services.AddSingleton<IJsonWrapper, JsonWrapper>();
        services.AddSingleton<DeterministicFakeProvider>();
        services.AddSingleton<IInferenceProvider>(x => x.GetRequiredService<DeterministicFakeProvider>());
        services.AddSingleton<IModelArtifactSource>(x =>
        {
            var options = x.GetRequiredService<IOptions<RldcOptions>>().Value;
            var sourceOptions = new HuggingFaceModelSourceOptions
            {
                CacheDirectory = options.HuggingFaceCacheDirectory
                    ?? Path.Combine(AppContext.BaseDirectory, "rldc-model-cache"),
                AccessToken = options.HuggingFaceAccessToken,
                ReadTokenFromEnvironment = options.HuggingFaceReadTokenFromEnvironment
            };
            return new HuggingFaceModelArtifactSource(new HttpClient(), sourceOptions);
        });
        services.AddSingleton<IDecisionInferenceProvider>(x =>
        {
            var options = x.GetRequiredService<IOptions<RldcOptions>>().Value;
            if (options.UseDeterministicProvider)
                return x.GetRequiredService<DeterministicFakeProvider>();

            if (!string.IsNullOrWhiteSpace(options.Model))
            {
                if (Uri.TryCreate(options.Model, UriKind.Absolute, out var modelUri))
                {
                    var reference = ParseHuggingFaceReference(modelUri);
                    return new RemoteModelDecisionInferenceProvider(
                        x.GetRequiredService<IModelArtifactSource>(),
                        reference);
                }

                var localPath = ResolveLocalModelPath(options.Model, options.ModelStorageDirectory);
                return new OnnxDecisionInferenceProvider(new InferenceArtifactBundleLoader().Load(localPath));
            }

            throw new InvalidOperationException(
                "Rldc requires RldcOptions.Model to contain a local model name or Hugging Face URL. " +
                "Set UseDeterministicProvider=true only for tests or development.");
        });
        services.AddSingleton<IModelRouter>(x => new ModelRouter([], x.GetRequiredService<IInferenceProvider>()));
        services.AddSingleton<DecisionRouter>(x =>
        {
            var options = x.GetRequiredService<IOptions<RldcOptions>>().Value;
            return new DecisionRouter(x.GetRequiredService<IDecisionInferenceProvider>(), new(options.DefaultModel, options.AutoTaskDetection, options.ModelCacheCapacity));
        });
        services.AddScoped<AgentOrchestrator>();
        services.AddScoped<IWorkflowRouter, WorkflowRouter>();
        return services;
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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Rldc.Common;
using Rldc.Core;
using Rldc.TorchSharp;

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

            if (!string.IsNullOrWhiteSpace(options.ModelBundlePath))
                return new TorchSharpDecisionInferenceProvider(options.ModelBundlePath);

            if (!string.IsNullOrWhiteSpace(options.HuggingFaceRepositoryId))
            {
                return new RemoteModelDecisionInferenceProvider(
                    x.GetRequiredService<IModelArtifactSource>(),
                    new ModelArtifactReference
                    {
                        RepositoryId = options.HuggingFaceRepositoryId,
                        Revision = options.HuggingFaceRevision
                    });
            }

            throw new InvalidOperationException(
                "Rldc requires RldcOptions.ModelBundlePath or HuggingFaceRepositoryId for real inference. " +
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
}

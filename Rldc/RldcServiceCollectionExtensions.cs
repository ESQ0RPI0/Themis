using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Rldc.Common;
using Rldc.Core;

namespace Rldc;

public static class RldcServiceCollectionExtensions
{
    public static IServiceCollection AddRldc(this IServiceCollection services, Action<RldcOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<RldcOptions>();
        if (configure is not null) services.Configure(configure);
        services.AddSingleton<IJsonWrapper, JsonWrapper>();
        services.AddSingleton<DeterministicFakeProvider>();
        services.AddSingleton<IInferenceProvider>(x => x.GetRequiredService<DeterministicFakeProvider>());
        services.AddSingleton<IDecisionInferenceProvider>(x => x.GetRequiredService<DeterministicFakeProvider>());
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

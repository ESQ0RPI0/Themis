using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Themis;
using Themis.Core;

namespace Themis.Maf.Extensions;

/// <summary>Provides dependency-injection registration for the Themis MAF integration.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Themis and the MAF chat-client adapter.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional MAF options configuration callback.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Themis or MAF services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisMaf(
        this IServiceCollection services,
        Action<ThemisMafOptions>? configure = null,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemis(configureThemis, configureServices);
        services.AddOptions<ThemisMafOptions>();
        if (configure is not null)
            services.Configure(configure);
        services.TryAddSingleton<IThemisMafProvider, ThemisInferenceMafProvider>();
        services.TryAddSingleton<ThemisMafChatClient>();
        services.TryAddSingleton<ThemisMafAgentFactory>();
        services.TryAddSingleton<Microsoft.Extensions.AI.IChatClient>(provider =>
            provider.GetRequiredService<ThemisMafChatClient>());
        return services;
    }

    /// <summary>Registers a keyed MAF chat client backed by Themis decision inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve this decision-backed chat client.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Themis services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisDecisionMaf(
        this IServiceCollection services,
        string serviceKey,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        services.AddThemis(configureThemis, configureServices);
        services.TryAddKeyedSingleton<IChatClient, ThemisDecisionMafChatClient>(serviceKey);
        return services;
    }

    /// <summary>Registers a keyed decision-contract proxy around a host-provided chat client.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve the constrained decision client.</param>
    /// <param name="innerServiceKey">Key of the host-provided chat client to wrap.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Themis services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisDecisionMafProxy(
        this IServiceCollection services,
        string serviceKey,
        string innerServiceKey,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(innerServiceKey);
        if (string.Equals(serviceKey, innerServiceKey, StringComparison.Ordinal))
            throw new ArgumentException(
                "The decision proxy and its inner chat client must use different service keys.",
                nameof(innerServiceKey));

        services.AddThemis(configureThemis, configureServices);
        services.TryAddKeyedSingleton<IChatClient>(serviceKey, (provider, _) =>
            new ThemisDecisionMafProxy(
                provider.GetRequiredKeyedService<IChatClient>(innerServiceKey),
                provider.GetRequiredService<Themis.Common.Interfaces.IJsonWrapper>()));
        return services;
    }

    /// <summary>Registers a keyed Themis decision agent pinned to one model.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve the agent.</param>
    /// <param name="model">Model identifier pinned to the agent.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Themis services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisDecisionAgent(
        this IServiceCollection services,
        string serviceKey,
        string model,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        services.AddThemis(configureThemis, configureServices);
        services.TryAddKeyedSingleton<IThemisDecisionAgent>(serviceKey, (provider, _) =>
            new ThemisMafDecisionAgent(provider.GetRequiredService<ThemisDecisionRouter>(), model));
        return services;
    }

    /// <summary>Registers the keyed decision agent as an executable MAF function.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key shared by the decision agent and generated function.</param>
    /// <param name="toolName">Function name exposed to the calling MAF agent.</param>
    /// <param name="description">Description exposed to the calling MAF agent.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection RegisterThemisAsTool(
        this IServiceCollection services,
        string serviceKey,
        string toolName,
        string description)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        services.TryAddKeyedSingleton<AIFunction>(serviceKey, (provider, _) =>
        {
            var agent = provider.GetRequiredKeyedService<IThemisDecisionAgent>(serviceKey);
            var tool = new ThemisDecisionTool(
                agent,
                provider.GetRequiredService<Themis.Common.Interfaces.IJsonWrapper>());
            return AIFunctionFactory.Create(
                tool.InvokeAsync,
                toolName,
                description);
        });
        return services;
    }
}

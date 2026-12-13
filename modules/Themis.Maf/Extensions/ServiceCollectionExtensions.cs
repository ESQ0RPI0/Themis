using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Agents.AI;
using Themis;
using Themis.Common.Interfaces;
using Themis.Core;
using Themis.Core.Extensions;

namespace Themis.Maf.Extensions;

/// <summary>Provides dependency-injection registration for the Themis MAF integration.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers a keyed MAF client backed by typed Themis decision inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve this decision-backed client.</param>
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
        services.TryAddKeyedSingleton<IChatClient>(serviceKey, (provider, _) =>
            new ThemisDecisionMafChatClient(
                provider.GetRequiredService<ThemisDecisionRouter>(),
                provider.GetRequiredService<IJsonWrapper>()));
        return services;
    }

    /// <summary>Registers a keyed MAF decision client without the default ONNX services.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve this decision-backed client.</param>
    /// <param name="routerOptions">Routing settings for the registered decision router.</param>
    /// <param name="providerKey">Optional key of a decision inference provider.</param>
    /// <param name="configureServices">Optional callback for registering the decision inference provider.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisDecisionMafWithProvider(
        this IServiceCollection services,
        string serviceKey,
        DecisionRouterOptions routerOptions,
        string? providerKey = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentNullException.ThrowIfNull(routerOptions);
        if (providerKey is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);

        configureServices?.Invoke(services);
        services.AddThemisJsonWrapper();
        services.AddThemisDecisionRouter(routerOptions);
        services.TryAddKeyedSingleton<IChatClient>(serviceKey, (provider, _) =>
            new ThemisDecisionMafChatClient(
                provider.GetRequiredService<ThemisDecisionRouter>(),
                provider.GetRequiredService<IJsonWrapper>(),
                providerKey));
        return services;
    }

    /// <summary>Registers a host-chat proxy without registering Themis inference or ONNX services.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve the constrained decision client.</param>
    /// <param name="innerServiceKey">Key of the host-provided chat client to wrap.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback; no router or inference provider is registered.</param>
    /// <param name="configureServices">Optional callback for registering host services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisDecisionMafProxy(
        this IServiceCollection services,
        string serviceKey,
        string innerServiceKey,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null) =>
        AddThemisDecisionMafProxyCore(
            services,
            serviceKey,
            innerServiceKey,
            new ThemisDecisionMafProxyOptions(),
            configureThemis,
            configureServices);

    /// <summary>Registers a host-chat proxy that treats all request content as untrusted data.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve the constrained decision client.</param>
    /// <param name="innerServiceKey">Key of the host-provided chat client to wrap.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering host services.</param>
    /// <param name="configureProxy">Optional callback for host-owned trusted system instructions.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisDecisionMafProxySecure(
        this IServiceCollection services,
        string serviceKey,
        string innerServiceKey,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null,
        Action<ThemisDecisionMafProxyOptionsBuilder>? configureProxy = null)
    {
        var builder = new ThemisDecisionMafProxyOptionsBuilder();
        configureProxy?.Invoke(builder);
        return AddThemisDecisionMafProxyCore(
            services,
            serviceKey,
            innerServiceKey,
            new ThemisDecisionMafProxyOptions
            {
                TreatRequestSystemMessagesAsInstructions = false,
                TrustedSystemInstructions = builder.TrustedSystemInstructions
            },
            configureThemis,
            configureServices);
    }

    private static IServiceCollection AddThemisDecisionMafProxyCore(
        IServiceCollection services,
        string serviceKey,
        string innerServiceKey,
        ThemisDecisionMafProxyOptions options,
        Action<ThemisOptions>? configureThemis,
        Action<IServiceCollection>? configureServices)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(innerServiceKey);
        if (string.Equals(serviceKey, innerServiceKey, StringComparison.Ordinal))
            throw new ArgumentException(
                "The decision proxy and its inner chat client must use different service keys.",
                nameof(innerServiceKey));
        if (!options.TreatRequestSystemMessagesAsInstructions &&
            services.Any(descriptor =>
                descriptor.ServiceType == typeof(IChatClient) &&
                descriptor.IsKeyedService &&
                Equals(descriptor.ServiceKey, serviceKey)))
        {
            throw new InvalidOperationException(
                $"A chat client is already registered for proxy key '{serviceKey}'. Register the secure proxy before other registrations for this key.");
        }
        ArgumentNullException.ThrowIfNull(
            options.TrustedSystemInstructions,
            nameof(ThemisDecisionMafProxyOptions.TrustedSystemInstructions));
        if (options.TrustedSystemInstructions.Any(static instruction =>
                string.IsNullOrWhiteSpace(instruction)))
        {
            throw new ArgumentException(
                "Trusted proxy system instructions must not be empty.",
                nameof(options));
        }

        if (configureThemis is not null)
            services.Configure(configureThemis);
        configureServices?.Invoke(services);
        if (!options.TreatRequestSystemMessagesAsInstructions &&
            services.Any(descriptor =>
                descriptor.ServiceType == typeof(IChatClient) &&
                descriptor.IsKeyedService &&
                Equals(descriptor.ServiceKey, serviceKey)))
        {
            throw new InvalidOperationException(
                $"The host service callback registered a chat client for secure proxy key '{serviceKey}'.");
        }
        services.AddThemisJsonWrapper();
        services.TryAddKeyedSingleton<IChatClient>(serviceKey, (provider, _) =>
            new ThemisDecisionMafProxy(
                provider.GetRequiredKeyedService<IChatClient>(innerServiceKey),
                provider.GetRequiredService<IJsonWrapper>(),
                options));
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

    /// <summary>Registers a native MAF agent backed by typed Themis decision inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to resolve the agent.</param>
    /// <param name="model">Model identifier pinned to the agent.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Themis services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisDecisionAIAgent(
        this IServiceCollection services,
        string serviceKey,
        string model,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        services.AddThemisDecisionAgent(serviceKey, model, configureThemis, configureServices);
        services.TryAddKeyedSingleton<AIAgent>(serviceKey, (provider, _) =>
            new ThemisDecisionAIAgent(
                provider.GetRequiredKeyedService<IThemisDecisionAgent>(serviceKey),
                provider.GetRequiredService<IJsonWrapper>(),
                serviceKey));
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

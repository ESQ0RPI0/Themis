using Azure.AI.Extensions.OpenAI;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Common.Exceptions;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Foundry.Providers;

namespace Themis.Inference.Foundry;

/// <summary>Registers Microsoft Foundry decision inference services.</summary>
public static class FoundryServiceCollectionExtensions
{
    /// <summary>Registers a remote Foundry provider for typed Themis decisions.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Foundry project endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisFoundryDecisionInference(
        this IServiceCollection services,
        Action<FoundryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.AddOptions<FoundryOptions>();
        services.Configure(configure);
        services.TryAddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
        services.TryAddSingleton(provider =>
        {
            var endpoint = provider.GetRequiredService<IOptions<FoundryOptions>>().Value.ProjectEndpoint;
            if (endpoint is null ||
                !endpoint.IsAbsoluteUri ||
                endpoint.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(endpoint.UserInfo) ||
                !string.IsNullOrEmpty(endpoint.Query) ||
                !string.IsNullOrEmpty(endpoint.Fragment) ||
                !IsProjectEndpoint(endpoint))
            {
                throw new ThemisConfigurationException(
                    "FoundryOptions.ProjectEndpoint must use the /api/projects/<project> path on an absolute HTTPS URI without credentials, query, or fragment.");
            }

            return new ProjectResponsesClient(
                endpoint,
                provider.GetRequiredService<TokenCredential>());
        });
        services.TryAddSingleton<IFoundryResponsesClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<FoundryOptions>>().Value;
            return new FoundryResponsesClient(
                provider.GetRequiredService<ProjectResponsesClient>(),
                options.TreatMafSystemMessagesAsInstructions,
                options.TrustedSystemInstructions);
        });
        services.TryAddSingleton<IDecisionInferenceProvider>(provider =>
            new FoundryDecisionInferenceProvider(
                provider.GetRequiredService<IFoundryResponsesClient>(),
                provider.GetService<ILogger<FoundryDecisionInferenceProvider>>(),
                provider.GetRequiredService<IOptions<FoundryOptions>>()
                    .Value
                    .TreatMafSystemMessagesAsInstructions));
        return services;
    }

    /// <summary>Registers a Foundry provider that treats request-owned messages as untrusted data.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Foundry project endpoint and trusted host-instruction configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisFoundryDecisionInferenceSecure(
        this IServiceCollection services,
        Action<FoundryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return services.AddThemisFoundryDecisionInference(options =>
        {
            configure(options);
            options.TreatMafSystemMessagesAsInstructions = false;
        });
    }

    /// <summary>Registers a separately configured keyed Foundry decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configure">Foundry project endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisFoundryDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<FoundryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentNullException.ThrowIfNull(configure);

        var optionsName = $"Themis.Foundry:{serviceKey}";
        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
            new FoundryDecisionInferenceProvider(
                provider.GetRequiredKeyedService<IFoundryResponsesClient>(serviceKey),
                provider.GetService<ILogger<FoundryDecisionInferenceProvider>>(),
                provider.GetRequiredService<IOptionsMonitor<FoundryOptions>>()
                    .Get($"Themis.Foundry:{serviceKey}")
                    .TreatMafSystemMessagesAsInstructions));
        services.AddOptions<FoundryOptions>(optionsName);
        services.Configure(optionsName, configure);
        services.TryAddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
        services.TryAddKeyedSingleton<TokenCredential>(
            serviceKey,
            (provider, _) => provider.GetRequiredService<TokenCredential>());
        services.AddKeyedSingleton<ProjectResponsesClient>(serviceKey, (provider, _) =>
        {
            var endpoint = provider.GetRequiredService<IOptionsMonitor<FoundryOptions>>()
                .Get(optionsName).ProjectEndpoint;
            if (endpoint is null ||
                !endpoint.IsAbsoluteUri ||
                endpoint.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(endpoint.UserInfo) ||
                !string.IsNullOrEmpty(endpoint.Query) ||
                !string.IsNullOrEmpty(endpoint.Fragment) ||
                !IsProjectEndpoint(endpoint))
            {
                throw new ThemisConfigurationException(
                    "FoundryOptions.ProjectEndpoint must use the /api/projects/<project> path on an absolute HTTPS URI without credentials, query, or fragment.");
            }

            return new ProjectResponsesClient(
                endpoint,
                provider.GetRequiredKeyedService<TokenCredential>(serviceKey));
        });
        services.AddKeyedSingleton<IFoundryResponsesClient>(serviceKey, (provider, _) =>
        {
            var options = provider.GetRequiredService<IOptionsMonitor<FoundryOptions>>()
                .Get(optionsName);
            return new FoundryResponsesClient(
                provider.GetRequiredKeyedService<ProjectResponsesClient>(serviceKey),
                options.TreatMafSystemMessagesAsInstructions,
                options.TrustedSystemInstructions);
        });
        return services;
    }

    /// <summary>Registers a keyed Foundry provider that treats request-owned messages as untrusted data.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configure">Foundry project endpoint and trusted host-instruction configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisFoundryDecisionInferenceSecure(
        this IServiceCollection services,
        string serviceKey,
        Action<FoundryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return services.AddThemisFoundryDecisionInference(serviceKey, options =>
        {
            configure(options);
            options.TreatMafSystemMessagesAsInstructions = false;
        });
    }

    private static bool IsProjectEndpoint(Uri endpoint)
    {
        var segments = endpoint.AbsolutePath.Trim('/').Split('/');
        return segments.Length == 3 &&
               string.Equals(segments[0], "api", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(segments[1], "projects", StringComparison.OrdinalIgnoreCase) &&
               !string.IsNullOrWhiteSpace(segments[2]);
    }
}

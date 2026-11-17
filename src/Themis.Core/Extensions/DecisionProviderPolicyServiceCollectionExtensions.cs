using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;

namespace Themis.Core.Extensions;

/// <summary>Registers opt-in decision-provider policies.</summary>
public static class DecisionProviderPolicyServiceCollectionExtensions
{
    /// <summary>Registers a keyed provider that escalates uncertain answers from two keyed providers.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="providerKey">New key used to select the composed provider.</param>
    /// <param name="primaryProviderKey">Registered provider key used for the initial decision.</param>
    /// <param name="escalationProviderKey">Registered provider key used for escalation.</param>
    /// <param name="options">Measured thresholds and resource bounds for escalation.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisConfidenceEscalationProvider(
        this IServiceCollection services,
        string providerKey,
        string primaryProviderKey,
        string escalationProviderKey,
        ConfidenceEscalationOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryProviderKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(escalationProviderKey);
        ArgumentNullException.ThrowIfNull(options);
        if (string.Equals(providerKey, primaryProviderKey, StringComparison.Ordinal) ||
            string.Equals(providerKey, escalationProviderKey, StringComparison.Ordinal))
            throw new ArgumentException("The composed provider key must differ from its dependency keys.", nameof(providerKey));
        options.Validate();

        services.AddThemisKeyedDecisionInferenceProvider(providerKey, provider =>
            new ConfidenceEscalatingDecisionInferenceProvider(
                provider.GetRequiredKeyedService<IDecisionInferenceProvider>(primaryProviderKey),
                provider.GetRequiredKeyedService<IDecisionInferenceProvider>(escalationProviderKey),
                options));
        return services;
    }
}

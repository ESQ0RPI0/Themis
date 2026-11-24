using System.Text.Json;
using System.Text.Json.Nodes;
using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Inference.Remote.SystemOne;

/// <summary>Provides fluent customization methods for System One protocol registration.</summary>
public static class SystemOneDecisionHttpProtocolOptionsExtensions
{
    /// <summary>Adds a callback that can modify the mapped request body before it is sent.</summary>
    /// <param name="options">System One protocol options being configured.</param>
    /// <param name="customizer">Callback receiving the Themis request, model identifier, and mutable JSON body.</param>
    /// <returns>The same options instance for additional configuration.</returns>
    public static SystemOneDecisionHttpProtocolOptions AddRequestCustomizer(
        this SystemOneDecisionHttpProtocolOptions options,
        Action<DecisionRequest, string, JsonObject> customizer)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(customizer);
        options.AddRequestCustomizerCore(customizer);
        return options;
    }

    /// <summary>Adds a callback that can customize a mapped response using its raw System One JSON.</summary>
    /// <param name="options">System One protocol options being configured.</param>
    /// <param name="customizer">Callback receiving the request, model, raw response, and mapped response.</param>
    /// <returns>The same options instance for additional configuration.</returns>
    public static SystemOneDecisionHttpProtocolOptions AddResponseCustomizer(
        this SystemOneDecisionHttpProtocolOptions options,
        Func<DecisionRequest, string, JsonElement, DecisionResponse, DecisionResponse> customizer)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(customizer);
        options.AddResponseCustomizerCore(customizer);
        return options;
    }
}

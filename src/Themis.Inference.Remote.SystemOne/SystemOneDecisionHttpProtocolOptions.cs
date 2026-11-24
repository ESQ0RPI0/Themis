using System.Text.Json;
using System.Text.Json.Nodes;
using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Inference.Remote.SystemOne;

/// <summary>Stores request and response customizers for System One protocol mapping.</summary>
public sealed class SystemOneDecisionHttpProtocolOptions
{
    private readonly List<Action<DecisionRequest, string, JsonObject>> _requestCustomizers = [];
    private readonly List<Func<DecisionRequest, string, JsonElement, DecisionResponse, DecisionResponse>>
        _responseCustomizers = [];

    /// <summary>Gets the request customizers applied before each request is sent.</summary>
    internal IReadOnlyList<Action<DecisionRequest, string, JsonObject>> RequestCustomizers =>
        _requestCustomizers;

    /// <summary>Gets the response customizers applied after standard response mapping.</summary>
    internal IReadOnlyList<Func<DecisionRequest, string, JsonElement, DecisionResponse, DecisionResponse>>
        ResponseCustomizers => _responseCustomizers;

    /// <summary>Adds a callback that can modify the mapped request body before it is sent.</summary>
    /// <param name="customizer">Callback receiving the Themis request, model identifier, and mutable JSON body.</param>
    internal void AddRequestCustomizerCore(Action<DecisionRequest, string, JsonObject> customizer)
    {
        ArgumentNullException.ThrowIfNull(customizer);
        _requestCustomizers.Add(customizer);
    }

    /// <summary>Stores a response customizer for the protocol instance.</summary>
    /// <param name="customizer">Callback to invoke after the standard response mapping.</param>
    internal void AddResponseCustomizerCore(
        Func<DecisionRequest, string, JsonElement, DecisionResponse, DecisionResponse> customizer)
    {
        ArgumentNullException.ThrowIfNull(customizer);
        _responseCustomizers.Add(customizer);
    }
}

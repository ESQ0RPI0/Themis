using System.ComponentModel;
using System.Text.Json;
using Themis.Common.Interfaces;
using Themis.Common.Requests;

namespace Themis.Maf;

/// <summary>Creates an MAF-callable function that invokes one typed decision agent.</summary>
internal sealed class ThemisDecisionTool(
    IThemisDecisionAgent agent,
    IJsonWrapper jsonWrapper)
{
    private readonly IThemisDecisionAgent _agent = agent ?? throw new ArgumentNullException(nameof(agent));
    private readonly IJsonWrapper _jsonWrapper = jsonWrapper ?? throw new ArgumentNullException(nameof(jsonWrapper));

    /// <summary>Evaluates a JSON decision request and returns its typed response.</summary>
    /// <param name="requestJson">JSON object containing a complete decision request.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The echoed request and typed decision response.</returns>
    [Description("Evaluates one complete JSON DecisionRequest and returns typed decision answers.")]
    public Task<ThemisDecisionChatResponse> InvokeAsync(
        [Description("A JSON object containing state, centralQuestion, questions, and optional model, task, lang, or extras fields.")]
        string requestJson,
        CancellationToken cancellationToken = default)
    {
        var parsedRequest = ThemisDecisionRequestJson.Deserialize(requestJson, _jsonWrapper);
        return CreateResponseAsync(parsedRequest.Request, parsedRequest.OriginalJson, cancellationToken);
    }

    private async Task<ThemisDecisionChatResponse> CreateResponseAsync(
        DecisionRequest request,
        JsonElement originalJson,
        CancellationToken cancellationToken)
    {
        var decision = await _agent.RunAsync(request, cancellationToken).ConfigureAwait(false);
        return new ThemisDecisionChatResponse(originalJson, decision);
    }
}

using Themis.Common;
using Themis.Common.Requests;

namespace Themis.Core;

/// <summary>Resolves model routes for decision requests.</summary>
internal sealed class DecisionRouteResolver
{
    private static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> TypedWorkflows =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            ["agent_trace_observability"] = new HashSet<string>(["action", "needs_review", "outcome", "risk", "urgency"]),
            ["customer_service"] = new HashSet<string>(["action", "category", "churn_risk", "needs_human", "urgency"]),
            ["invoice_processing"] = new HashSet<string>(["discrepancy_severity", "disposition", "duplicate", "matches_order", "urgency"]),
            ["security_incidents"] = new HashSet<string>(["credential_compromise", "disposition", "severity", "true_positive", "urgency"])
        };

    private readonly DecisionRouterOptions _options;

    /// <summary>Creates a route resolver with the router's configured defaults.</summary>
    /// <param name="options">Routing options used to select default models and workflows.</param>
    internal DecisionRouteResolver(DecisionRouterOptions options)
    {
        _options = options;
    }

    /// <summary>Selects a model and explains the routing decision.</summary>
    /// <param name="request">Decision request to route.</param>
    /// <returns>Metadata describing the selected route.</returns>
    internal RoutingMetadata Route(DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.IsNullOrWhiteSpace(request.Model))
        {
            var model = _options.RouteUnspecifiedRequestsToDefaultModel
                ? request.Model.Trim()
                : CanonicalModel(request.Model);
            return new(model, "explicit model", request.Language);
        }

        if (_options.RouteUnspecifiedRequestsToDefaultModel)
            return new(_options.DefaultModel, "single-model provider", request.Language);

        if (string.Equals(request.Task, "typed_decisions", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.Task, "themis", StringComparison.OrdinalIgnoreCase))
            return new("themis", "explicit task", request.Language);

        var workflow = MatchTypedWorkflow(request);
        if (_options.AutoTaskDetection && workflow is not null)
            return new("themis", $"exact typed-workflow detection: {workflow}", request.Language, Workflow: workflow);

        if (!string.IsNullOrWhiteSpace(request.Language))
            return RouteLanguage(request.Language, "explicit language");

        var stateText = DecisionRequestStateProjection.ToModelInputJson(request);
        if (string.IsNullOrWhiteSpace(stateText))
            return new(CanonicalModel(_options.DefaultModel), "default", _options.DefaultLanguage);

        var detected = LanguageDetector.Detect(stateText);
        return detected.Script is not "unknown"
            ? RouteLanguage(detected.Language, "detected language/script", detected)
            : new(CanonicalModel(_options.DefaultModel), "default", _options.DefaultLanguage);
    }

    /// <summary>Selects a model and provider and explains the routing decision.</summary>
    /// <param name="request">Routed decision request.</param>
    /// <returns>Metadata describing the selected provider and model.</returns>
    internal RoutingMetadata RouteRouted(RouteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Request);
        if (request.ProviderKey is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(request.ProviderKey);
        return Route(request.Request) with { ProviderKey = request.ProviderKey };
    }

    /// <summary>Converts a model alias to its canonical route identifier.</summary>
    /// <param name="model">Model identifier or alias.</param>
    /// <returns>The canonical model identifier.</returns>
    internal string CanonicalModel(string model)
    {
        return model.Trim().ToLowerInvariant() switch
        {
            "en" or "laya" or "base" or "default" => "english",
            "multi" or "ml" or "multilingual" or "laya-multilingual" => "multilingual",
            "typed" or "typed_decisions" or "themis" or "decisions" or "laya-themis" => "themis",
            var value => value
        };
    }

    private static RoutingMetadata RouteLanguage(string language, string reason, LanguageInfo? detected = null)
    {
        return new(
            language.Equals("en", StringComparison.OrdinalIgnoreCase) ? "english" : "multilingual",
            reason,
            language,
            detected?.Script);
    }

    private static string? MatchTypedWorkflow(DecisionRequest request)
    {
        var ids = request.Questions.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var workflow in TypedWorkflows)
        {
            if (ids.SetEquals(workflow.Value))
                return workflow.Key;
        }

        return null;
    }
}

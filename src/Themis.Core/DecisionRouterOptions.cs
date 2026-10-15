namespace Rldc.Core;

/// <summary>Configures model selection and the decision-agent cache.</summary>
/// <param name="DefaultModel">Default model identifier used when no route is selected.</param>
/// <param name="AutoTaskDetection">Whether known question sets select the typed-decisions model.</param>
/// <param name="MaxLoaded">Maximum number of decision agents retained in memory.</param>
/// <param name="DefaultLanguage">Optional language used by the default route.</param>
public sealed record DecisionRouterOptions(
    string DefaultModel = "english",
    bool AutoTaskDetection = false,
    int MaxLoaded = 1,
    string? DefaultLanguage = null)
{
    /// <summary>Gets or initializes whether a single-model provider receives every request without an explicit model.</summary>
    public bool RouteUnspecifiedRequestsToDefaultModel { get; init; }
}

using System.Text.Json.Serialization;

namespace Themis.SupportTriage;

/// <summary>Contains synthetic support-ticket details passed to the decision provider.</summary>
/// <param name="Message">Customer-provided issue summary.</param>
/// <param name="BusinessImpact">Known impact on the customer's work.</param>
/// <param name="PriorActions">Safe troubleshooting steps already attempted.</param>
public sealed record SupportTicket(
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("businessImpact")] string BusinessImpact,
    [property: JsonPropertyName("priorActions")] IReadOnlyList<string> PriorActions);

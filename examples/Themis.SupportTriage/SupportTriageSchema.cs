using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Responses;
using Themis.Core;

namespace Themis.SupportTriage;

/// <summary>Defines the support team and response urgency for a ticket.</summary>
/// <param name="Department">Team selected to own the issue.</param>
/// <param name="DepartmentConfidence">Provider confidence in the selected team.</param>
/// <param name="UrgencyLabel">Human-readable urgency label from the score legend.</param>
/// <param name="UrgencyScore">Selected urgency level from zero to three.</param>
/// <param name="UrgencyConfidence">Provider confidence in the selected urgency.</param>
public sealed record SupportTriageSchema(
    string Department,
    double DepartmentConfidence,
    string UrgencyLabel,
    double UrgencyScore,
    double UrgencyConfidence) : IDecisionSchema<SupportTriageSchema, SupportTicket>
{
    /// <summary>Gets the central question for support-ticket triage.</summary>
    public static string CentralQuestion =>
        "How should this customer support request be routed and prioritized?";

    /// <summary>Gets the fixed routing and urgency questions used by the sample.</summary>
    public static IReadOnlyDictionary<string, QuestionDefinition> Questions { get; } =
        new Dictionary<string, QuestionDefinition>
        {
            ["department"] = QuestionDefinition.FromCriteria(
                QuestionType.Choice,
                "Choose the team that owns the primary issue.",
                new Dictionary<string, string>
                {
                    ["billing"] = "charges, invoices, refunds, and subscription payments",
                    ["account_support"] = "sign-in, identity, and workspace access",
                    ["technical_support"] = "product defects, integrations, and service outages",
                    ["security"] = "suspicious access, exposed credentials, and authorization concerns",
                    ["fulfillment"] = "shipping, delivery, returns, and replacement orders"
                }),
            ["urgency"] = QuestionDefinition.FromCriteria(
                QuestionType.Score,
                "Rate how quickly a human support team should respond based on impact and timing.",
                new[] { "routine", "soon", "urgent", "critical" })
        };

    /// <summary>Maps the provider's typed answers to the sample result.</summary>
    /// <param name="response">Response produced by the decision router.</param>
    /// <returns>The owning team and urgency with confidence.</returns>
    public static SupportTriageSchema MapResponse(DecisionResponse response)
    {
        var department = response.GetRequiredAnswer<ChoiceAnswer>("department");
        var urgency = response.GetRequiredAnswer<ScoreAnswer>("urgency");
        var urgencyLabel = urgency.Score >= 0 &&
            urgency.Score < urgency.Legend.Count &&
            urgency.Score == Math.Truncate(urgency.Score)
            ? urgency.Legend[(int)urgency.Score]
            : urgency.Score.ToString("0");
        return new(department.Choice, department.Confidence, urgencyLabel, urgency.Score, urgency.Confidence);
    }
}

using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;

namespace Themis.TestSupport;

/// <summary>Creates consistent decision requests for cross-runtime RLCD integration tests.</summary>
public static class RlcdIntegrationRequests
{
    /// <summary>Creates the typed-decision fixture shared by the CPU and Windows ML tests.</summary>
    /// <returns>A request containing choice, score, and noul questions.</returns>
    public static DecisionRequest CreateTypedDecisionRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { customer = "Mina", issue = "billing update" }),
            "Choose a clear, customer-friendly way to deliver this billing update.",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which contact channel should we use?",
                    JsonSerializer.SerializeToElement(new
                    {
                        email = "email",
                        phone_call = "phone call"
                    })),
                ["score"] = new(
                    QuestionType.Score,
                    "How confident are we that the update resolves the customer's issue?",
                    JsonSerializer.SerializeToElement(new[]
                    {
                        "not confident",
                        "very confident"
                    })),
                ["noul"] = new(
                    QuestionType.Noul,
                    "Has the customer requested a callback?",
                    default)
            });
}

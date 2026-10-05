using Rldc.Common;
using Rldc.Common.Requests;
using System.Text.Json;

namespace Rldc.TestSupport;

/// <summary>Creates consistent decision requests for cross-runtime Laya integration tests.</summary>
public static class LayaIntegrationRequests
{
    /// <summary>Creates the typed-decision fixture shared by the CPU and Windows ML tests.</summary>
    /// <returns>A request containing choice, score, and noul questions.</returns>
    public static DecisionRequest CreateTypedDecisionRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { text = "integration fixture" }),
            "What typed decisions should be made about this integration state?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonSerializer.SerializeToElement(new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonSerializer.SerializeToElement(new[] { "weak", "strong" })),
                ["noul"] = new(
                    QuestionType.Noul,
                    "Does the statement hold?",
                    default)
            });
}

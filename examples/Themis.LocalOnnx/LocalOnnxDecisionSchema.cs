using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Common.Responses;
using Themis.Core;

namespace Themis.LocalOnnx;

/// <summary>Defines the typed decision requested from the local ONNX bundle.</summary>
public sealed class LocalOnnxDecisionSchema : IDecisionSchema<LocalOnnxDecisionSchema, LocalDecisionState>
{
    /// <summary>Gets the central decision question.</summary>
    public static string CentralQuestion =>
        "Choose the right support response and determine whether follow-up is required.";

    /// <summary>Gets the fixed Choice, Score, and Noul questions.</summary>
    public static IReadOnlyDictionary<string, QuestionDefinition> Questions { get; } =
        new Dictionary<string, QuestionDefinition>
        {
            ["channel"] = QuestionDefinition.FromCriteria(
                QuestionType.Choice,
                "Choose the most appropriate response channel.",
                new Dictionary<string, string>
                {
                    ["email"] = "send an asynchronous written update",
                    ["phone"] = "call the customer to discuss the issue",
                    ["self_service"] = "provide a documented self-service action"
                }),
            ["priority"] = QuestionDefinition.FromCriteria(
                QuestionType.Score,
                "Rate the response priority from lowest to highest.",
                new[] { "routine", "soon", "urgent", "critical" }),
            ["callback"] = new(
                QuestionType.Noul,
                "Should the customer receive a callback?")
        };

    /// <summary>Maps typed provider answers into the sample result.</summary>
    /// <param name="response">Response returned by the configured provider.</param>
    /// <returns>The mapped local decision.</returns>
    public static LocalOnnxDecisionSchema MapResponse(DecisionResponse response)
    {
        var channel = response.GetRequiredAnswer<ChoiceAnswer>("channel");
        var priority = response.GetRequiredAnswer<ScoreAnswer>("priority");
        var callback = response.GetRequiredAnswer<NoulAnswer>("callback");
        var priorityIndex = (int)Math.Truncate(priority.Score);
        if (priorityIndex < 0 || priorityIndex >= priority.Legend.Count)
        {
            throw new ThemisMappingException(
                $"The model returned score index {priority.Score}; no matching priority label exists.");
        }

        return new LocalOnnxDecisionSchema
        {
            Result = new(
                channel.Choice,
                channel.Confidence,
                priority.Legend[priorityIndex],
                priority.Score,
                priority.Confidence,
                callback.Noul >= 0.5,
                callback.Probability,
                callback.Confidence)
        };
    }

    /// <summary>Gets the application-owned result mapped from typed answers.</summary>
    public required LocalOnnxResult Result { get; init; }
}

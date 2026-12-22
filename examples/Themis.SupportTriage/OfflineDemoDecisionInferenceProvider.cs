using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.SupportTriage;

/// <summary>Provides deterministic, offline illustrative answers for the support-triage demo mode.</summary>
public sealed class OfflineDemoDecisionInferenceProvider : IDecisionInferenceProvider
{
    private static readonly string[] UrgencyLegend = ["routine", "soon", "urgent", "critical"];

    /// <inheritdoc />
    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();

        var text = ExtractMessage(request.State).ToLowerInvariant();
        var (department, urgencyIndex) = Classify(text);

        var departmentProbabilities = BuildDistribution(
            department,
            ["billing", "account_support", "technical_support", "security", "fulfillment"],
            0.88);
        var urgencyProbabilities = BuildDistribution(
            UrgencyLegend[urgencyIndex],
            UrgencyLegend,
            0.82);
        var expectedScore = UrgencyLegend
            .Select((label, index) => index * urgencyProbabilities[label])
            .Sum();

        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal)
        {
            ["department"] = new ChoiceAnswer(department, departmentProbabilities, 0.88),
            ["urgency"] = new ScoreAnswer(
                urgencyIndex,
                Math.Round(expectedScore, 4),
                urgencyProbabilities,
                UrgencyLegend,
                0.82)
        };

        return Task.FromResult(new DecisionResponse(answers, model, new(0, answers.Count)));
    }

    private static string ExtractMessage(JsonElement state) =>
        state.ValueKind is JsonValueKind.Object &&
        state.TryGetProperty("message", out var messageElement) &&
        messageElement.ValueKind is JsonValueKind.String
            ? messageElement.GetString() ?? string.Empty
            : state.GetRawText();

    private static (string Department, int UrgencyIndex) Classify(string text)
    {
        if (ContainsAny(text, "token", "password", "credential", "unauthorized", "breach", "security", "leak"))
            return ("security", 3);
        if (ContainsAny(text, "outage", "unavailable", "down", "503", "502", "crash", "checkout"))
            return ("technical_support", 3);
        if (ContainsAny(text, "charged", "invoice", "refund", "billing", "subscription", "payment"))
            return ("billing", 2);
        if (ContainsAny(text, "parcel", "shipping", "delivery", "carrier", "warehouse", "tracking"))
            return ("fulfillment", 1);
        if (ContainsAny(text, "sign in", "login", "locked", "invite", "role", "workspace"))
            return ("account_support", 2);
        return ("technical_support", 1);
    }

    private static bool ContainsAny(string text, params string[] keywords) =>
        keywords.Any(keyword => text.Contains(keyword, StringComparison.Ordinal));

    private static Dictionary<string, double> BuildDistribution(
        string winner,
        IReadOnlyList<string> labels,
        double winnerConfidence)
    {
        var remaining = Math.Round((1 - winnerConfidence) / (labels.Count - 1), 6);
        var probabilities = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var label in labels)
            probabilities[label] = string.Equals(label, winner, StringComparison.Ordinal) ? winnerConfidence : remaining;

        var drift = Math.Round(1 - probabilities.Values.Sum(), 6);
        if (drift != 0)
        {
            var firstOther = labels.First(label => !string.Equals(label, winner, StringComparison.Ordinal));
            probabilities[firstOther] = Math.Round(probabilities[firstOther] + drift, 6);
        }

        return probabilities;
    }
}

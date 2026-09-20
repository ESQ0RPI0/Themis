using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;

namespace Rldc.Core;

/// <summary>Produces repeatable decision answers without an external model.</summary>
public sealed class DeterministicDecisionInferenceProvider : IDecisionInferenceProvider
{
    /// <summary>Infers deterministic answers for each question.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Model identifier recorded in the response.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>A deterministic decision response.</returns>
    public Task<DecisionResponse> InferAsync(DecisionRequest request, string model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();
        var state = request.State.ValueKind == JsonValueKind.String
            ? request.State.GetString() ?? string.Empty
            : request.State.ToString();
        var answers = new Dictionary<string, DecisionAnswer>(StringComparer.Ordinal);
        foreach (var (id, question) in request.Questions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var seed = StableSeed(state, id, question.Instructions);
            answers[id] = question.Type switch
            {
                QuestionType.Choice => CreateChoice(seed, question),
                QuestionType.Score => CreateScore(seed, question),
                QuestionType.Noul => CreateNoul(seed),
                _ => throw new ArgumentOutOfRangeException(nameof(question.Type))
            };
        }
        return Task.FromResult(new DecisionResponse(answers, model, new(state.Length, request.Questions.Count)));
    }

    private static ChoiceAnswer CreateChoice(int seed, QuestionDefinition question)
    {
        var labels = ExtractLabels(question.Criteria);
        if (labels.Count == 0)
            labels = ["yes", "no"];
        var selected = Math.Abs(seed) % labels.Count;
        var probabilities = labels
        .Select((label, index) => new
        {
            label,
            probability = index == selected
                ? 0.7
                : 0.3 / Math.Max(1, labels.Count - 1)
        })
        .ToDictionary(x => x.label, x => x.probability, StringComparer.Ordinal);
        return new ChoiceAnswer(labels[selected], probabilities, probabilities[labels[selected]]);
    }

    private static ScoreAnswer CreateScore(int seed, QuestionDefinition question)
    {
        var legend = ExtractLabels(question.Criteria);
        if (legend.Count == 0)
            legend = ["low", "medium", "high"];
        var index = Math.Abs(seed) % legend.Count;
        var probabilities = legend
            .Select((label, current) => new
            {
                label,
                probability = current == index
                    ? 0.7
                    : 0.3 / Math.Max(1, legend.Count - 1)
            })
            .ToDictionary(x => x.label, x => x.probability, StringComparer.Ordinal);
        var expected = probabilities.Select((item, current) => item.Value * current).Sum();
        return new ScoreAnswer(
            index,
            expected,
            probabilities,
            legend,
            probabilities[legend[index]]);
    }

    private static NoulAnswer CreateNoul(int seed)
    {
        var probability = (Math.Abs(seed) % 1000) / 1000d;
        return new NoulAnswer(probability, probability, Math.Max(probability, 1 - probability));
    }

    private static IReadOnlyList<string> ExtractLabels(JsonElement criteria)
    {
        return criteria.ValueKind switch
        {
            JsonValueKind.Object => criteria.EnumerateObject().Select(x => x.Name).ToArray(),
            JsonValueKind.Array => criteria.EnumerateArray().Select(x => x.GetString() ?? x.ToString()).ToArray(),
            _ => []
        };
    }

    private static int StableSeed(string state, string id, string instructions)
    {
        var bytes = SHA256.HashData(
            Encoding.UTF8.GetBytes($"{state}\u001f{id}\u001f{instructions}"));
        return BitConverter.ToInt32(bytes, 0);
    }
}

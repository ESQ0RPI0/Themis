using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Tests.Models;

internal sealed class TestDeterministicProvider : IInferenceProvider, IDecisionInferenceProvider
{
    public Task<InferenceResponse> CompleteAsync(
        InferenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        ContractValidator.Validate(request.Options);
        var prompt = request.Messages.LastOrDefault()?.Content ?? string.Empty;
        var text = $"[{request.Model}] {prompt}".Trim();
        return Task.FromResult(new InferenceResponse(text, request.Model, 1, new(prompt.Length, text.Length)));
    }

    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();

        var state = request.State.ValueKind == JsonValueKind.String
            ? request.State.GetString() ?? string.Empty
            : request.State.ToString();
        var answers = request.Questions.ToDictionary(
            pair => pair.Key,
            pair => CreateAnswer(pair.Key, pair.Value, state),
            StringComparer.Ordinal);
        return Task.FromResult(new DecisionResponse(answers, model, new(state.Length, answers.Count)));
    }

    private static DecisionAnswer CreateAnswer(string id, QuestionDefinition question, string state)
    {
        var seed = BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes($"{state}\u001f{id}")), 0);
        var labels = question.Criteria.ValueKind switch
        {
            JsonValueKind.Object => question.Criteria.EnumerateObject().Select(item => item.Name).ToArray(),
            JsonValueKind.Array => question.Criteria.EnumerateArray().Select(item => item.ToString()).ToArray(),
            _ => []
        };

        return question.Type switch
        {
            QuestionType.Choice => new ChoiceAnswer(
                labels.ElementAtOrDefault(Math.Abs(seed) % Math.Max(labels.Length, 1)) ?? "yes",
                new Dictionary<string, double>(StringComparer.Ordinal),
                1),
            QuestionType.Score => new ScoreAnswer(
                Math.Abs(seed) % Math.Max(labels.Length, 3),
                1,
                new Dictionary<string, double>(StringComparer.Ordinal),
                labels.Length == 0 ? ["very weak", "weak", "moderate", "strong", "very strong"] : labels,
                1),
            QuestionType.Noul => new NoulAnswer(1, 1, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(question.Type))
        };
    }
}

using System.Collections.Concurrent;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;

namespace Rldc.Tests.Models;

internal sealed class RecordingDecisionInferenceProvider(
    Func<DecisionRequest, int, DecisionAnswer> answerFactory) : IDecisionInferenceProvider
{
    private readonly ConcurrentQueue<DecisionRequest> _requests = new();
    private int _requestCount;

    public IReadOnlyList<DecisionRequest> Requests => _requests.ToArray();

    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();
        _requests.Enqueue(request);
        var requestIndex = Interlocked.Increment(ref _requestCount) - 1;
        var answers = request.Questions.Keys.ToDictionary(
            static key => key,
            key => answerFactory(request, requestIndex),
            StringComparer.Ordinal);
        return Task.FromResult(new DecisionResponse(answers, model, new(0, answers.Count)));
    }
}

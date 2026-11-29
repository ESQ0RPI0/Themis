using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using System.Diagnostics;

namespace Themis.Core;

/// <summary>Escalates successful but low-confidence answers through a separately configured provider.</summary>
internal sealed class ConfidenceEscalatingDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private readonly IDecisionInferenceProvider _primary;
    private readonly IDecisionInferenceProvider _escalation;
    private readonly ConfidenceEscalationOptions _options;
    private readonly SemaphoreSlim _concurrency;
    private readonly object _rateLock = new();
    private readonly Queue<DateTimeOffset> _recentEscalations = new();

    /// <summary>Creates a bounded two-provider confidence escalation policy.</summary>
    /// <param name="primary">Provider used for the initial decision.</param>
    /// <param name="escalation">Provider used only when configured thresholds are missed.</param>
    /// <param name="options">Measured per-question thresholds and resource bounds.</param>
    public ConfidenceEscalatingDecisionInferenceProvider(
        IDecisionInferenceProvider primary,
        IDecisionInferenceProvider escalation,
        ConfidenceEscalationOptions options)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(escalation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _primary = primary;
        _escalation = escalation;
        _options = options with
        {
            QuestionThresholds = options.QuestionThresholds.ToDictionary(
                static pair => pair.Key,
                static pair => pair.Value,
                StringComparer.Ordinal)
        };
        _concurrency = new(options.MaximumConcurrency, options.MaximumConcurrency);
    }

    /// <summary>Runs the primary provider and escalates only successful low-confidence answers.</summary>
    /// <param name="request">Original request forwarded unchanged to either provider.</param>
    /// <param name="model">Model identifier for the primary provider.</param>
    /// <param name="cancellationToken">Token used to cancel either provider call.</param>
    /// <returns>The initial response or the escalation response.</returns>
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        request.ValidateEnvelope();
        var response = await _primary.InferAsync(request, model, cancellationToken).ConfigureAwait(false);
        if (_options.MaximumHops == 1 || !NeedsEscalation(request, response))
            return response;

        using var activity = DecisionInferenceDiagnostics.ActivitySource.StartActivity("decision.escalation");
        activity?.SetTag("escalation.hops", 2);
        await _concurrency.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ReserveRateSlot();
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_options.EscalationTimeout is { } timeout)
                timeoutSource.CancelAfter(timeout);
            var escalatedResponse = await _escalation.InferAsync(
                request,
                _options.EscalationModel,
                timeoutSource.Token).ConfigureAwait(false);
            activity?.SetTag("outcome", "escalated");
            return escalatedResponse;
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag("outcome", "canceled");
            activity?.SetStatus(ActivityStatusCode.Error, "canceled");
            throw;
        }
        catch (Exception)
        {
            activity?.SetTag("outcome", "failure");
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
        finally
        {
            _concurrency.Release();
        }
    }

    /// <summary>Disposes the policy's concurrency gate.</summary>
    public void Dispose() => _concurrency.Dispose();

    private bool NeedsEscalation(DecisionRequest request, DecisionResponse response)
    {
        foreach (var (questionId, threshold) in _options.QuestionThresholds)
        {
            if (!request.Questions.ContainsKey(questionId))
                continue;
            if (!response.Answers.TryGetValue(questionId, out var answer))
                throw new InvalidDataException(
                    $"The primary decision provider omitted requested answer '{questionId}'.");
            var confidence = answer switch
            {
                ChoiceAnswer choice => choice.Confidence,
                ScoreAnswer score => score.Confidence,
                NoulAnswer noul => noul.Confidence,
                _ => double.NaN
            };
            if (!double.IsFinite(confidence) || confidence is < 0 or > 1)
                throw new InvalidDataException(
                    $"The primary decision provider returned invalid confidence for question '{questionId}'.");
            if (confidence < threshold)
                return true;
        }

        return false;
    }

    private void ReserveRateSlot()
    {
        if (_options.MaximumEscalationsPerMinute is not { } maximum)
            return;

        var now = DateTimeOffset.UtcNow;
        lock (_rateLock)
        {
            while (_recentEscalations.TryPeek(out var timestamp) && now - timestamp >= TimeSpan.FromMinutes(1))
                _recentEscalations.Dequeue();
            if (_recentEscalations.Count >= maximum)
                throw new ThemisException("The configured escalation rate limit has been reached.");
            _recentEscalations.Enqueue(now);
        }
    }
}

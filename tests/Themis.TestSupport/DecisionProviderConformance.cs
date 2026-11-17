using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.TestSupport;

/// <summary>Reusable offline assertions for decision-inference provider implementations.</summary>
public static class DecisionProviderConformance
{
    /// <summary>Invokes a provider and verifies response shape, probabilities, usage, and routing metadata.</summary>
    /// <param name="provider">Provider under test.</param>
    /// <param name="request">Representative request contract.</param>
    /// <param name="model">Model identifier passed to inference.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The validated provider response.</returns>
    public static async Task<DecisionResponse> InferAndValidateAsync(
        IDecisionInferenceProvider provider,
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var response = await provider.InferAsync(request, model, cancellationToken).ConfigureAwait(false);
        ValidateResponse(request, response);
        return response;
    }

    /// <summary>Validates one provider response against its request.</summary>
    /// <param name="request">Request contract supplied to the provider.</param>
    /// <param name="response">Response produced by the provider.</param>
    public static void ValidateResponse(DecisionRequest request, DecisionResponse response)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);
        if (response.Answers.Count != request.Questions.Count ||
            request.Questions.Keys.Any(questionId => !response.Answers.ContainsKey(questionId)))
            throw new InvalidDataException("Provider answers must correspond exactly to the requested questions.");

        foreach (var (questionId, definition) in request.Questions)
        {
            var answer = response.Answers[questionId];
            var validType = definition.Type switch
            {
                QuestionType.Choice => answer is ChoiceAnswer,
                QuestionType.Score => answer is ScoreAnswer,
                QuestionType.Noul => answer is NoulAnswer,
                _ => false
            };
            if (!validType)
                throw new InvalidDataException($"Provider answer kind does not match question '{questionId}'.");

            ValidateAnswer(answer, questionId);
        }

        if (response.Usage.InputTokens < 0 ||
            response.Usage.Questions < 0 ||
            !double.IsFinite(response.Usage.LatencyMilliseconds) ||
            response.Usage.LatencyMilliseconds < 0 ||
            response.Usage.OutputTokens is < 0)
            throw new InvalidDataException("Provider usage values must be finite and non-negative.");
        if (response.Routing is { } routing &&
            (string.IsNullOrWhiteSpace(routing.Model) ||
             !string.Equals(routing.Model, response.Model, StringComparison.Ordinal)))
            throw new InvalidDataException("Provider routing metadata must identify the response model.");
    }

    /// <summary>Checks that a provider honors a pre-canceled inference token.</summary>
    /// <param name="inference">Provider call receiving the cancellation token.</param>
    /// <returns>A task that completes when cancellation behavior is verified.</returns>
    public static async Task AssertCancellationAsync(
        Func<CancellationToken, Task<DecisionResponse>> inference)
    {
        ArgumentNullException.ThrowIfNull(inference);
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync().ConfigureAwait(false);
        try
        {
            _ = await inference(cancellationSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        throw new InvalidDataException("Provider did not preserve the canceled inference operation.");
    }

    /// <summary>Checks that a provider propagates a specific exception instance unchanged.</summary>
    /// <param name="inference">Provider call expected to throw.</param>
    /// <param name="expectedException">The exception instance that must be propagated.</param>
    /// <returns>A task that completes when exception preservation is verified.</returns>
    public static async Task AssertExceptionPreservedAsync(
        Func<Task<DecisionResponse>> inference,
        Exception expectedException)
    {
        ArgumentNullException.ThrowIfNull(inference);
        ArgumentNullException.ThrowIfNull(expectedException);
        try
        {
            _ = await inference().ConfigureAwait(false);
        }
        catch (Exception exception) when (ReferenceEquals(exception, expectedException))
        {
            return;
        }
        catch (Exception exception)
        {
            throw new InvalidDataException("Provider replaced the originating exception.", exception);
        }

        throw new InvalidDataException("Provider did not propagate the expected exception.");
    }

    private static void ValidateAnswer(DecisionAnswer answer, string questionId)
    {
        switch (answer)
        {
            case ChoiceAnswer choice:
                ValidateConfidence(choice.Confidence, questionId);
                ValidateDistribution(choice.Probabilities, questionId);
                if (!choice.Probabilities.ContainsKey(choice.Choice))
                    throw new InvalidDataException($"Choice answer for '{questionId}' is absent from its probability distribution.");
                break;
            case ScoreAnswer score:
                ValidateConfidence(score.Confidence, questionId);
                ValidateDistribution(score.Probabilities, questionId);
                if (!double.IsFinite(score.Score) || !double.IsFinite(score.ExpectedScore))
                    throw new InvalidDataException($"Score answer for '{questionId}' must be finite.");
                break;
            case NoulAnswer noul:
                ValidateConfidence(noul.Confidence, questionId);
                ValidateProbability(noul.Probability, questionId);
                if (!double.IsFinite(noul.Noul))
                    throw new InvalidDataException($"Noul answer for '{questionId}' must be finite.");
                break;
        }
    }

    private static void ValidateDistribution(IReadOnlyDictionary<string, double> distribution, string questionId)
    {
        if (distribution.Count == 0)
            throw new InvalidDataException($"Probability distribution for '{questionId}' is empty.");
        foreach (var probability in distribution.Values)
            ValidateProbability(probability, questionId);
        if (Math.Abs(distribution.Values.Sum() - 1) > 1e-6)
            throw new InvalidDataException($"Probability distribution for '{questionId}' must sum to one.");
    }

    private static void ValidateConfidence(double confidence, string questionId) =>
        ValidateProbability(confidence, questionId);

    private static void ValidateProbability(double value, string questionId)
    {
        if (!double.IsFinite(value) || value is < 0 or > 1)
            throw new InvalidDataException($"Probability or confidence for '{questionId}' must be finite and between zero and one.");
    }
}

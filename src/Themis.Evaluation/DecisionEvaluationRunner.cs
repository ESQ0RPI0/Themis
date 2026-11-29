using System.Diagnostics;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Core.Interfaces;

namespace Themis.Evaluation;

/// <summary>Runs confirmed decision cases against one provider without network or storage side effects.</summary>
public sealed class DecisionEvaluationRunner
{
    /// <summary>Evaluates cases sequentially so ordering and measurements are reproducible.</summary>
    /// <param name="cases">Confirmed cases to replay.</param>
    /// <param name="provider">Provider explicitly selected by the caller.</param>
    /// <param name="model">Model identifier passed to the provider.</param>
    /// <param name="confidenceThreshold">Confidence below which an answer is counted for review.</param>
    /// <param name="cancellationToken">Token used to cancel evaluation.</param>
    /// <returns>Aggregated per-question and operational metrics.</returns>
    public async Task<DecisionEvaluationReport> EvaluateAsync(
        IReadOnlyList<DecisionEvaluationCase> cases,
        IDecisionInferenceProvider provider,
        string model,
        double confidenceThreshold = 0.5,
        CancellationToken cancellationToken = default) =>
        (await EvaluateWithQualityAsync(
                cases,
                provider,
                model,
                confidenceThreshold,
                cancellationToken)
            .ConfigureAwait(false)).Report;

    /// <summary>Evaluates confirmed cases and includes correctness-aware automation coverage.</summary>
    /// <param name="cases">Confirmed cases to replay.</param>
    /// <param name="provider">Provider explicitly selected by the caller.</param>
    /// <param name="model">Model identifier passed to the provider.</param>
    /// <param name="confidenceThreshold">Confidence required for automatic coverage.</param>
    /// <param name="cancellationToken">Token used to cancel evaluation.</param>
    /// <returns>The legacy report plus correctness-aware review and coverage metrics.</returns>
    public async Task<DecisionEvaluationQualityReport> EvaluateWithQualityAsync(
        IReadOnlyList<DecisionEvaluationCase> cases,
        IDecisionInferenceProvider provider,
        string model,
        double confidenceThreshold = 0.5,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cases);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (confidenceThreshold is < 0 or > 1 || double.IsNaN(confidenceThreshold))
            throw new ArgumentOutOfRangeException(nameof(confidenceThreshold));
        if (cases.Count == 0)
            throw new ArgumentException("At least one evaluation case is required.", nameof(cases));

        var metrics = new Dictionary<(string QuestionId, string AnswerKind), MetricAccumulator>();
        var latencies = new List<double>(cases.Count);
        var usage = new DecisionUsage(0, 0);
        var failureCount = 0;
        var reviewCount = 0;
        var correctnessAwareReviewCount = 0;
        var answerCount = cases.Sum(static evaluationCase => evaluationCase.ConfirmedAnswers.Count);
        var stopwatch = Stopwatch.StartNew();
        foreach (var evaluationCase in cases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            evaluationCase.Validate();
            var request = new DecisionRequest(
                evaluationCase.State,
                evaluationCase.CentralQuestion,
                evaluationCase.Questions,
                model,
                evaluationCase.Task,
                evaluationCase.Language,
                evaluationCase.Extras);
            var itemTimer = Stopwatch.StartNew();
            Themis.Common.Responses.DecisionResponse response;
            try
            {
                response = await provider.InferAsync(request, model, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (!IsFatal(exception))
            {
                itemTimer.Stop();
                latencies.Add(itemTimer.Elapsed.TotalMilliseconds);
                failureCount++;
                reviewCount += evaluationCase.ConfirmedAnswers.Count;
                correctnessAwareReviewCount += evaluationCase.ConfirmedAnswers.Count;
                foreach (var (questionId, expected) in evaluationCase.ConfirmedAnswers)
                {
                    var key = (questionId, GetAnswerKind(expected));
                    if (!metrics.TryGetValue(key, out var accumulator))
                        metrics.Add(key, accumulator = new());
                    accumulator.AddFailure(expected);
                }
                continue;
            }

            itemTimer.Stop();
            latencies.Add(itemTimer.Elapsed.TotalMilliseconds);
            usage = new(
                usage.InputTokens + response.Usage.InputTokens,
                usage.Questions + response.Usage.Questions,
                usage.LatencyMilliseconds + response.Usage.LatencyMilliseconds,
                usage.OutputTokens is null && response.Usage.OutputTokens is null
                    ? null
                    : (usage.OutputTokens ?? 0) + (response.Usage.OutputTokens ?? 0));
            var caseHasInvalidAnswer = false;
            foreach (var (questionId, expected) in evaluationCase.ConfirmedAnswers)
            {
                var key = (questionId, GetAnswerKind(expected));
                if (!metrics.TryGetValue(key, out var accumulator))
                    metrics.Add(key, accumulator = new());
                if (!response.Answers.TryGetValue(questionId, out var actual) ||
                    actual is null ||
                    GetAnswerKind(actual) != GetAnswerKind(expected) ||
                    !IsValidAnswer(actual))
                {
                    accumulator.AddFailure(
                        expected,
                        GetFailureLabel(expected, actual, response.Answers.ContainsKey(questionId)));
                    reviewCount++;
                    correctnessAwareReviewCount++;
                    caseHasInvalidAnswer = true;
                    continue;
                }

                var confidence = GetConfidence(actual);
                if (!double.IsFinite(confidence) || confidence is < 0 or > 1 || confidence < confidenceThreshold)
                {
                    reviewCount++;
                    correctnessAwareReviewCount++;
                }
                else if (!AnswersMatch(expected, actual))
                {
                    correctnessAwareReviewCount++;
                }
                accumulator.Add(expected, actual);
            }
            if (caseHasInvalidAnswer)
                failureCount++;
        }

        stopwatch.Stop();
        var questionMetrics = metrics
            .OrderBy(static pair => pair.Key.QuestionId, StringComparer.Ordinal)
            .ThenBy(static pair => pair.Key.AnswerKind, StringComparer.Ordinal)
            .Select(static pair => pair.Value.ToMetric(pair.Key.QuestionId, pair.Key.AnswerKind))
            .ToArray();
        var report = new DecisionEvaluationReport(
            provider.GetType().Name,
            model,
            cases.Count,
            failureCount,
            reviewCount,
            answerCount == 0 ? 0 : (double)(answerCount - reviewCount) / answerCount,
            Percentile(latencies, 0.50),
            Percentile(latencies, 0.95),
            stopwatch.Elapsed.TotalSeconds is > 0
                ? (cases.Count - failureCount) / stopwatch.Elapsed.TotalSeconds
                : 0,
            usage,
            questionMetrics);
        return new(
            report,
            correctnessAwareReviewCount,
            answerCount == 0
                ? 0
                : (double)(answerCount - correctnessAwareReviewCount) / answerCount);
    }

    /// <summary>Evaluates two providers against the same cases for a side-by-side comparison.</summary>
    /// <param name="cases">Confirmed cases to replay identically.</param>
    /// <param name="firstProvider">First explicitly selected provider.</param>
    /// <param name="firstModel">Model identifier for the first provider.</param>
    /// <param name="secondProvider">Second explicitly selected provider.</param>
    /// <param name="secondModel">Model identifier for the second provider.</param>
    /// <param name="confidenceThreshold">Confidence below which an answer is counted for review.</param>
    /// <param name="cancellationToken">Token used to cancel evaluation.</param>
    /// <returns>Reports in provider argument order.</returns>
    public async Task<IReadOnlyList<DecisionEvaluationReport>> CompareAsync(
        IReadOnlyList<DecisionEvaluationCase> cases,
        IDecisionInferenceProvider firstProvider,
        string firstModel,
        IDecisionInferenceProvider secondProvider,
        string secondModel,
        double confidenceThreshold = 0.5,
        CancellationToken cancellationToken = default) =>
        [
            await EvaluateAsync(cases, firstProvider, firstModel, confidenceThreshold, cancellationToken)
                .ConfigureAwait(false),
            await EvaluateAsync(cases, secondProvider, secondModel, confidenceThreshold, cancellationToken)
                .ConfigureAwait(false)
        ];

    private static double GetConfidence(DecisionAnswer answer) =>
        answer switch
        {
            ChoiceAnswer choice => choice.Confidence,
            ScoreAnswer score => score.Confidence,
            NoulAnswer noul => noul.Confidence,
            _ => 0
        };

    private static bool AnswersMatch(DecisionAnswer expected, DecisionAnswer actual) =>
        GetAnswerKind(expected) == GetAnswerKind(actual) &&
        GetAnswerLabel(expected) == GetAnswerLabel(actual);

    private static string GetAnswerLabel(DecisionAnswer answer) =>
        answer switch
        {
            ChoiceAnswer choice => choice.Choice,
            ScoreAnswer score when double.IsFinite(score.Score) &&
                                   score.Score >= 0 &&
                                   score.Score < score.Legend.Count &&
                                   score.Score == Math.Truncate(score.Score) =>
                score.Legend[(int)score.Score],
            ScoreAnswer score => score.Score.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            NoulAnswer noul => noul.Noul >= 0.5 ? "true" : "false",
            _ => answer.GetType().Name
        };

    private static bool IsValidAnswer(DecisionAnswer answer) =>
        answer switch
        {
            ChoiceAnswer choice =>
                !string.IsNullOrWhiteSpace(choice.Choice) &&
                IsValidProbability(choice.Confidence) &&
                choice.Probabilities is not null &&
                IsValidDistribution(choice.Probabilities) &&
                choice.Probabilities.ContainsKey(choice.Choice),
            ScoreAnswer score =>
                double.IsFinite(score.Score) &&
                score.Score >= 0 &&
                score.Legend is not null &&
                score.Score < score.Legend.Count &&
                score.Score == Math.Truncate(score.Score) &&
                double.IsFinite(score.ExpectedScore) &&
                IsValidProbability(score.Confidence) &&
                score.Probabilities is not null &&
                IsValidDistribution(score.Probabilities),
            NoulAnswer noul =>
                IsValidProbability(noul.Noul) &&
                IsValidProbability(noul.Probability) &&
                IsValidProbability(noul.Confidence),
            _ => false
        };

    private static string GetFailureLabel(
        DecisionAnswer expected,
        DecisionAnswer? actual,
        bool answerWasPresent) =>
        actual is null || !answerWasPresent
            ? "<missing>"
            : GetAnswerKind(expected) != GetAnswerKind(actual)
                ? $"<wrong-kind:{GetAnswerKind(actual)}>"
                : $"<invalid:{GetAnswerKind(actual)}>";

    private static bool IsValidDistribution(IReadOnlyDictionary<string, double> probabilities) =>
        probabilities.Count > 0 &&
        probabilities.Values.All(IsValidProbability) &&
        Math.Abs(probabilities.Values.Sum() - 1) <= 1e-6;

    private static bool IsValidProbability(double probability) =>
        double.IsFinite(probability) && probability is >= 0 and <= 1;

    private static double Percentile(IReadOnlyList<double> values, double percentile)
    {
        if (values.Count == 0)
            return 0;
        var ordered = values.Order().ToArray();
        var index = (int)Math.Ceiling(percentile * ordered.Length) - 1;
        return ordered[Math.Clamp(index, 0, ordered.Length - 1)];
    }

    private static bool IsFatal(Exception exception) =>
        exception is OutOfMemoryException or StackOverflowException or AccessViolationException or AppDomainUnloadedException;

    private static string GetAnswerKind(DecisionAnswer answer) =>
        answer switch
        {
            ChoiceAnswer => "choice",
            ScoreAnswer => "score",
            NoulAnswer => "noul",
            _ => answer.GetType().Name
        };

    private sealed class MetricAccumulator
    {
        private readonly Dictionary<string, int> _confusion = new(StringComparer.Ordinal);
        private int _correct;
        private int _count;
        private double _brierTotal;
        private int _probabilityCount;
        private int _reliabilityCount;
        private readonly int[] _reliabilityCounts = new int[10];
        private readonly double[] _reliabilityConfidences = new double[10];
        private readonly int[] _reliabilityCorrect = new int[10];

        public void AddFailure(DecisionAnswer expected, string actualLabel = "<missing>")
        {
            AddConfusion(GetLabel(expected), actualLabel);
            _count++;
        }

        public void Add(DecisionAnswer expected, DecisionAnswer actual)
        {
            var expectedLabel = GetLabel(expected);
            var actualLabel = GetLabel(actual);
            _count++;
            if (expectedLabel == actualLabel)
                _correct++;
            AddConfusion(expectedLabel, actualLabel);
            if (expected is ChoiceAnswer expectedChoice &&
                actual is ChoiceAnswer actualChoice &&
                IsValidDistribution(actualChoice.Probabilities))
            {
                var categories = actualChoice.Probabilities.Keys.Append(expectedChoice.Choice)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var brier = categories.Sum(category =>
                {
                    var probability = actualChoice.Probabilities.TryGetValue(category, out var value) ? value : 0;
                    var target = string.Equals(category, expectedChoice.Choice, StringComparison.Ordinal) ? 1 : 0;
                    return Math.Pow(probability - target, 2);
                });
                _brierTotal += brier;
                _probabilityCount++;
                AddReliability(actualChoice.Confidence, expectedLabel == actualLabel);
            }
            else if (expected is ScoreAnswer expectedScore &&
                     actual is ScoreAnswer actualScore &&
                     IsValidDistribution(actualScore.Probabilities) &&
                     expectedScore.Score >= 0 &&
                     expectedScore.Score < expectedScore.Legend.Count &&
                     expectedScore.Score == Math.Truncate(expectedScore.Score))
            {
                var expectedCategory = expectedScore.Legend[(int)expectedScore.Score];
                var categories = actualScore.Probabilities.Keys.Append(expectedCategory)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                _brierTotal += categories.Sum(category =>
                {
                    var probability = actualScore.Probabilities.TryGetValue(category, out var value) ? value : 0;
                    var target = string.Equals(category, expectedCategory, StringComparison.Ordinal) ? 1 : 0;
                    return Math.Pow(probability - target, 2);
                });
                _probabilityCount++;
                AddReliability(actualScore.Confidence, expectedLabel == actualLabel);
            }
            else if (expected is NoulAnswer expectedNoul &&
                     actual is NoulAnswer actualNoul)
            {
                if (expectedNoul.Noul is 0 or 1 && IsValidProbability(actualNoul.Probability))
                {
                    _brierTotal += Math.Pow(actualNoul.Probability - expectedNoul.Noul, 2);
                    _probabilityCount++;
                }
                AddReliability(
                    actualNoul.Confidence,
                    (actualNoul.Probability >= 0.5) == (expectedNoul.Noul >= 0.5));
            }
        }

        public DecisionEvaluationMetric ToMetric(string questionId, string answerKind) =>
            new(
                questionId,
                answerKind,
                _count,
                _correct,
                _count == 0 ? 0 : (double)_correct / _count,
                _probabilityCount == 0 ? null : _brierTotal / _probabilityCount,
                _reliabilityCount == 0 ? null : CalculateEce(),
                new Dictionary<string, int>(_confusion, StringComparer.Ordinal));

        private double CalculateEce()
        {
            var ece = 0d;
            for (var index = 0; index < _reliabilityCounts.Length; index++)
            {
                var count = _reliabilityCounts[index];
                if (count == 0)
                    continue;
                var averageConfidence = _reliabilityConfidences[index] / count;
                var accuracy = (double)_reliabilityCorrect[index] / count;
                ece += (double)count / _reliabilityCount * Math.Abs(averageConfidence - accuracy);
            }

            return ece;
        }

        private void AddReliability(double confidence, bool correct)
        {
            if (!IsValidProbability(confidence))
                return;
            var bin = Math.Clamp((int)(confidence * 10), 0, 9);
            _reliabilityCounts[bin]++;
            _reliabilityConfidences[bin] += confidence;
            _reliabilityCorrect[bin] += correct ? 1 : 0;
            _reliabilityCount++;
        }

        private void AddConfusion(string expected, string actual)
        {
            var key = $"{expected} => {actual}";
            _confusion[key] = _confusion.TryGetValue(key, out var count) ? count + 1 : 1;
        }

        private static string GetLabel(DecisionAnswer answer) =>
            GetAnswerLabel(answer);

    }
}

using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Evaluation;
using Themis.Verdict.Tool;

namespace Themis.Tests;

/// <summary>Verifies the checked-in synthetic evaluation corpus end to end.</summary>
[TestClass]
public sealed class SyntheticEvaluationCorpusTests
{
    /// <summary>Loads and evaluates all 100 synthetic cases with a deterministic provider.</summary>
    [TestMethod]
    public async Task EvaluateWithQualityAsync_WhenSyntheticCorpusIsLoaded_ProcessesAllOneHundredCases()
    {
        // Arrange
        var cases = await LoadSyntheticCorpusAsync();
        var caseIds = cases
            .Select(static evaluationCase => evaluationCase.State.GetProperty("caseId").GetString())
            .ToArray();
        var answersByKind = cases
            .SelectMany(static evaluationCase => evaluationCase.ConfirmedAnswers.Values)
            .GroupBy(GetAnswerKind)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal);
        var expectedAnswers = BuildExpectedAnswersLookup(cases);
        var provider = new SyntheticCorpusReplayProvider((caseId, _) => expectedAnswers[caseId]);

        // Act
        var qualityReport = await new DecisionEvaluationRunner().EvaluateWithQualityAsync(
            cases,
            provider,
            "synthetic-deterministic-provider",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual(100, cases.Count);
        Assert.AreEqual(100, caseIds.Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(40, answersByKind["choice"]);
        Assert.AreEqual(30, answersByKind["score"]);
        Assert.AreEqual(30, answersByKind["noul"]);
        Assert.AreEqual(100, qualityReport.Report.CaseCount);
        Assert.AreEqual(0, qualityReport.Report.FailureCount);
        Assert.AreEqual(100, qualityReport.Report.Questions.Sum(static metric => metric.Count));
        Assert.AreEqual(100, qualityReport.Report.Questions.Sum(static metric => metric.Correct));
        Assert.AreEqual(1, qualityReport.CorrectnessAwareCoverage);
    }

    /// <summary>Verifies coverage separation and Verdict quality gates when a provider has mixed errors on the 100-case corpus.</summary>
    [TestMethod]
    public async Task EvaluateWithQualityAsync_WhenCorpusHasConfidentErrorsAndFailures_SeparatesCoverageAndTriggersGates()
    {
        // Arrange
        var cases = await LoadSyntheticCorpusAsync();
        var expectedAnswers = BuildExpectedAnswersLookup(cases);
        var provider = new SyntheticCorpusReplayProvider((caseId, _) =>
        {
            if (caseId is "SUP-001" or "INC-001")
                throw new InvalidOperationException("Simulated transient provider error.");

            var confirmed = expectedAnswers[caseId];
            if (caseId is "SUP-002" or "SUP-003")
                return CreateConfidentWrongChoice(confirmed);

            return confirmed;
        });

        // Act
        var qualityReport = await new DecisionEvaluationRunner().EvaluateWithQualityAsync(
            cases,
            provider,
            "synthetic-mixed-provider",
            confidenceThreshold: 0.75,
            cancellationToken: CancellationToken.None);
        var gateFailures = EvaluateDecisionCommand.EvaluateQualityGates(
            qualityReport,
            minAccuracy: 0.95,
            minCoverage: 0.75,
            maxFailures: 1);

        // Assert
        Assert.AreEqual(100, qualityReport.Report.CaseCount);
        Assert.AreEqual(2, qualityReport.Report.FailureCount);
        Assert.IsTrue(qualityReport.CorrectnessAwareCoverage < qualityReport.Report.Coverage);
        Assert.AreEqual(2, qualityReport.CorrectnessAwareReviewCount - qualityReport.Report.ReviewCount);
        Assert.IsTrue(gateFailures.Any(static failure => failure.Contains("--max-failures", StringComparison.Ordinal)));
        Assert.IsTrue(gateFailures.Any(static failure => failure.Contains("--min-coverage", StringComparison.Ordinal)));
        Assert.IsTrue(gateFailures.Any(static failure => failure.Contains("--min-accuracy", StringComparison.Ordinal)));
    }

    private static async Task<List<DecisionEvaluationCase>> LoadSyntheticCorpusAsync()
    {
        var corpusPath = Path.Combine(AppContext.BaseDirectory, "evaluation.synthetic.jsonl");
        using var reader = File.OpenText(corpusPath);
        var cases = new List<DecisionEvaluationCase>();
        await foreach (var evaluationCase in DecisionEvaluationJsonl.ReadAsync(reader, CancellationToken.None))
            cases.Add(evaluationCase);
        return cases;
    }

    private static Dictionary<string, IReadOnlyDictionary<string, DecisionAnswer>> BuildExpectedAnswersLookup(
        IReadOnlyList<DecisionEvaluationCase> cases) =>
        cases.ToDictionary(
            static evaluationCase => evaluationCase.State.GetProperty("caseId").GetString()
                ?? throw new InvalidDataException("A synthetic case is missing its case ID."),
            static evaluationCase => evaluationCase.ConfirmedAnswers,
            StringComparer.Ordinal);

    private static IReadOnlyDictionary<string, DecisionAnswer> CreateConfidentWrongChoice(
        IReadOnlyDictionary<string, DecisionAnswer> confirmed)
    {
        var expected = (ChoiceAnswer)confirmed["route"];
        var wrongLabel = expected.Probabilities.Keys.First(
            label => !string.Equals(label, expected.Choice, StringComparison.Ordinal));
        var probabilities = expected.Probabilities.Keys.ToDictionary(
            static key => key,
            key => string.Equals(key, wrongLabel, StringComparison.Ordinal) ? 0.96 : 0.01,
            StringComparer.Ordinal);
        return new Dictionary<string, DecisionAnswer>
        {
            ["route"] = new ChoiceAnswer(wrongLabel, probabilities, 0.96)
        };
    }

    private static string GetAnswerKind(DecisionAnswer answer) =>
        answer switch
        {
            ChoiceAnswer => "choice",
            ScoreAnswer => "score",
            NoulAnswer => "noul",
            _ => answer.GetType().Name
        };

    private sealed class SyntheticCorpusReplayProvider(
        Func<string, DecisionRequest, IReadOnlyDictionary<string, DecisionAnswer>> resolveAnswers)
        : IDecisionInferenceProvider
    {
        public Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!request.State.TryGetProperty("caseId", out var caseIdElement) ||
                caseIdElement.ValueKind is not JsonValueKind.String ||
                caseIdElement.GetString() is not { } caseId)
                throw new InvalidDataException("The synthetic evaluation request has no case ID.");

            var answers = resolveAnswers(caseId, request);
            return Task.FromResult(new DecisionResponse(answers, model, new(0, answers.Count)));
        }
    }
}

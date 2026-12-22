using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Evaluation;

namespace Themis.Tests;

[TestClass]
public sealed class DecisionEvaluationRunnerTests
{
    [TestMethod]
    public async Task EvaluateAsync_WhenProviderReturnsConfirmedChoice_ComputesAccuracyAndBrierScore()
    {
        // Arrange
        var evaluationCase = CreateCase(
            new ChoiceAnswer("yes", new Dictionary<string, double> { ["yes"] = 1 }, 1));
        var runner = new DecisionEvaluationRunner();
        var provider = new EvaluationTestProvider(new ChoiceAnswer(
            "no",
            new Dictionary<string, double> { ["yes"] = 0.25, ["no"] = 0.75 },
            0.75));

        // Act
        var report = await runner.EvaluateAsync(
            [evaluationCase],
            provider,
            "offline-model",
            confidenceThreshold: 0.8,
            CancellationToken.None);

        // Assert
        Assert.AreEqual(0, report.Questions[0].Correct);
        Assert.AreEqual(1.125, report.Questions[0].BrierScore);
        Assert.AreEqual(1, report.ReviewCount);
        Assert.AreEqual(0, report.Coverage);
        Assert.AreEqual(1, report.Questions[0].ConfusionCounts["yes => no"]);
        Assert.AreEqual(0.75, report.Questions[0].ExpectedCalibrationError);
    }

    [TestMethod]
    public async Task EvaluateWithQualityAsync_WhenConfidentAnswerIsWrong_ExcludesItFromAutomaticCoverage()
    {
        var evaluationCase = CreateCase(
            new ChoiceAnswer("yes", new Dictionary<string, double> { ["yes"] = 1 }, 1));
        var provider = new EvaluationTestProvider(new ChoiceAnswer(
            "no",
            new Dictionary<string, double> { ["yes"] = 0.05, ["no"] = 0.95 },
            0.95));

        var report = await new DecisionEvaluationRunner().EvaluateWithQualityAsync(
            [evaluationCase],
            provider,
            "offline-model",
            confidenceThreshold: 0.8,
            CancellationToken.None);

        Assert.AreEqual(1, report.Report.Coverage);
        Assert.AreEqual(0, report.Report.ReviewCount);
        Assert.AreEqual(1, report.CorrectnessAwareReviewCount);
        Assert.AreEqual(0, report.CorrectnessAwareCoverage);
    }

    [TestMethod]
    public async Task EvaluateAsync_WhenCaseHasRequestContext_ForwardsItToProvider()
    {
        // Arrange
        var evaluationCase = DecisionEvaluationCase.Create(
            new { ticket = "T-1" },
            "Route the ticket.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Choice, "Choose a route.")
            },
            new Dictionary<string, DecisionAnswer>
            {
                ["route"] = new ChoiceAnswer("billing", new Dictionary<string, double> { ["billing"] = 1 }, 1)
            },
            task: "support",
            language: "en",
            extras: new { tenant = "north" });
        var provider = new EvaluationTestProvider(new ChoiceAnswer(
            "billing",
            new Dictionary<string, double> { ["billing"] = 1 },
            1));

        // Act
        _ = await new DecisionEvaluationRunner().EvaluateAsync(
            [evaluationCase],
            provider,
            "offline-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual("support", provider.Request?.Task);
        Assert.AreEqual("en", provider.Request?.Language);
        Assert.AreEqual("north", provider.Request?.Extras?.GetProperty("tenant").GetString());
    }

    [TestMethod]
    public void DecisionEvaluationCaseCreate_WhenJsonDefaultsAreSelected_SerializesTypedStateWithThem()
    {
        // Arrange
        var questions = new Dictionary<string, QuestionDefinition>
        {
            ["route"] = new(QuestionType.Choice, "Choose a route.")
        };
        var answers = new Dictionary<string, DecisionAnswer>
        {
            ["route"] = new ChoiceAnswer("billing", new Dictionary<string, double> { ["billing"] = 1 }, 1)
        };

        // Act
        var evaluationCase = DecisionEvaluationCase.Create(
            new { Ticket = "T-1" },
            "Route the ticket.",
            questions,
            answers,
            jsonSerializerDefaults: System.Text.Json.JsonSerializerDefaults.General);

        // Assert
        Assert.AreEqual("T-1", evaluationCase.State.GetProperty("Ticket").GetString());
    }

    [TestMethod]
    public async Task EvaluateAsync_WhenAnswerKindDiffersFromExpected_CountsItAsFailure()
    {
        // Arrange
        var evaluationCase = DecisionEvaluationCase.Create(
            new { value = "case" },
            "Choose an outcome.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Noul, "Choose an outcome.")
            },
            new Dictionary<string, DecisionAnswer>
            {
                ["route"] = new NoulAnswer(1, 1, 1)
            });
        var provider = new EvaluationTestProvider(new ChoiceAnswer(
            "1",
            new Dictionary<string, double> { ["1"] = 1 },
            1));

        // Act
        var report = await new DecisionEvaluationRunner().EvaluateAsync(
            [evaluationCase],
            provider,
            "offline-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual(1, report.FailureCount);
        Assert.AreEqual(0, report.Questions[0].Correct);
        Assert.AreEqual(1, report.Questions[0].ConfusionCounts["true => <wrong-kind:choice>"]);
    }

    [TestMethod]
    public async Task EvaluateAsync_WhenChoiceProbabilitiesAreInvalid_CountsItAsFailure()
    {
        // Arrange
        var evaluationCase = CreateCase(
            new ChoiceAnswer("billing", new Dictionary<string, double> { ["billing"] = 1 }, 1));
        var provider = new EvaluationTestProvider(new ChoiceAnswer(
            "billing",
            new Dictionary<string, double> { ["billing"] = 0.6, ["support"] = 0.2 },
            0.6));

        // Act
        var report = await new DecisionEvaluationRunner().EvaluateAsync(
            [evaluationCase],
            provider,
            "offline-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual(1, report.FailureCount);
        Assert.AreEqual(1, report.ReviewCount);
        Assert.IsNull(report.Questions[0].BrierScore);
        Assert.AreEqual(1, report.Questions[0].ConfusionCounts["billing => <invalid:choice>"]);
    }

    [TestMethod]
    public async Task EvaluateAsync_WhenScoreLegendsDiffer_UsesLabelsForAccuracy()
    {
        // Arrange
        var evaluationCase = DecisionEvaluationCase.Create(
            new { value = "case" },
            "Select a severity.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Score, "Select a severity.")
            },
            new Dictionary<string, DecisionAnswer>
            {
                ["route"] = new ScoreAnswer(
                    1,
                    1,
                    new Dictionary<string, double> { ["low"] = 0, ["high"] = 1 },
                    ["low", "high"],
                    1)
            });
        var provider = new EvaluationTestProvider(new ScoreAnswer(
            1,
            1,
            new Dictionary<string, double> { ["urgent"] = 0, ["critical"] = 1 },
            ["urgent", "critical"],
            1));

        // Act
        var report = await new DecisionEvaluationRunner().EvaluateAsync(
            [evaluationCase],
            provider,
            "offline-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual(0, report.Questions[0].Correct);
        Assert.AreEqual(1, report.Questions[0].ConfusionCounts["high => critical"]);
    }

    [TestMethod]
    public async Task EvaluateAsync_WhenProviderFails_RecordsFailureWithoutExposingRequest()
    {
        // Arrange
        var runner = new DecisionEvaluationRunner();
        var provider = new EvaluationTestProvider(new InvalidOperationException("offline failure"));

        // Act
        var report = await runner.EvaluateAsync(
            [CreateCase(new ChoiceAnswer("yes", new Dictionary<string, double> { ["yes"] = 1 }, 1))],
            provider,
            "offline-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual(1, report.FailureCount);
        Assert.AreEqual(1, report.ReviewCount);
        Assert.AreEqual(1, report.Questions.Count);
        Assert.AreEqual(1, report.Questions[0].ConfusionCounts["yes => <missing>"]);
    }

    [TestMethod]
    public async Task EvaluateAsync_WhenScoreAnswerHasProbabilities_ComputesScoreBrierValue()
    {
        // Arrange
        var legend = new[] { "low", "high" };
        var evaluationCase = DecisionEvaluationCase.Create(
            new { value = "case" },
            "Select a score.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Score, "Select a score.")
            },
            new Dictionary<string, DecisionAnswer>
            {
                ["route"] = new ScoreAnswer(
                    1,
                    1,
                    new Dictionary<string, double> { ["low"] = 0, ["high"] = 1 },
                    legend,
                    1)
            });
        var provider = new EvaluationTestProvider(new ScoreAnswer(
            0,
            0.2,
            new Dictionary<string, double> { ["low"] = 0.8, ["high"] = 0.2 },
            legend,
            0.8));

        // Act
        var report = await new DecisionEvaluationRunner().EvaluateAsync(
            [evaluationCase],
            provider,
            "offline-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.IsTrue(report.Questions[0].BrierScore.HasValue);
        Assert.AreEqual(1.28, report.Questions[0].BrierScore.GetValueOrDefault(), 0.000001);
        Assert.AreEqual("score", report.Questions[0].AnswerKind);
    }

    [TestMethod]
    public async Task EvaluateAsync_WhenNoulAnswerIsBinary_ComputesBinaryBrierValue()
    {
        // Arrange
        var evaluationCase = DecisionEvaluationCase.Create(
            new { value = "case" },
            "Is this urgent?",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Noul, "Is this urgent?")
            },
            new Dictionary<string, DecisionAnswer>
            {
                ["route"] = new NoulAnswer(1, 1, 1)
            });
        var provider = new EvaluationTestProvider(new NoulAnswer(0.2, 0.4, 0.8));

        // Act
        var report = await new DecisionEvaluationRunner().EvaluateAsync(
            [evaluationCase],
            provider,
            "offline-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.IsTrue(report.Questions[0].BrierScore.HasValue);
        Assert.AreEqual(0.36, report.Questions[0].BrierScore.GetValueOrDefault(), 0.000001);
        Assert.AreEqual("noul", report.Questions[0].AnswerKind);
    }

    [TestMethod]
    public async Task CompareAsync_WhenTwoProvidersAreSupplied_ReturnsReportsInProviderOrder()
    {
        // Arrange
        var evaluationCase = CreateCase(
            new ChoiceAnswer("yes", new Dictionary<string, double> { ["yes"] = 1 }, 1));
        var firstProvider = new EvaluationTestProvider(new ChoiceAnswer(
            "yes",
            new Dictionary<string, double> { ["yes"] = 1 },
            1));
        var secondProvider = new EvaluationTestProvider(new ChoiceAnswer(
            "no",
            new Dictionary<string, double> { ["yes"] = 0, ["no"] = 1 },
            1));

        // Act
        var reports = await new DecisionEvaluationRunner().CompareAsync(
            [evaluationCase],
            firstProvider,
            "first-model",
            secondProvider,
            "second-model",
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual("first-model", reports[0].Model);
        Assert.AreEqual(1, reports[0].Questions[0].Correct);
        Assert.AreEqual("second-model", reports[1].Model);
        Assert.AreEqual(0, reports[1].Questions[0].Correct);
    }

    [TestMethod]
    public async Task DecisionEvaluationJsonl_ReadAsync_WhenCaseIsVersioned_DeserializesIt()
    {
        // Arrange
        const string line = """
            {"version":1,"state":{"ticket":"T-1"},"centralQuestion":"Route the ticket.","task":"support","lang":"en","extras":{"tenant":"north"},"questions":{"route":{"type":"choice","instructions":"Choose a route."}},"confirmedAnswers":{"route":{"type":"choice","choice":"billing","probabilities":{"billing":1},"confidence":1}}}
            """;

        // Act
        var cases = new List<DecisionEvaluationCase>();
        await foreach (var evaluationCase in DecisionEvaluationJsonl.ReadAsync(
            new StringReader(line),
            CancellationToken.None))
            cases.Add(evaluationCase);

        // Assert
        Assert.AreEqual(1, cases.Count);
        Assert.AreEqual("billing", ((ChoiceAnswer)cases[0].ConfirmedAnswers["route"]).Choice);
        Assert.AreEqual("support", cases[0].Task);
        Assert.AreEqual("en", cases[0].Language);
        Assert.AreEqual("north", cases[0].Extras?.GetProperty("tenant").GetString());
    }

    [TestMethod]
    public async Task DecisionEvaluationJsonl_ReadAsync_WhenDatasetHasMultipleAnswerKinds_ValidatesCases()
    {
        // Arrange
        const string dataset = """
            {"version":1,"state":{"ticket":"T-1"},"centralQuestion":"Route the ticket.","questions":{"department":{"type":"choice","instructions":"Choose a team.","criteria":{"billing":"payments","support":"technical"}}},"confirmedAnswers":{"department":{"type":"choice","choice":"billing","probabilities":{"billing":1},"confidence":1}}}
            {"version":1,"state":{"ticket":"T-2"},"centralQuestion":"Rate the incident.","questions":{"severity":{"type":"score","instructions":"Select severity.","criteria":["low","medium","high"]}},"confirmedAnswers":{"severity":{"type":"score","score":2,"expectedScore":1.8,"probabilities":{"low":0.1,"medium":0.1,"high":0.8},"legend":["low","medium","high"],"confidence":0.8}}}
            {"version":1,"state":{"ticket":"T-3"},"centralQuestion":"Escalate this issue?","questions":{"escalate":{"type":"noul","instructions":"Decide whether to escalate."}},"confirmedAnswers":{"escalate":{"type":"noul","noul":1,"probability":0.9,"confidence":0.9}}}
            """;

        // Act
        var cases = new List<DecisionEvaluationCase>();
        await foreach (var evaluationCase in DecisionEvaluationJsonl.ReadAsync(
            new StringReader(dataset),
            CancellationToken.None))
            cases.Add(evaluationCase);

        // Assert
        Assert.AreEqual(3, cases.Count);
        Assert.IsInstanceOfType<ChoiceAnswer>(cases[0].ConfirmedAnswers["department"]);
        Assert.IsInstanceOfType<ScoreAnswer>(cases[1].ConfirmedAnswers["severity"]);
        Assert.IsInstanceOfType<NoulAnswer>(cases[2].ConfirmedAnswers["escalate"]);
    }

    [TestMethod]
    public async Task EvaluateWithQualityAsync_WhenSingleCaseHasChoiceScoreAndNoul_AggregatesAllThreeQuestionMetrics()
    {
        // Arrange
        var legend = new[] { "low", "moderate", "high", "critical" };
        var evaluationCase = DecisionEvaluationCase.Create(
            new
            {
                incidentId = "INC-900",
                summary = "Checkout API returning 502 for 18 percent of requests across two regions.",
                affectedUsers = 1850
            },
            "How should this service incident be routed, rated, and escalated?",
            new Dictionary<string, QuestionDefinition>
            {
                ["owner"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Choose the owning engineering team.",
                    new Dictionary<string, string>
                    {
                        ["payments"] = "checkout and payment gateway",
                        ["identity"] = "sign-in and session tokens",
                        ["platform"] = "compute and networking",
                        ["support"] = "customer communications"
                    }),
                ["severity"] = QuestionDefinition.FromCriteria(
                    QuestionType.Score,
                    "Rate customer impact on a four-level scale.",
                    legend),
                ["pageOnCall"] = new(QuestionType.Noul, "Should the on-call commander be paged immediately?")
            },
            new Dictionary<string, DecisionAnswer>
            {
                ["owner"] = new ChoiceAnswer("payments", new Dictionary<string, double> { ["payments"] = 0.85, ["identity"] = 0.05, ["platform"] = 0.05, ["support"] = 0.05 }, 0.85),
                ["severity"] = new ScoreAnswer(3, 2.8, new Dictionary<string, double> { ["low"] = 0.02, ["moderate"] = 0.03, ["high"] = 0.15, ["critical"] = 0.80 }, legend, 0.80),
                ["pageOnCall"] = new NoulAnswer(1, 0.92, 0.92)
            },
            task: "incident-triage",
            language: "en");
        var provider = new MultiAnswerEvaluationTestProvider(new Dictionary<string, DecisionAnswer>
        {
            ["owner"] = new ChoiceAnswer("payments", new Dictionary<string, double> { ["payments"] = 0.90, ["identity"] = 0.03, ["platform"] = 0.05, ["support"] = 0.02 }, 0.90),
            ["severity"] = new ScoreAnswer(2, 2.1, new Dictionary<string, double> { ["low"] = 0.05, ["moderate"] = 0.10, ["high"] = 0.65, ["critical"] = 0.20 }, legend, 0.65),
            ["pageOnCall"] = new NoulAnswer(1, 0.88, 0.88)
        });

        // Act
        var qualityReport = await new DecisionEvaluationRunner().EvaluateWithQualityAsync(
            [evaluationCase],
            provider,
            "incident-model",
            confidenceThreshold: 0.75,
            CancellationToken.None);

        // Assert
        Assert.AreEqual(1, qualityReport.Report.CaseCount);
        Assert.AreEqual(0, qualityReport.Report.FailureCount);
        Assert.AreEqual(3, qualityReport.Report.Questions.Count);
        Assert.AreEqual(1, qualityReport.Report.ReviewCount);
        Assert.AreEqual(1, qualityReport.CorrectnessAwareReviewCount);
        Assert.AreEqual(2.0 / 3.0, qualityReport.CorrectnessAwareCoverage, 0.000001);
    }

    [TestMethod]
    public async Task EvaluateWithQualityAsync_WhenCancelled_PropagatesOperationCanceledException()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var evaluationCase = CreateCase(
            new ChoiceAnswer("billing", new Dictionary<string, double> { ["billing"] = 1 }, 1));
        var provider = new EvaluationTestProvider(new ChoiceAnswer(
            "billing",
            new Dictionary<string, double> { ["billing"] = 1 },
            1));

        // Act & Assert
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            new DecisionEvaluationRunner().EvaluateWithQualityAsync(
                [evaluationCase],
                provider,
                "offline-model",
                cancellationToken: cancellation.Token));
    }

    private sealed class MultiAnswerEvaluationTestProvider(
        IReadOnlyDictionary<string, DecisionAnswer> answers) : IDecisionInferenceProvider
    {
        public Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new DecisionResponse(answers, model, new(12, answers.Count)));
    }

    private static DecisionEvaluationCase CreateCase(DecisionAnswer expected) =>
        DecisionEvaluationCase.Create(
            new { ticket = "T-1" },
            "Route the ticket.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Choice, "Choose a route.")
            },
            new Dictionary<string, DecisionAnswer> { ["route"] = expected });

    private sealed class EvaluationTestProvider(object answerOrFailure) : IDecisionInferenceProvider
    {
        public DecisionRequest? Request { get; private set; }

        public Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default)
        {
            Request = request;
            if (answerOrFailure is Exception exception)
                throw exception;
            if (answerOrFailure is not DecisionAnswer answer)
                throw new InvalidOperationException("The evaluation test provider was not configured with a result.");
            DecisionResponse response = new(
                new Dictionary<string, DecisionAnswer> { ["route"] = answer },
                model,
                new(2, 1));
            return Task.FromResult(response);
        }
    }

}

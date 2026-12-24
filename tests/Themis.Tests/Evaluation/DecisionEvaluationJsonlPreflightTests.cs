using System.Text.Json;
using Themis.Evaluation;

namespace Themis.Tests.Evaluation;

[TestClass]
public sealed class DecisionEvaluationJsonlPreflightTests
{
    [TestMethod]
    public async Task PreflightAsync_WhenDatasetIsValid_AggregatesQuestionKindsAndClasses()
    {
        // Arrange
        const string dataset = """
            {"version":1,"state":{"ticket":"SECRET-STATE-A"},"centralQuestion":"Route the ticket.","questions":{"department":{"type":"choice","instructions":"Choose a team.","criteria":{"billing":"Payments","support":"Technical"}},"severity":{"type":"score","instructions":"Choose severity.","criteria":["low","high"]},"escalate":{"type":"noul","instructions":"Escalate?"}},"confirmedAnswers":{"department":{"type":"choice","choice":"SECRET-LABEL-A","probabilities":{"SECRET-LABEL-A":1},"confidence":1},"severity":{"type":"score","score":0,"expectedScore":0,"probabilities":{"low":1},"legend":["low","high"],"confidence":1},"escalate":{"type":"noul","noul":1,"probability":1,"confidence":1}}}
            {"version":1,"state":{"ticket":"SECRET-STATE-B"},"centralQuestion":"Route the ticket.","questions":{"department":{"type":"choice","instructions":"Choose a team.","criteria":{"billing":"Payments","support":"Technical"}}},"confirmedAnswers":{"department":{"type":"choice","choice":"SECRET-LABEL-B","probabilities":{"SECRET-LABEL-B":1},"confidence":1}}}
            """;

        // Act
        var report = await DecisionEvaluationJsonl.PreflightAsync(
            new StringReader(dataset),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(2, report.ValidCaseCount);
        Assert.AreEqual(0, report.InvalidCaseCount);
        Assert.AreEqual(2, report.QuestionKinds["choice"]);
        Assert.AreEqual(1, report.QuestionKinds["score"]);
        Assert.AreEqual(1, report.QuestionKinds["noul"]);
        Assert.AreEqual(
            2,
            report.Questions.Single(question => question.QuestionKinds.ContainsKey("choice"))
                .ClassFrequencies
                .Count);
    }

    [TestMethod]
    public async Task PreflightAsync_WhenRecordsAreInvalid_ContinuesAndReportsLineNumbers()
    {
        // Arrange
        const string validLine = """{"version":1,"state":{},"centralQuestion":"Decide.","questions":{"route":{"type":"noul","instructions":"Choose."}},"confirmedAnswers":{"route":{"type":"noul","noul":1,"probability":1,"confidence":1}}}""";
        const string invalidLine = """{"version":1,"state":{},"questions":{},"confirmedAnswers":{}}""";
        var dataset = string.Join(Environment.NewLine, validLine, invalidLine, validLine, "not-json SECRET-STATE");

        // Act
        var report = await DecisionEvaluationJsonl.PreflightAsync(
            new StringReader(dataset),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(4, report.TotalCaseCount);
        Assert.AreEqual(2, report.ValidCaseCount);
        Assert.AreEqual(2, report.InvalidCaseCount);
        CollectionAssert.AreEqual(new[] { 2, 4 }, report.Errors.Select(error => error.LineNumber).ToArray());
        Assert.AreEqual(1, report.MissingRequiredValues["centralQuestion"]);
    }

    [TestMethod]
    public async Task PreflightAsync_WhenConfirmedAnswerContentsAreInvalid_RejectsCase()
    {
        // Arrange
        const string dataset = """{"version":1,"state":{},"centralQuestion":"Route.","questions":{"route":{"type":"choice","instructions":"Choose.","criteria":{"billing":"Billing","support":"Support"}}},"confirmedAnswers":{"route":{"type":"choice","choice":"missing","probabilities":{"billing":1},"confidence":1}}}""";

        // Act
        var report = await DecisionEvaluationJsonl.PreflightAsync(
            new StringReader(dataset),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(1, report.InvalidCaseCount);
    }

    [TestMethod]
    public async Task PreflightAsync_WhenPropertiesUseWebCompatibleCasing_DoesNotReportMissingValues()
    {
        // Arrange
        const string dataset = """{"Version":1,"State":{},"CentralQuestion":"Decide.","Questions":{"route":{"Type":"noul","Instructions":"Choose."}},"ConfirmedAnswers":{"route":{"Type":"noul","Noul":1,"Probability":1,"Confidence":1}}}""";

        // Act
        var report = await DecisionEvaluationJsonl.PreflightAsync(
            new StringReader(dataset),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(0, report.MissingRequiredValues.Count);
    }

    [TestMethod]
    [DataRow("""{"route":null}""")]
    [DataRow("""{"route":{"type":"noul","instructions":" "}}""")]
    public async Task PreflightAsync_WhenQuestionDefinitionIsInvalid_ReportsInvalidCase(
        string questionsJson)
    {
        // Arrange
        var dataset =
            """{"version":1,"state":{},"centralQuestion":"Decide.","questions":QUESTIONS_TOKEN,"confirmedAnswers":{"route":{"type":"noul","noul":1,"probability":1,"confidence":1}}}"""
                .Replace("QUESTIONS_TOKEN", questionsJson, StringComparison.Ordinal);

        // Act
        var report = await DecisionEvaluationJsonl.PreflightAsync(
            new StringReader(dataset),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(1, report.InvalidCaseCount);
    }

    [TestMethod]
    public async Task PreflightAsync_WhenDatasetContainsSensitiveValues_DoesNotExposeThem()
    {
        // Arrange
        const string sensitiveState = "PRIVATE-STATE-4829";
        const string sensitiveLabel = "PRIVATE-LABEL-9471";
        const string sensitiveQuestionId = "PRIVATE-QUESTION-1592";
        var dataset = """
            {"version":1,"state":{"secret":"STATE_TOKEN"},"centralQuestion":"Choose privately.","questions":{"QUESTION_TOKEN":{"type":"choice","instructions":"Choose.","criteria":{"first":"First","second":"Second"}}},"confirmedAnswers":{"QUESTION_TOKEN":{"type":"choice","choice":"LABEL_TOKEN","probabilities":{"first":1},"confidence":1}}}
            """
            .Replace("STATE_TOKEN", sensitiveState, StringComparison.Ordinal)
            .Replace("LABEL_TOKEN", sensitiveLabel, StringComparison.Ordinal)
            .Replace("QUESTION_TOKEN", sensitiveQuestionId, StringComparison.Ordinal);

        // Act
        var report = await DecisionEvaluationJsonl.PreflightAsync(
            new StringReader(dataset),
            CancellationToken.None);
        var json = JsonSerializer.Serialize(report);

        // Assert
        CollectionAssert.AreEqual(
            new[] { -1, -1, -1, -1 },
            new[]
            {
                json.IndexOf(sensitiveState, StringComparison.Ordinal),
                json.IndexOf(sensitiveLabel, StringComparison.Ordinal),
                json.IndexOf(sensitiveQuestionId, StringComparison.Ordinal),
                json.IndexOf("Choose privately.", StringComparison.Ordinal)
            });
    }

    [TestMethod]
    public async Task PreflightAsync_WhenCancellationAlreadyRequested_ThrowsOperationCanceledException()
    {
        // Arrange
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        // Act
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            DecisionEvaluationJsonl.PreflightAsync(
                new StringReader("{}"),
                cancellationSource.Token));
    }
}

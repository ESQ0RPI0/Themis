using Themis.Verdict.Tool;

namespace Themis.Tests.Tools;

[TestClass]
public sealed class EvaluatePreflightCommandTests
{
    [TestMethod]
    public async Task ExecuteAsync_WhenDatasetIsValid_ReturnsZero()
    {
        using var output = new StringWriter();
        var command = new EvaluatePreflightCommand(
            _ => new StringReader(CreateValidLine("visible")),
            output);

        var result = await command.ExecuteAsync(
            ["--dataset", "confirmed-cases.jsonl"],
            CancellationToken.None);

        Assert.AreEqual(0, result);
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenDatasetHasInvalidCases_ReturnsOne()
    {
        using var output = new StringWriter();
        var command = new EvaluatePreflightCommand(
            _ => new StringReader("not-json"),
            output);

        var result = await command.ExecuteAsync(
            ["--dataset", "confirmed-cases.jsonl"],
            CancellationToken.None);

        Assert.AreEqual(1, result);
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenDatasetIsEmpty_ThrowsInvalidDataException()
    {
        using var output = new StringWriter();
        var command = new EvaluatePreflightCommand(_ => new StringReader("\n"), output);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            async () => await command.ExecuteAsync(
                ["--dataset", "confirmed-cases.jsonl"],
                CancellationToken.None));
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenReportIsWritten_DoesNotExposeDatasetValue()
    {
        const string sensitiveValue = "PRIVATE-CUSTOMER-VALUE";
        using var output = new StringWriter();
        var command = new EvaluatePreflightCommand(
            _ => new StringReader(CreateValidLine(sensitiveValue)),
            output);

        await command.ExecuteAsync(
            ["--dataset", "confirmed-cases.jsonl"],
            CancellationToken.None);

        Assert.AreEqual(-1, output.ToString().IndexOf(sensitiveValue, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenCancellationIsRequested_ThrowsOperationCanceledException()
    {
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();
        using var output = new StringWriter();
        var command = new EvaluatePreflightCommand(
            _ => throw new AssertFailedException("The dataset must not be opened."),
            output);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await command.ExecuteAsync(
                ["--dataset", "confirmed-cases.jsonl"],
                cancellationSource.Token));
    }

    private static string CreateValidLine(string state) =>
        """
        {"version":1,"state":{"customer":"STATE_TOKEN"},"centralQuestion":"Route the ticket.","questions":{"route":{"type":"noul","instructions":"Route?"}},"confirmedAnswers":{"route":{"type":"noul","noul":1,"probability":1,"confidence":1}}}
        """.Replace("STATE_TOKEN", state, StringComparison.Ordinal);
}

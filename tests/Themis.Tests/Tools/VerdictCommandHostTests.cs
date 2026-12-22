using Themis.Verdict.Tool;

namespace Themis.Tests.Tools;

[TestClass]
public sealed class VerdictCommandHostTests
{
    [TestMethod]
    [DataRow("--version")]
    [DataRow("-v")]
    public async Task RunAsync_WhenVersionFlagProvided_WritesVersionAndReturnsZero(string flag)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => Task.FromResult(0))],
            output,
            error);

        var exitCode = await host.RunAsync([flag], CancellationToken.None);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output.ToString(), "Themis Verdict ");
    }

    [TestMethod]
    public async Task RunAsync_WhenHelpRequested_ReturnsZero()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("diagnose", "bundle", (_, _) => Task.FromResult(0))],
            output,
            error);

        var exitCode = await host.RunAsync(["--help"], CancellationToken.None);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output.ToString(), "themis-verdict --version");
    }

    [TestMethod]
    public async Task RunAsync_WhenGroupIsUnknown_ReturnsTwo()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("diagnose", "bundle", (_, _) => Task.FromResult(0))],
            output,
            error);

        var exitCode = await host.RunAsync(["unknown"], CancellationToken.None);

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error.ToString(), "Unknown command group");
    }

    [TestMethod]
    public async Task RunAsync_WhenCommandThrowsOperationCanceledException_Returns130()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => throw new OperationCanceledException())],
            output,
            error);

        var exitCode = await host.RunAsync(["evaluate", "decision"], CancellationToken.None);

        Assert.AreEqual(130, exitCode);
    }

    [TestMethod]
    public async Task RunAsync_WhenCommandThrowsArgumentException_ReturnsOne()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => throw new ArgumentException("bad option"))],
            output,
            error);

        var exitCode = await host.RunAsync(["evaluate", "decision"], CancellationToken.None);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error.ToString(), "bad option");
    }

    [TestMethod]
    public async Task RunAsync_WhenGroupProvidedWithoutCommand_WritesGroupUsageAndReturnsTwo()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => Task.FromResult(0))],
            output,
            error);

        var exitCode = await host.RunAsync(["evaluate"], CancellationToken.None);

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(output.ToString(), "Themis Verdict evaluate commands:");
    }

    [TestMethod]
    public async Task RunAsync_WhenGroupHelpRequested_WritesGroupUsageAndReturnsZero()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => Task.FromResult(0))],
            output,
            error);

        var exitCode = await host.RunAsync(["evaluate", "--help"], CancellationToken.None);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output.ToString(), "Themis Verdict evaluate commands:");
    }

    [TestMethod]
    public async Task RunAsync_WhenCommandIsUnknownInValidGroup_ReturnsTwo()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => Task.FromResult(0))],
            output,
            error);

        var exitCode = await host.RunAsync(["evaluate", "benchmark"], CancellationToken.None);

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error.ToString(), "Unknown command 'evaluate benchmark'");
    }

    [TestMethod]
    public async Task RunAsync_WhenCommandHelpRequested_WritesCommandUsageAndReturnsZero()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => Task.FromResult(0))],
            output,
            error);

        var exitCode = await host.RunAsync(["evaluate", "decision", "--help"], CancellationToken.None);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output.ToString(), "themis-verdict evaluate decision [options]");
    }

    [TestMethod]
    public async Task RunAsync_WhenCommandThrowsInvalidDataException_WritesErrorAndReturnsOne()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var host = new VerdictCommandHost(
            [new StubVerdictCommand("evaluate", "decision", (_, _) => throw new InvalidDataException("Unsupported evaluation case version '2'."))],
            output,
            error);

        var exitCode = await host.RunAsync(["evaluate", "decision"], CancellationToken.None);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error.ToString(), "Unsupported evaluation case version '2'.");
    }

    [TestMethod]
    public void Constructor_WhenDuplicateCommandRegistered_ThrowsArgumentException()
    {
        var commands = new IVerdictCommand[]
        {
            new StubVerdictCommand("evaluate", "decision", (_, _) => Task.FromResult(0)),
            new StubVerdictCommand("EVALUATE", "DECISION", (_, _) => Task.FromResult(0))
        };

        Assert.ThrowsExactly<ArgumentException>(() => new VerdictCommandHost(commands));
    }

    private sealed class StubVerdictCommand(
        string group,
        string name,
        Func<string[], CancellationToken, Task<int>> handler) : IVerdictCommand
    {
        public string Group => group;
        public string Name => name;
        public string Description => "Stub command.";
        public string Usage => $"{name} [options]";

        public Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken) =>
            handler(args, cancellationToken);
    }
}

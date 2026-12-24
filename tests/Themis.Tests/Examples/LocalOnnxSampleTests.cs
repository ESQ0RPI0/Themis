using Themis.LocalOnnx;

namespace Themis.Tests.Examples;

[TestClass]
public sealed class LocalOnnxSampleTests
{
    [TestMethod]
    public void TryParse_WhenHelpIsRequested_ReturnsHelpMode()
    {
        var result = CommandLineArguments.TryParse(
            ["--help"],
            out var parsed,
            out _);

        Assert.IsTrue(result && parsed.ShowHelp);
    }

    [TestMethod]
    public void TryParse_WhenPathIsRelative_ReturnsAbsolutePathError()
    {
        var result = CommandLineArguments.TryParse(
            [Path.Combine("relative", "bundle")],
            out _,
            out var error);

        Assert.IsFalse(result);
        StringAssert.Contains(error, "absolute");
    }

    [TestMethod]
    public void TryParse_WhenAbsoluteBundleOptionIsProvided_ReturnsPath()
    {
        var expected = Path.Combine(Path.GetFullPath("."), "bundle");

        var result = CommandLineArguments.TryParse(
            ["--bundle", expected],
            out var parsed,
            out _);

        Assert.IsTrue(result);
        Assert.AreEqual(expected, parsed.BundlePath);
    }

    [TestMethod]
    public void Format_WhenResultIsProvided_UsesStableInvariantLines()
    {
        var result = new LocalOnnxResult(
            "email",
            0.842,
            "urgent",
            2,
            0.731,
            true,
            0.812,
            0.812);

        var formatted = result.Format();

        Assert.AreEqual(
            """
            Choice: email (confidence 0.842)
            Score: urgent (index 2, confidence 0.731)
            Noul: true (probability 0.812, confidence 0.812)
            """,
            formatted);
    }
}

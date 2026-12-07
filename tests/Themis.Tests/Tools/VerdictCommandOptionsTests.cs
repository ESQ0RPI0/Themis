using Themis.Verdict.Tool;

namespace Themis.Tests.Tools;

[TestClass]
public sealed class VerdictCommandOptionsTests
{
    [TestMethod]
    public void Parse_WhenAllowedOptionsProvided_ReturnsValues()
    {
        string[] args = ["--bundle", "models/triage", "--threshold", "0.75"];

        var options = VerdictCommandOptions.Parse(args, "bundle", "threshold", "report");

        Assert.AreEqual("models/triage", options.Required("bundle"));
        Assert.AreEqual("0.75", options.Get("threshold"));
        Assert.IsNull(options.Get("report"));
    }

    [TestMethod]
    public void Required_WhenOptionMissing_ThrowsArgumentException()
    {
        var options = VerdictCommandOptions.Parse([], "bundle");

        Assert.ThrowsExactly<ArgumentException>(() => options.Required("bundle"));
    }

    [TestMethod]
    public void Parse_WhenUnknownOptionProvided_ThrowsArgumentException()
    {
        string[] args = ["--unexpected", "value"];

        Assert.ThrowsExactly<ArgumentException>(() => VerdictCommandOptions.Parse(args, "bundle"));
    }

    [TestMethod]
    public void Parse_WhenOptionRepeated_ThrowsArgumentException()
    {
        string[] args = ["--bundle", "first", "--bundle", "second"];

        Assert.ThrowsExactly<ArgumentException>(() => VerdictCommandOptions.Parse(args, "bundle"));
    }
}

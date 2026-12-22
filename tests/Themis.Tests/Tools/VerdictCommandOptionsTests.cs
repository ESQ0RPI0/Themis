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

    [TestMethod]
    public void Parse_WhenOptionValueIsMissing_ThrowsArgumentException()
    {
        string[] args = ["--bundle"];

        Assert.ThrowsExactly<ArgumentException>(() => VerdictCommandOptions.Parse(args, "bundle"));
    }

    [TestMethod]
    public void Parse_WhenOptionFollowedByAnotherOption_ThrowsArgumentException()
    {
        string[] args = ["--bundle", "--threshold", "0.75"];

        Assert.ThrowsExactly<ArgumentException>(() => VerdictCommandOptions.Parse(args, "bundle", "threshold"));
    }

    [TestMethod]
    public void Parse_WhenPositionalArgumentProvided_ThrowsArgumentException()
    {
        string[] args = ["models/triage"];

        Assert.ThrowsExactly<ArgumentException>(() => VerdictCommandOptions.Parse(args, "bundle"));
    }

    [TestMethod]
    public void Parse_WhenOptionValueIsWhitespace_ThrowsArgumentException()
    {
        string[] args = ["--bundle", "   "];

        Assert.ThrowsExactly<ArgumentException>(() => VerdictCommandOptions.Parse(args, "bundle"));
    }

    [TestMethod]
    public void Parse_WhenOptionNameUsesDifferentCase_MatchesAllowedOption()
    {
        string[] args = ["--BUNDLE", "models/triage", "--Threshold", "0.85"];

        var options = VerdictCommandOptions.Parse(args, "bundle", "threshold");

        Assert.AreEqual("models/triage", options.Required("bundle"));
        Assert.AreEqual("0.85", options.Get("threshold"));
    }
}

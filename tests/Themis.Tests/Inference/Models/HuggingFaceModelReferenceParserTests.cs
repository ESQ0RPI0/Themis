using Themis.Inference.Artifacts;

namespace Themis.Tests.Inference.Models;

[TestClass]
public sealed class HuggingFaceModelReferenceParserTests
{
    [TestMethod]
    [DataRow("owner/model", "main")]
    [DataRow("owner/model", "refs/pr/7")]
    public void Parse_WhenSourceIsRepositoryId_UsesDefaultRevision(string source, string revision)
    {
        var result = HuggingFaceModelReferenceParser.Parse(source, revision);

        Assert.AreEqual(revision, result.Revision);
    }

    [TestMethod]
    [DataRow("https://huggingface.co/owner/model", "main")]
    [DataRow("https://huggingface.co/owner/model/tree/revision", "revision")]
    [DataRow("https://huggingface.co/owner/model/resolve/revision/file.safetensors", "revision")]
    public void Parse_WhenSourceIsHuggingFaceUrl_UsesResolvedRevision(string source, string expectedRevision)
    {
        var result = HuggingFaceModelReferenceParser.Parse(source, "main");

        Assert.AreEqual(expectedRevision, result.Revision);
    }

    [TestMethod]
    public void Parse_WhenSourceIsHuggingFaceUrl_ExtractsRepositoryId()
    {
        var result = HuggingFaceModelReferenceParser.Parse(
            "https://huggingface.co/owner/model/tree/revision",
            "main");

        Assert.AreEqual("owner/model", result.RepositoryId);
    }

    [TestMethod]
    public void Parse_WhenUrlUsesAnotherHost_ThrowsArgumentException()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(
            () => HuggingFaceModelReferenceParser.Parse(
                "https://example.com/owner/model",
                "main"));

        StringAssert.Contains(exception.Message, "huggingface.co");
    }

    [TestMethod]
    [DataRow("model")]
    [DataRow("owner/team/model")]
    [DataRow("https://huggingface.co/owner")]
    public void Parse_WhenSourceHasInvalidShape_ThrowsArgumentException(string source)
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => HuggingFaceModelReferenceParser.Parse(source, "main"));
    }
}

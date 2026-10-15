using Themis.Tests.Fixtures;

namespace Themis.Tests;

[TestClass]
public sealed class EmailCleanerTests
{
    [TestMethod]
    public void Clean_WhenQuotedReplyIsPresent_PreservesBody()
    {
        var result = EmailCleaner.Clean(
            "Subject: Re: Hi\r\nFrom: a@example.com\r\n\r\nHello\r\n> quoted");

        Assert.AreEqual("Hello", result.CleanedText);
    }
}

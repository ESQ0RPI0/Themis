using Rldc.Common;

namespace Rldc.Tests;

[TestClass]
public sealed class CommonUtilitiesTests
{
    [TestMethod]
    public void OptionRenderer_Render_UsesStableOrder()
    {
        Assert.AreEqual("max_tokens=42;temperature=0.5;top_p=0.9", OptionRenderer.Render(new InferenceOptions(0.5, 42, 0.9)));
    }

    [TestMethod]
    public void LanguageDetector_DetectsCyrillic_ReturnsRussian()
    {
        Assert.AreEqual("ru", LanguageDetector.Detect("Привет мир").Language);
    }

    [TestMethod]
    public void EmailCleaner_CleansQuotedReply_PreservesBody()
    {
        Assert.AreEqual("Hello", EmailCleaner.Clean("Subject: Re: Hi\r\nFrom: a@example.com\r\n\r\nHello\r\n> quoted").CleanedText);
    }
}

using Rldc.Common;

namespace Rldc.Tests;

[TestClass]
public sealed class LanguageDetectorTests
{
    [TestMethod]
    public void Detect_WhenCyrillicTextIsGiven_ReturnsRussian()
    {
        Assert.AreEqual("ru", LanguageDetector.Detect("Привет мир").Language);
    }
}

using Rldc.Common;
using Rldc.Tests.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class DeterministicFakeProviderTests
{
    [TestMethod]
    public async Task CompleteAsync_WithPrompt_ReturnsDeterministicText()
    {
        var provider = new TestDeterministicProvider();
        var request = new InferenceRequest("fake", [new ChatMessage("user", "hello")], new());
        var result = await provider.CompleteAsync(request, CancellationToken.None);
        Assert.AreEqual("[fake] hello", result.Text);
    }
}

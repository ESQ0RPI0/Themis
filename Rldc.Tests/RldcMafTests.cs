using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Rldc.Maf;
using Rldc.Maf.Extensions;

namespace Rldc.Tests;

[TestClass]
public sealed class RldcMafTests
{
    [TestMethod]
    public async Task AddRldcMaf_WhenTestProviderIsInjected_ResolvesChatClient()
    {
        var services = new ServiceCollection();
        services.AddRldcMaf(options => options.Model = "test");
        services.AddSingleton<Rldc.Core.Interfaces.IInferenceProvider, TestDeterministicProvider>();
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            cancellationToken: CancellationToken.None);

        Assert.AreEqual("[test] hello", response.Text);
    }
}

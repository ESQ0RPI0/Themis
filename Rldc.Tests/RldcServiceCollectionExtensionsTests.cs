using Microsoft.Extensions.DependencyInjection;
using Rldc.Core;
using Rldc.TorchSharp;

namespace Rldc.Tests;

[TestClass]
public sealed class RldcServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddRldc_WhenModelBundleIsMissing_FailsFastOnProviderResolution()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<InvalidOperationException>(
            () => provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddRldc_WhenDeterministicProviderIsExplicitlyEnabled_ResolvesProvider()
    {
        var services = new ServiceCollection();
        services.AddRldc(options => options.UseDeterministicProvider = true);
        using var provider = services.BuildServiceProvider();

        var inferenceProvider = provider.GetRequiredService<IDecisionInferenceProvider>();

        Assert.IsInstanceOfType<DeterministicFakeProvider>(inferenceProvider);
    }

    [TestMethod]
    public void AddRldc_WhenHuggingFaceRepositoryIsConfigured_ResolvesLazyRemoteProvider()
    {
        var services = new ServiceCollection();
        services.AddRldc(options =>
        {
            options.HuggingFaceRepositoryId = "owner/model";
            options.HuggingFaceRevision = "revision";
        });
        using var provider = services.BuildServiceProvider();

        var inferenceProvider = provider.GetRequiredService<IDecisionInferenceProvider>();

        Assert.IsInstanceOfType<RemoteModelDecisionInferenceProvider>(inferenceProvider);
    }
}

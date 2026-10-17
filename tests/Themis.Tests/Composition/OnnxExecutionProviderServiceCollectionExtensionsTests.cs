using Microsoft.Extensions.DependencyInjection;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests;

[TestClass]
public sealed class OnnxExecutionProviderServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemisOnnxExecutionProviderPolicy_WhenMultiplePoliciesAreRegistered_KeepsDistinctPolicies()
    {
        var services = new ServiceCollection();

        services.AddThemisOnnxExecutionProviderPolicy<FirstExecutionProviderPolicy>();
        services.AddThemisOnnxExecutionProviderPolicy<SecondExecutionProviderPolicy>();
        services.AddThemisOnnxExecutionProviderPolicy<FirstExecutionProviderPolicy>();
        using var serviceProvider = services.BuildServiceProvider();
        var executionProviderNames = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>()
            .Select(static policy => policy.ExecutionProviderName)
            .ToArray();

        Assert.AreEqual(2, executionProviderNames.Length);
        CollectionAssert.AreEquivalent(
            new[] { "FirstExecutionProvider", "SecondExecutionProvider" },
            executionProviderNames);
    }

    public sealed class FirstExecutionProviderPolicy : IOnnxExecutionProviderPolicy
    {
        public string ExecutionProviderName => "FirstExecutionProvider";
    }

    public sealed class SecondExecutionProviderPolicy : IOnnxExecutionProviderPolicy
    {
        public string ExecutionProviderName => "SecondExecutionProvider";
    }
}

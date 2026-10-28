using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;

namespace Themis.Tests.WinML;

[TestClass]
public sealed class WinMlRegistrationTests
{
    [TestMethod]
    public void AddThemisWinML_WhenConfigurationIsProvided_RegistersThatConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            RequiredExecutionProviderName = "DmlExecutionProvider",
            ProfileFilePrefix = "winml-test-profile"
        };
        var services = new ServiceCollection();
        services.AddThemisWinML(configuration);
        using var serviceProvider = services.BuildServiceProvider();

        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
        Assert.AreEqual(
            "DmlExecutionProvider",
            initializer.Configuration.RequiredExecutionProviderName);
    }

    [TestMethod]
    public void AddThemisWinML_WhenConfigurationIsOmitted_RequiresAnAccelerator()
    {
        var services = new ServiceCollection();
        services.AddThemisWinML();
        using var serviceProvider = services.BuildServiceProvider();

        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreEqual(
            InferenceExecutionPreference.RequireAccelerator,
            initializer.Configuration.ExecutionPreference);
    }
}

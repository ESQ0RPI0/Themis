using Microsoft.Extensions.DependencyInjection;
using Rldc.Core.Interfaces;
using Rldc.Inference.Extensions;

namespace Rldc.Tests.WinML;

[TestClass]
public sealed class WinMlRegistrationTests
{
    [TestMethod]
    public void AddRldcWinML_WhenConfigurationIsProvided_RegistersThatConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            ProfileFilePrefix = "winml-test-profile"
        };
        var services = new ServiceCollection();
        services.AddRldcWinML(configuration);
        using var serviceProvider = services.BuildServiceProvider();

        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }

    [TestMethod]
    public void AddRldcWinML_WhenConfigurationIsOmitted_RequiresAnAccelerator()
    {
        var services = new ServiceCollection();
        services.AddRldcWinML();
        using var serviceProvider = services.BuildServiceProvider();

        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreEqual(
            InferenceExecutionPreference.RequireAccelerator,
            initializer.Configuration.ExecutionPreference);
    }
}

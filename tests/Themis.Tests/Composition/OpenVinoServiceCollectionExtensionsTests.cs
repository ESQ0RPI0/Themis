using Intel.ML.OnnxRuntime.EP.OpenVINO;
using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests;

[TestClass]
public sealed class OpenVinoServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemisOpenVINO_WithoutConfiguration_RegistersProviderAndRequiresAccelerator()
    {
        var services = new ServiceCollection();

        services.AddThemisOpenVINO();
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().ToArray();

        Assert.AreEqual(
            InferenceExecutionPreference.RequireAccelerator,
            initializer.Configuration.ExecutionPreference);
        Assert.AreEqual(OpenVINOEp.GetEpName(), initializer.Configuration.RequiredExecutionProviderName);
        Assert.AreEqual(1, policies.Length);
        Assert.AreEqual(OpenVINOEp.GetEpName(), policies[0].ExecutionProviderName);
    }

    [TestMethod]
    public void AddThemisOpenVINO_WithConfiguration_PreservesConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            ProfileFilePrefix = "openvino-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisOpenVINO(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }
}

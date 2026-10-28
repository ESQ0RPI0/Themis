using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests;

[TestClass]
public sealed class CoreMlServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemisCoreML_WithoutConfiguration_RegistersProviderAndRequiresAccelerator()
    {
        var services = new ServiceCollection();

        services.AddThemisCoreML();
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().ToArray();

        Assert.AreEqual(
            InferenceExecutionPreference.RequireAccelerator,
            initializer.Configuration.ExecutionPreference);
        Assert.AreEqual("CoreMLExecutionProvider", initializer.Configuration.RequiredExecutionProviderName);
        Assert.AreEqual(1, policies.Length);
        Assert.AreEqual("CoreMLExecutionProvider", policies[0].ExecutionProviderName);
    }

    [TestMethod]
    public void GetComputeUnits_WhenHardwareIsGpu_UsesCpuAndGpu()
    {
        var computeUnits = CoreMlExecutionProviderPolicy.GetComputeUnits(OrtHardwareDeviceType.GPU);

        Assert.AreEqual("CPUAndGPU", computeUnits);
    }

    [TestMethod]
    public void GetComputeUnits_WhenHardwareIsNpu_UsesCpuAndNeuralEngine()
    {
        var computeUnits = CoreMlExecutionProviderPolicy.GetComputeUnits(OrtHardwareDeviceType.NPU);

        Assert.AreEqual("CPUAndNeuralEngine", computeUnits);
    }

    [TestMethod]
    public void GetComputeUnits_WhenHardwareIsCpu_ThrowsThemisException()
    {
        Assert.ThrowsExactly<Themis.Common.Exceptions.ThemisException>(
            () => CoreMlExecutionProviderPolicy.GetComputeUnits(OrtHardwareDeviceType.CPU));
    }

    [TestMethod]
    public void AddThemisCoreML_WithConfiguration_PreservesConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            ProfileFilePrefix = "coreml-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisCoreML(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }
}

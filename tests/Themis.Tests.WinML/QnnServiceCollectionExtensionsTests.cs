using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests.WinML;

[TestClass]
public sealed class QnnServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemisQNN_WithoutConfiguration_RequiresQnnNpu()
    {
        var services = new ServiceCollection();

        services.AddThemisQNN();
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().ToArray();

        Assert.AreEqual(InferenceExecutionPreference.RequireAccelerator, initializer.Configuration.ExecutionPreference);
        Assert.AreEqual("QNNExecutionProvider", initializer.Configuration.RequiredExecutionProviderName);
        Assert.AreEqual(1, policies.Length);
        Assert.AreEqual("QNNExecutionProvider", policies[0].ExecutionProviderName);
    }

    [TestMethod]
    public void AddThemisQNN_WhenConfigurationIsProvided_PreservesConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            RequiredExecutionProviderName = "QNNExecutionProvider",
            ProfileFilePrefix = "qnn-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisQNN(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }

    [TestMethod]
    public void AddThemisQNN_WhenConfigurationOmitsProvider_RequiresQnnAndPreservesOtherSettings()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            ProfileFilePrefix = "qnn-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisQNN(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreEqual(InferenceExecutionPreference.PreferAccelerator, initializer.Configuration.ExecutionPreference);
        Assert.AreEqual("QNNExecutionProvider", initializer.Configuration.RequiredExecutionProviderName);
        Assert.AreEqual("qnn-profile", initializer.Configuration.ProfileFilePrefix);
    }

    [TestMethod]
    public void AddThemisQNN_WhenDifferentProviderIsExplicitlyRequired_PreservesProviderSelection()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            RequiredExecutionProviderName = "DmlExecutionProvider",
            ProfileFilePrefix = "directml-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisQNN(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
        Assert.AreEqual("DmlExecutionProvider", initializer.Configuration.RequiredExecutionProviderName);
    }

    [TestMethod]
    public void AddThemisQNN_WhenServicesIsNull_ThrowsArgumentNullException()
    {
        IServiceCollection services = null!; // Null is intentional to test argument validation.

        Assert.ThrowsExactly<ArgumentNullException>(() => services.AddThemisQNN());
    }

    [TestMethod]
    public void IsDeviceEligible_WhenDeviceIsCpu_ReturnsFalse()
    {
        var services = new ServiceCollection();
        services.AddThemisQNN();
        using var serviceProvider = services.BuildServiceProvider();
        var policy = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().Single();
        var cpuDevice = OrtEnv.Instance().GetEpDevices()
            .Single(device => device.HardwareDevice.Type is OrtHardwareDeviceType.CPU);

        var isEligible = policy.IsDeviceEligible(cpuDevice);

        Assert.IsFalse(isEligible);
    }
}

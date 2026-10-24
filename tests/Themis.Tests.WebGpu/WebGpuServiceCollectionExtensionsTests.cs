using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime.EP.WebGpu;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests.WebGpu;

[TestClass]
public sealed class WebGpuServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemisWebGpu_WithoutConfiguration_RequiresWebGpuGpu()
    {
        var services = new ServiceCollection();

        services.AddThemisWebGpu();
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().ToArray();

        Assert.AreEqual(InferenceExecutionPreference.RequireGpu, initializer.Configuration.ExecutionPreference);
        Assert.AreEqual(WebGpuEp.GetEpName(), initializer.Configuration.RequiredExecutionProviderName);
        Assert.AreEqual(1, policies.Length);
        Assert.AreEqual(WebGpuEp.GetEpName(), policies[0].ExecutionProviderName);
    }

    [TestMethod]
    public void AddThemisWebGpu_WhenServicesIsNull_ThrowsArgumentNullException()
    {
        IServiceCollection services = null!; // Deliberately pass null to exercise the public guard.

        Assert.ThrowsExactly<ArgumentNullException>(() => services.AddThemisWebGpu());
    }

    [TestMethod]
    public void AddThemisWebGpu_WithConfiguration_PreservesConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            ProfileFilePrefix = "webgpu-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisWebGpu(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }
}

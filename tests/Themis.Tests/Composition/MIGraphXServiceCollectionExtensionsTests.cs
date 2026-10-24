using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests;

[TestClass]
public sealed class MIGraphXServiceCollectionExtensionsTests
{
    private const string PluginLibraryPath = "/opt/themis/lib/onnxruntime_ep_migraphx.so";

    [TestMethod]
    public void AddThemisMIGraphX_WithoutConfiguration_RegistersProviderAndRequiresGpu()
    {
        var services = new ServiceCollection();

        services.AddThemisMIGraphX(PluginLibraryPath);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().ToArray();

        Assert.AreEqual(InferenceExecutionPreference.RequireGpu, initializer.Configuration.ExecutionPreference);
        Assert.AreEqual("MIGraphXExecutionProvider", initializer.Configuration.RequiredExecutionProviderName);
        Assert.AreEqual(1, policies.Length);
        Assert.AreEqual("MIGraphXExecutionProvider", policies[0].ExecutionProviderName);
    }

    [TestMethod]
    public void AddThemisMIGraphX_WithConfiguration_PreservesConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            ProfileFilePrefix = "migraphx-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisMIGraphX(PluginLibraryPath, configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }

    [TestMethod]
    public void AddThemisMIGraphX_WhenPluginPathIsRelative_ThrowsArgumentException()
    {
        var services = new ServiceCollection();

        Assert.ThrowsExactly<ArgumentException>(() => services.AddThemisMIGraphX("relative-plugin.so"));
    }
}

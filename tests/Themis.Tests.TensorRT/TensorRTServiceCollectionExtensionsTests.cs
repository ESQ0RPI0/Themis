using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests.TensorRT;

/// <summary>Verifies TensorRT dependency-injection registration and provider defaults.</summary>
[TestClass]
public sealed class TensorRTServiceCollectionExtensionsTests
{
    /// <summary>Checks that default registration requires TensorRT and configures CUDA fallback.</summary>
    [TestMethod]
    public void AddThemisTensorRT_WithoutConfiguration_RequiresTensorRTAndRegistersCudaFallback()
    {
        var services = new ServiceCollection();

        services.AddThemisTensorRT();
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().ToArray();
        var tensorRtPolicy = policies.Single(policy =>
            policy.ExecutionProviderName.Equals("TensorrtExecutionProvider", StringComparison.OrdinalIgnoreCase));

        Assert.AreEqual(2, policies.Length);
        Assert.AreEqual(InferenceExecutionPreference.RequireGpu, initializer.Configuration.ExecutionPreference);
        Assert.AreEqual("TensorrtExecutionProvider", initializer.Configuration.RequiredExecutionProviderName);
        CollectionAssert.AreEqual(
            new[] { "CUDAExecutionProvider" },
            tensorRtPolicy.GetFallbackExecutionProviderNames().ToArray());
    }

    /// <summary>Checks that null service collections are rejected.</summary>
    [TestMethod]
    public void AddThemisTensorRT_WhenServicesIsNull_ThrowsArgumentNullException()
    {
        IServiceCollection services = null!; // Deliberately pass null to exercise the public guard.

        Assert.ThrowsExactly<ArgumentNullException>(() => services.AddThemisTensorRT());
    }

    /// <summary>Checks that caller-supplied runtime settings are retained.</summary>
    [TestMethod]
    public void AddThemisTensorRT_WithConfiguration_PreservesConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            ProfileFilePrefix = "tensorrt-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisTensorRT(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }

    /// <summary>Checks that persistent TensorRT caches are disabled by default.</summary>
    [TestMethod]
    public void GetExecutionProviderOptions_WhenTensorRTIsSelected_DisablesDiskCaches()
    {
        var services = new ServiceCollection();
        services.AddThemisTensorRT();
        using var serviceProvider = services.BuildServiceProvider();
        var tensorRtPolicy = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>()
            .Single(policy =>
                policy.ExecutionProviderName.Equals("TensorrtExecutionProvider", StringComparison.OrdinalIgnoreCase));

        var device = OrtEnv.Instance().GetEpDevices().First();
        var options = tensorRtPolicy.GetExecutionProviderOptions(device);

        CollectionAssert.AreEquivalent(
            new[] { "trt_engine_cache_enable=0", "trt_timing_cache_enable=0" },
            options.Select(static option => $"{option.Key}={option.Value}").ToArray());
    }
}

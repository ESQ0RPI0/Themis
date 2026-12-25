using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;

namespace Themis.Tests.Cuda;

[TestClass]
public sealed class CudaServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemisCuda_WithoutConfiguration_RequiresCudaGpu()
    {
        var services = new ServiceCollection();

        services.AddThemisCuda();
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();
        var policies = serviceProvider.GetServices<IOnnxExecutionProviderPolicy>().ToArray();

        Assert.AreEqual(InferenceExecutionPreference.RequireGpu, initializer.Configuration.ExecutionPreference);
        Assert.AreEqual("CUDAExecutionProvider", initializer.Configuration.RequiredExecutionProviderName);
        Assert.AreEqual(1, policies.Length);
        Assert.AreEqual("CUDAExecutionProvider", policies[0].ExecutionProviderName);
    }

    [TestMethod]
    public void AddThemisCuda_WhenServicesIsNull_ThrowsArgumentNullException()
    {
        IServiceCollection services = null!; // Deliberately pass null to exercise the public guard.

        Assert.ThrowsExactly<ArgumentNullException>(() => services.AddThemisCuda());
    }

    [TestMethod]
    public void AddThemisCuda_WithConfiguration_PreservesConfiguration()
    {
        var configuration = new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.PreferAccelerator,
            ProfileFilePrefix = "cuda-profile"
        };
        var services = new ServiceCollection();

        services.AddThemisCuda(configuration);
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        Assert.AreSame(configuration, initializer.Configuration);
    }

    [TestMethod]
    public async Task InitializeAsync_WhenNotLinuxX64_ThrowsPlatformNotSupportedException()
    {
        if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture is Architecture.X64)
            return;

        var services = new ServiceCollection();
        services.AddThemisCuda();
        using var serviceProvider = services.BuildServiceProvider();
        var initializer = serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>();

        await Assert.ThrowsExactlyAsync<PlatformNotSupportedException>(
            () => initializer.InitializeAsync(CancellationToken.None));
    }
}

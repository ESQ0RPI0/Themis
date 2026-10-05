using Microsoft.Extensions.DependencyInjection;
using Rldc.Core;
using Rldc.Core.Interfaces;
using Rldc.Inference;
using Rldc.Inference.Artifacts;
using Rldc.Inference.Models;
using Rldc.Inference.Providers;
using Rldc.Tests.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class RldcServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddRldc_WhenModelBundleIsMissing_FailsFastOnProviderResolution()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<InvalidOperationException>(
            () => provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddRldc_WhenHuggingFaceRepositoryIsConfigured_ResolvesLazyRemoteProvider()
    {
        var services = new ServiceCollection();
        services.AddRldc(options =>
        {
            options.Model = "https://huggingface.co/owner/model/tree/revision";
        });
        services.AddSingleton<IModelArtifactSource, DeferredArtifactSource>();
        using var provider = services.BuildServiceProvider();

        var inferenceProvider = provider.GetRequiredService<IDecisionInferenceProvider>();

        Assert.IsNotNull(inferenceProvider);
    }

    [TestMethod]
    public void AddRldc_WhenServicesAreConfigured_UsesCustomProvidersAndArtifactSource()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new TestDeterministicProvider();
        var artifactSource = new DeferredArtifactSource();
        services.AddRldc(
            options => options.Model = "https://huggingface.co/owner/model",
            configuredServices =>
            {
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider);
                configuredServices.AddSingleton<IDecisionInferenceProvider>(inferenceProvider);
                configuredServices.AddSingleton<IModelArtifactSource>(artifactSource);
            });
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(inferenceProvider, provider.GetRequiredService<IInferenceProvider>());
        Assert.AreSame(inferenceProvider, provider.GetRequiredService<IDecisionInferenceProvider>());
        Assert.AreSame(artifactSource, provider.GetRequiredService<IModelArtifactSource>());
    }

    [TestMethod]
    public void AddRldc_WhenRuntimeInitializerIsCustomized_PreservesCustomRegistration()
    {
        var initializer = new TestInferenceRuntimeInitializer();
        var services = new ServiceCollection();
        services.AddRldc(
            configureServices: registrations =>
                registrations.AddSingleton<IInferenceRuntimeInitializer>(initializer));
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(initializer, provider.GetRequiredService<IInferenceRuntimeInitializer>());
    }

    [TestMethod]
    public void AddRldc_WhenRuntimeInitializerIsNotCustomized_RegistersDefault()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IInferenceRuntimeInitializer>());
    }

    [TestMethod]
    public void AddRldc_WhenRegistered_ProvidesHttpClientFactory()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IHttpClientFactory>());
    }

    [TestMethod]
    public void AddRldc_WhenDownloadsAreNotConfigured_DisablesModelDownloads()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        using var provider = services.BuildServiceProvider();

        Assert.IsFalse(
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<RldcOptions>>()
                .Value.AllowModelDownloads);
    }

    [TestMethod]
    public void AddRldcHuggingFaceModelDownloader_WhenRegistered_ProvidesDownloaderService()
    {
        var services = new ServiceCollection();
        services.AddRldcHuggingFaceModelDownloader();
        using var provider = services.BuildServiceProvider();

        Assert.IsNotNull(provider.GetRequiredService<IModelDownloader>());
    }

    [TestMethod]
    public void AddRldcOllama_WhenDefaultModelIsConfigured_RegistersProviderAndCatalog()
    {
        var services = new ServiceCollection();
        services.AddRldc();
        services.AddRldcOllama(options => options.DefaultModel = "qwen2.5:latest");
        using var provider = services.BuildServiceProvider();

        var inferenceProvider = provider.GetRequiredService<IInferenceProvider>();
        var modelCatalog = provider.GetRequiredService<IOllamaModelCatalog>();

        Assert.IsInstanceOfType<OllamaInferenceProvider>(inferenceProvider);
        Assert.IsNotNull(modelCatalog);
        Assert.AreEqual(
            "qwen2.5:latest",
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>().Value.DefaultModel);
    }

    private sealed class DeferredArtifactSource : IModelArtifactSource
    {
        private readonly TaskCompletionSource<string> _pendingPath =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string> ResolveAsync(
            ModelArtifactReference reference,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(reference);
            return _pendingPath.Task;
        }
    }

    private sealed class TestInferenceRuntimeInitializer : IInferenceRuntimeInitializer
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}

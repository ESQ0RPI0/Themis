using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;
using Rldc.Maf;
using Rldc.Maf.Extensions;
using Rldc.Tests.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class RldcMafTests
{
    [TestMethod]
    public void Create_WhenConfigurationIsNull_ThrowsArgumentNullException()
    {
        var services = new ServiceCollection();
        services.AddRldcMaf(options => options.Model = "test");
        services.AddSingleton<IInferenceProvider, TestDeterministicProvider>();
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<RldcMafAgentFactory>();

        // Intentional null-forgiving value to verify the public argument guard.
        Assert.ThrowsExactly<ArgumentNullException>(() => factory.Create(null!));
    }

    [TestMethod]
    public async Task AddRldcMaf_WhenTestProviderIsInjected_ResolvesChatClient()
    {
        var services = new ServiceCollection();
        services.AddRldcMaf(options => options.Model = "test");
        services.AddSingleton<IInferenceProvider, TestDeterministicProvider>();
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            cancellationToken: CancellationToken.None);

        Assert.AreEqual("[test] hello", response.Text);
    }

    [TestMethod]
    public async Task AddRldcMaf_WhenDefaultsAreConfigured_UsesMafAndRldcOptions()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider();
        services.AddRldcMaf(
            options =>
            {
                options.Model = "maf-model";
                options.Temperature = 0.4;
                options.MaxOutputTokens = 123;
                options.TopP = 0.7;
            },
            configureRldc: options => options.Model = "rldc-model",
            configureServices: configuredServices =>
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            cancellationToken: CancellationToken.None);

        Assert.AreEqual("maf reply", response.Text);
        Assert.AreEqual("rldc-model", provider.GetRequiredService<IOptions<RldcOptions>>().Value.Model);
        var request = inferenceProvider.Request;
        Assert.IsNotNull(request);
        Assert.AreEqual("maf-model", request.Model);
        Assert.AreEqual(0.4, request.Options.Temperature);
        Assert.AreEqual(123, request.Options.MaxTokens);
        Assert.AreEqual(0.7, request.Options.TopP);
        Assert.IsNotNull(provider.GetRequiredService<RldcMafAgentFactory>());
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenChatOptionsAreProvided_OverridesConfiguredDefaults()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingInferenceProvider();
        services.AddRldcMaf(
            options =>
            {
                options.Temperature = 0.4;
                options.MaxOutputTokens = 123;
                options.TopP = 0.7;
            },
            configureServices: configuredServices =>
                configuredServices.AddSingleton<IInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatClient>();
        var chatOptions = new ChatOptions
        {
            Temperature = 0.9f,
            MaxOutputTokens = 321,
            TopP = 0.2f
        };

        await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "hello")],
            chatOptions,
            CancellationToken.None);

        var request = inferenceProvider.Request;
        Assert.IsNotNull(request);
        Assert.AreEqual((double)0.9f, request.Options.Temperature);
        Assert.AreEqual(321, request.Options.MaxTokens);
        Assert.AreEqual((double)0.2f, request.Options.TopP);
    }

    private sealed class RecordingInferenceProvider : IInferenceProvider
    {
        public InferenceRequest? Request { get; private set; }

        public Task<InferenceResponse> CompleteAsync(
            InferenceRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();
            Request = request;
            return Task.FromResult(new InferenceResponse("maf reply", request.Model));
        }
    }
}

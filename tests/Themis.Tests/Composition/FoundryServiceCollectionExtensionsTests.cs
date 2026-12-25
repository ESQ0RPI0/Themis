using Azure.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;
using Themis.Inference.Foundry;

namespace Themis.Tests.Composition;

/// <summary>Validates Microsoft Foundry DI registration and endpoint validation.</summary>
[TestClass]
public sealed class FoundryServiceCollectionExtensionsTests
{
    [TestMethod]
    public void AddThemisFoundryDecisionInference_WhenEndpointIsValid_ResolvesProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new StubTokenCredential());
        services.AddThemisFoundryDecisionInference(options =>
        {
            options.ProjectEndpoint = new Uri("https://example.services.ai.azure.com/api/projects/demo");
        });

        using var provider = services.BuildServiceProvider();
        var decisionProvider = provider.GetRequiredService<IDecisionInferenceProvider>();

        Assert.IsNotNull(decisionProvider);
    }

    [TestMethod]
    public void AddThemisFoundryDecisionInferenceSecure_WhenConfigured_DisablesUntrustedMafSystemInstructions()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new StubTokenCredential());
        services.AddThemisFoundryDecisionInferenceSecure(options =>
        {
            options.ProjectEndpoint = new Uri("https://example.services.ai.azure.com/api/projects/demo");
            options.TreatMafSystemMessagesAsInstructions = true;
        });

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<FoundryOptions>>().Value;

        Assert.IsFalse(options.TreatMafSystemMessagesAsInstructions);
    }

    [TestMethod]
    [DataRow("http://example.services.ai.azure.com/api/projects/demo")]
    [DataRow("https://example.services.ai.azure.com/wrong/path")]
    [DataRow("https://example.services.ai.azure.com/api/projects/demo?query=1")]
    public void AddThemisFoundryDecisionInference_WhenEndpointIsInvalid_ThrowsThemisConfigurationException(string uri)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new StubTokenCredential());
        services.AddThemisFoundryDecisionInference(options =>
        {
            options.ProjectEndpoint = new Uri(uri);
        });

        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<ThemisConfigurationException>(() =>
            provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddThemisFoundryDecisionInference_WhenKeyedAndEndpointIsValid_ResolvesKeyedProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new StubTokenCredential());
        services.AddThemisFoundryDecisionInference("primary", options =>
        {
            options.ProjectEndpoint = new Uri("https://example.services.ai.azure.com/api/projects/demo");
        });

        using var provider = services.BuildServiceProvider();
        var decisionProvider = provider.GetRequiredKeyedService<IDecisionInferenceProvider>("primary");

        Assert.IsNotNull(decisionProvider);
    }

    [TestMethod]
    public void AddThemisFoundryDecisionInference_WhenKeyedAndEndpointIsInvalid_ThrowsThemisConfigurationException()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new StubTokenCredential());
        services.AddThemisFoundryDecisionInference("bad", options =>
        {
            options.ProjectEndpoint = new Uri("https://example.services.ai.azure.com/not-a-project");
        });

        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<ThemisConfigurationException>(() =>
            provider.GetRequiredKeyedService<IDecisionInferenceProvider>("bad"));
    }

    private sealed class StubTokenCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("test-token", DateTimeOffset.UtcNow.AddHours(1));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AccessToken("test-token", DateTimeOffset.UtcNow.AddHours(1)));
    }
}

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Themis.Core.Configuration;

namespace Themis.Tests;

[TestClass]
public sealed class ThemisConfigurationTests
{
    [TestMethod]
    public void AddThemis_WhenConfigurationSectionIsBound_ExposesProviderValuesThroughOptionsMonitor()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Themis:Providers:onnx:Properties:tokenizerFile"] = "tokenizer.json",
                ["Themis:Providers:onnx:Properties:sequenceLength"] = "512",
                ["Themis:Extras:deployment"] = "staging"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddThemis(
            configureServices: registrations =>
                registrations.Configure<ThemisOptions>(configuration.GetSection("Themis")));
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptionsMonitor<ThemisOptions>>().CurrentValue;
        var onnxConfiguration = options.GetProviderConfiguration(ThemisOptions.DefaultOnnxProviderConfigurationKey);

        Assert.AreEqual("tokenizer.json", onnxConfiguration.GetProperty<string>("tokenizerFile"));
        Assert.AreEqual(512, onnxConfiguration.GetProperty<int>("sequenceLength"));
        Assert.AreEqual("staging", options.Extras["deployment"]);
    }

    [TestMethod]
    public void GetProviderConfiguration_WhenProviderKeyIsMissing_ReturnsEmptyConfiguration()
    {
        var configuration = new ThemisConfiguration();

        var providerConfiguration = configuration.GetProviderConfiguration("missing");

        Assert.IsEmpty(providerConfiguration.Properties);
    }
}

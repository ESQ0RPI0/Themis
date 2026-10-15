using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Core.Interfaces;
using Themis.Inference.Models;

namespace Themis.Tests;

[TestClass]
[TestCategory("OllamaIntegration")]
[DoNotParallelize]
public sealed class OllamaIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task CompleteAsync_WhenLocalModelsAreAvailable_UsesDiscoveredModel()
    {
        var services = new ServiceCollection();
        services.AddThemisOllama();
        using var serviceProvider = services.BuildServiceProvider();
        var catalog = serviceProvider.GetRequiredService<IOllamaModelCatalog>();
        IReadOnlyList<string> models;
        try
        {
            models = await catalog.ListModelsAsync();
        }
        catch (HttpRequestException exception) when (exception.StatusCode is null)
        {
            Assert.Inconclusive("Ollama is not reachable at its configured local endpoint.");
            return;
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"Ollama model discovery failed: {exception.Message}");
            throw;
        }

        if (models.Count == 0)
        {
            Assert.Inconclusive("Ollama is reachable, but no local models are installed.");
            return;
        }

        var model = models[0];
        var inferenceProvider = serviceProvider.GetRequiredService<IInferenceProvider>();
        try
        {
            var response = await inferenceProvider.CompleteAsync(
                new InferenceRequest(
                    model,
                    [new ChatMessage("user", "Reply with the word ready.")],
                    new(MaxTokens: 8)),
                CancellationToken.None);

            Assert.IsFalse(string.IsNullOrWhiteSpace(response.Text));
            TestContext.WriteLine($"selected_model={model},available_models={string.Join(",", models)}");
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"Ollama model integration failed for '{model}': {exception.Message}");
            throw;
        }
    }
}

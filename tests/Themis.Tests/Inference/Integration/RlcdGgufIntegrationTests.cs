using System.Text.Json;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

[TestClass]
public sealed class RlcdGgufIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("RlcdGgufIntegration")]
    public async Task InferAsync_WhenBundleAndLlamaCppEndpointAreAvailable_ReturnsTypedAnswers()
    {
        var bundleDirectory = Environment.GetEnvironmentVariable("THEMIS_RLCD_GGUF_MODEL_PATH") ??
                              Environment.GetEnvironmentVariable("THEMIS_LAYA_GGUF_MODEL_PATH") ??
                              Path.Combine(
                                  Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                  "Rldc",
                                  "models",
                                  "laya-gguf");
        if (!File.Exists(Path.Combine(bundleDirectory, "rlcd-gguf-manifest.json")) &&
            !File.Exists(Path.Combine(bundleDirectory, "laya-gguf-manifest.json")))
        {
            Assert.Inconclusive(
                $"No RLCD GGUF bundle is present at '{bundleDirectory}'. Pack or provide the bundle before running this integration.");
        }

        var endpoint = Environment.GetEnvironmentVariable("THEMIS_RLCD_GGUF_ENDPOINT") ??
                       Environment.GetEnvironmentVariable("THEMIS_LAYA_GGUF_ENDPOINT") ??
                       "http://localhost:8080/embedding";
        using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            using var probe = await httpClient.GetAsync(endpoint).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            Assert.Inconclusive($"No llama.cpp server is reachable at '{endpoint}': {exception.Message}");
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"RLCD GGUF model endpoint check failed: {exception.Message}");
            throw;
        }

        // Arrange
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new
            {
                subject = "Duplicate charge on invoice 4411",
                body = "We were billed twice for March. Please refund the duplicate."
            }),
            "Which team should handle this ticket?",
            new Dictionary<string, QuestionDefinition>
            {
                ["department"] = new(
                    QuestionType.Choice,
                    "Which team should handle this?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["billing"] = "invoices, payments, refunds",
                        ["technical"] = "bugs and outages",
                        ["sales"] = "pricing and product questions",
                        ["account_access"] = "login and profile changes"
                    }))
            });

        try
        {
            using var provider = new RlcdGgufDecisionInferenceProvider(
                httpClient,
                Options.Create(new RlcdGgufOptions
                {
                    BundleDirectory = bundleDirectory,
                    EmbeddingsEndpoint = new Uri(endpoint)
                }));
            // Act
            var response = await provider.InferAsync(request, "rl-agent").ConfigureAwait(false);

            // Assert
            Assert.HasCount(1, response.Answers);
            Assert.IsTrue(response.Answers["department"] is Themis.Common.Answers.ChoiceAnswer);
            Assert.IsGreaterThan(0, response.Usage.InputTokens);
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"RLCD GGUF model integration failed: {exception.Message}");
            throw;
        }
    }
}

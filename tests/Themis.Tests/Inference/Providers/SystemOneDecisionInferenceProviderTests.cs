using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Themis.Common;
using Themis.Core.Interfaces;
using Themis.Inference.Remote.SystemOne;

namespace Themis.Tests;

[TestClass]
public sealed class SystemOneDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenRequestCustomizerAddsVendorOptions_SendsCustomizedSystemOneBody()
    {
        string? requestBody = null;
        var services = new ServiceCollection();
        services.AddThemisSystemOneDecisionInference(protocol =>
            protocol.AddRequestCustomizer((_, _, body) =>
            {
                body["x_vendor"] = new JsonObject { ["explain"] = true };
            }))
            .ConfigureHttpClient((_, client) =>
            {
                client.BaseAddress = new Uri("https://inference.example/");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler(async (request, cancellationToken) =>
            {
                var content = request.Content
                    ?? throw new InvalidOperationException("The System One request body was not created.");
                requestBody = await content.ReadAsStringAsync(cancellationToken);
                return JsonResponse("""
                    {
                      "model": "model-v1",
                      "answers": {
                        "decision": { "type": "noul", "noul": 0.8 }
                      },
                      "usage": { "input_tokens": 10, "output_tokens": 0 }
                    }
                    """);
            }));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();

        await provider.InferAsync(CreateRequest(), "model-v1", CancellationToken.None);

        using var document = JsonDocument.Parse(
            requestBody ?? throw new InvalidOperationException("The System One request was not captured."));
        Assert.AreEqual(
            true,
            document.RootElement.GetProperty("x_vendor").GetProperty("explain").GetBoolean());
    }

    [TestMethod]
    public async Task InferAsync_WhenResponseCustomizerReadsVendorData_ReceivesRawResponseAndMappedResult()
    {
        JsonElement rawResponse = default;
        var services = new ServiceCollection();
        services.AddThemisSystemOneDecisionInference(protocol =>
            protocol.AddResponseCustomizer((_, _, raw, mapped) =>
            {
                rawResponse = raw;
                return mapped with { Model = $"custom-{mapped.Model}" };
            }))
            .ConfigureHttpClient((_, client) =>
            {
                client.BaseAddress = new Uri("https://inference.example/");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler((_, _) =>
                Task.FromResult(JsonResponse("""
                    {
                      "model": "model-v1",
                      "answers": {
                        "decision": { "type": "noul", "noul": 0.8 }
                      },
                      "usage": { "input_tokens": 10, "output_tokens": 0 },
                      "x_vendor": { "explanation": "The condition is satisfied." }
                    }
                    """))));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();

        var response = await provider.InferAsync(CreateRequest(), "model-v1", CancellationToken.None);

        Assert.AreEqual("custom-model-v1", response.Model);
        Assert.AreEqual(
            "The condition is satisfied.",
            rawResponse.GetProperty("x_vendor").GetProperty("explanation").GetString());
    }

    [TestMethod]
    public async Task InferAsync_WhenKeyedProvidersHaveDifferentCustomizers_UsesSelectedProtocolCustomization()
    {
        string? celerisRequest = null;
        string? otherRequest = null;
        var services = new ServiceCollection();
        services.AddThemisSystemOneDecisionInference(
                "celeris",
                protocol => protocol.AddRequestCustomizer((_, _, body) => body["x_provider"] = "celeris"))
            .ConfigureHttpClient((_, client) => client.BaseAddress = new Uri("https://celeris.example/"))
            .ConfigurePrimaryHttpMessageHandler(() => CreateCapturingHandler(body => celerisRequest = body));
        services.AddThemisSystemOneDecisionInference(
                "other",
                protocol => protocol.AddRequestCustomizer((_, _, body) => body["x_provider"] = "other"))
            .ConfigureHttpClient((_, client) => client.BaseAddress = new Uri("https://other.example/"))
            .ConfigurePrimaryHttpMessageHandler(() => CreateCapturingHandler(body => otherRequest = body));
        using var serviceProvider = services.BuildServiceProvider();
        var celerisProvider = serviceProvider.GetRequiredKeyedService<IDecisionInferenceProvider>("celeris");
        var otherProvider = serviceProvider.GetRequiredKeyedService<IDecisionInferenceProvider>("other");

        await celerisProvider.InferAsync(CreateRequest(), "model-v1", CancellationToken.None);
        await otherProvider.InferAsync(CreateRequest(), "model-v1", CancellationToken.None);

        using var celerisDocument = JsonDocument.Parse(
            celerisRequest ?? throw new InvalidOperationException("The Celeris request was not captured."));
        using var otherDocument = JsonDocument.Parse(
            otherRequest ?? throw new InvalidOperationException("The other request was not captured."));
        Assert.AreEqual("celeris", celerisDocument.RootElement.GetProperty("x_provider").GetString());
        Assert.AreEqual("other", otherDocument.RootElement.GetProperty("x_provider").GetString());
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Is this account verified?",
            new Dictionary<string, QuestionDefinition>
            {
                ["decision"] = new(QuestionType.Noul, "Is this account verified?")
            });

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static FixtureHandler CreateCapturingHandler(Action<string> capture) =>
        new(async (request, cancellationToken) =>
        {
            var content = request.Content
                ?? throw new InvalidOperationException("The System One request body was not created.");
            capture(await content.ReadAsStringAsync(cancellationToken));
            return JsonResponse("""
                {
                  "model": "model-v1",
                  "answers": {
                    "decision": { "type": "noul", "noul": 0.8 }
                  },
                  "usage": { "input_tokens": 10, "output_tokens": 0 }
                }
                """);
        });

    private sealed class FixtureHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}

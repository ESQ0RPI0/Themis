using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Remote.Http;

namespace Themis.Tests;

[TestClass]
public sealed class RemoteHttpDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenProtocolMapsSuccessfulResponse_ReturnsTypedResponse()
    {
        string? requestBody = null;
        var protocol = new FixtureProtocol();
        var services = new ServiceCollection();
        services.AddSingleton<IRemoteDecisionHttpProtocol>(protocol);
        services.AddThemisRemoteHttpDecisionInference<FixtureProtocol>()
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler(async (request, cancellationToken) =>
        {
            var content = request.Content
                ?? throw new InvalidOperationException("The remote HTTP request body was not created.");
            requestBody = await content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"model":"remote-v1"}""", Encoding.UTF8, "application/json")
            };
        }));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<Themis.Core.Interfaces.IDecisionInferenceProvider>();
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Choose a response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Noul, "Is this urgent?")
            });

        var response = await provider.InferAsync(request, "remote-v1", CancellationToken.None);

        Assert.AreEqual("remote-v1", response.Model);
        Assert.AreEqual("""{"model":"remote-v1"}""", requestBody);
        Assert.IsTrue(protocol.ResponseWasRead);
    }

    [TestMethod]
    public async Task InferAsync_WhenProviderIsKeyed_UsesKeyedProtocolAndClient()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddThemisRemoteHttpDecisionInference<FixtureProtocol>("secondary")
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler((_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"model":"remote-keyed"}""",
                        Encoding.UTF8,
                        "application/json")
                })));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredKeyedService<Themis.Core.Interfaces.IDecisionInferenceProvider>(
            "secondary");

        // Act
        var response = await provider.InferAsync(CreateRequest(), "remote-keyed", CancellationToken.None);

        // Assert
        Assert.AreEqual("remote-keyed", response.Model);
    }

    [TestMethod]
    public async Task InferAsync_WhenRemoteRequestTakesTime_ReportsEndToEndLatency()
    {
        using var httpClient = new HttpClient(new FixtureHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"model":"remote-v1"}""", Encoding.UTF8, "application/json")
            };
        }));
        var provider = new RemoteHttpDecisionInferenceProvider(httpClient, new FixtureProtocol());

        var response = await provider.InferAsync(CreateRequest(), "remote-v1", CancellationToken.None);

        Assert.IsTrue(response.Usage.LatencyMilliseconds >= 25);
    }

    [TestMethod]
    public async Task InferAsync_WhenServerReturnsError_ThrowsHttpRequestException()
    {
        using var httpClient = new HttpClient(new FixtureHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        var protocol = new FixtureProtocol();
        var provider = new RemoteHttpDecisionInferenceProvider(httpClient, protocol);
        var request = CreateRequest();

        await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => provider.InferAsync(request, "remote-v1", CancellationToken.None));

        Assert.IsFalse(protocol.ResponseWasRead);
    }

    [TestMethod]
    public async Task InferAsync_WhenHttpSendIsCancelled_PropagatesCancellation()
    {
        using var cancellationSource = new CancellationTokenSource();
        using var httpClient = new HttpClient(new FixtureHandler((_, token) =>
            Task.FromCanceled<HttpResponseMessage>(token)));
        var provider = new RemoteHttpDecisionInferenceProvider(httpClient, new FixtureProtocol());
        var request = CreateRequest();
        cancellationSource.Cancel();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => provider.InferAsync(request, "remote-v1", cancellationSource.Token));
    }

    [TestMethod]
    public void AddThemisRemoteHttpDecisionInference_WhenClientIsRegistered_DisablesAutomaticRedirects()
    {
        // Arrange
        var capture = new PrimaryHandlerCapture();
        var services = new ServiceCollection();
        services.AddSingleton<IHttpMessageHandlerBuilderFilter>(capture);
        services.AddThemisRemoteHttpDecisionInference<FixtureProtocol>();
        using var serviceProvider = services.BuildServiceProvider();
        var factory = serviceProvider.GetRequiredService<IHttpMessageHandlerFactory>();

        // Act
        using var handler = factory.CreateHandler(RemoteHttpDecisionInferenceProvider.HttpClientName);

        // Assert
        var primaryHandler = capture.GetPrimaryHandler(
            RemoteHttpDecisionInferenceProvider.HttpClientName);
        Assert.IsInstanceOfType<HttpClientHandler>(primaryHandler);
        Assert.IsFalse(((HttpClientHandler)primaryHandler).AllowAutoRedirect);
    }

    [TestMethod]
    public void AddThemisRemoteHttpDecisionInference_WhenKeyedClientIsRegistered_DisablesAutomaticRedirects()
    {
        // Arrange
        var capture = new PrimaryHandlerCapture();
        var services = new ServiceCollection();
        services.AddSingleton<IHttpMessageHandlerBuilderFilter>(capture);
        services.AddThemisRemoteHttpDecisionInference<FixtureProtocol>("secondary");
        using var serviceProvider = services.BuildServiceProvider();
        var factory = serviceProvider.GetRequiredService<IHttpMessageHandlerFactory>();
        var clientName = $"{RemoteHttpDecisionInferenceProvider.HttpClientName}:secondary";

        // Act
        using var handler = factory.CreateHandler(clientName);

        // Assert
        var primaryHandler = capture.GetPrimaryHandler(clientName);
        Assert.IsInstanceOfType<HttpClientHandler>(primaryHandler);
        Assert.IsFalse(((HttpClientHandler)primaryHandler).AllowAutoRedirect);
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Choose a response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Noul, "Is this urgent?")
            });

    private sealed class FixtureProtocol : IRemoteDecisionHttpProtocol
    {
        public bool ResponseWasRead { get; private set; }

        public HttpRequestMessage CreateRequest(DecisionRequest request, string model) =>
            new(HttpMethod.Post, "https://remote.example/infer")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { model }))
            };

        public async Task<DecisionResponse> ReadResponseAsync(
            DecisionRequest request,
            string model,
            HttpResponseMessage response,
            CancellationToken cancellationToken = default)
        {
            ResponseWasRead = true;
            using var document = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken));
            return new DecisionResponse(
                new Dictionary<string, DecisionAnswer>(),
                document.RootElement.GetProperty("model").GetString() ?? model,
                new DecisionUsage(0, request.Questions.Count));
        }
    }

    private sealed class FixtureHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class PrimaryHandlerCapture : IHttpMessageHandlerBuilderFilter
    {
        private readonly Dictionary<string, HttpMessageHandler> _primaryHandlers =
            new(StringComparer.Ordinal);

        public HttpMessageHandler GetPrimaryHandler(string name) =>
            _primaryHandlers[name];

        public Action<HttpMessageHandlerBuilder> Configure(
            Action<HttpMessageHandlerBuilder> next) => builder =>
        {
            next(builder);
            var name = builder.Name
                ?? throw new InvalidOperationException("HTTP message handler builder name is required.");
            _primaryHandlers[name] = builder.PrimaryHandler;
        };
    }
}

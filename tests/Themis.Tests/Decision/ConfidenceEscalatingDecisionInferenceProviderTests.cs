using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Tests;

[TestClass]
public sealed class ConfidenceEscalatingDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenConfiguredAnswerIsUncertain_EscalatesSameRequest()
    {
        // Arrange
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { account = "A-1" }),
            "Choose a route.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Choice, "Choose a route.")
            },
            extras: JsonSerializer.SerializeToElement(new { tenant = "sample" }));
        var primary = new StubDecisionProvider(CreateResponse("primary", 0.2));
        var escalation = new StubDecisionProvider(CreateResponse("secondary", 0.95));
        var services = new ServiceCollection();
        services.AddThemisKeyedDecisionInferenceProvider("primary", _ => primary);
        services.AddThemisKeyedDecisionInferenceProvider("escalation", _ => escalation);
        services.AddThemisConfidenceEscalationProvider(
            "combined",
            "primary",
            "escalation",
            CreateOptions());
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredKeyedService<IDecisionInferenceProvider>("combined");

        // Act
        var result = await provider.InferAsync(request, "fast-model", CancellationToken.None);

        // Assert
        Assert.AreSame(request, primary.Request);
        Assert.AreSame(request, escalation.Request);
        Assert.AreEqual("fast-model", primary.Model);
        Assert.AreEqual("review-model", escalation.Model);
        Assert.AreEqual("secondary", result.Model);
    }

    [TestMethod]
    public async Task InferAsync_WhenPrimaryProviderFails_PropagatesFailureWithoutEscalating()
    {
        // Arrange
        var failure = new InvalidOperationException("primary failed");
        var primary = new StubDecisionProvider(failure);
        var escalation = new StubDecisionProvider(CreateResponse("secondary", 0.95));
        var services = new ServiceCollection();
        services.AddThemisKeyedDecisionInferenceProvider("primary", _ => primary);
        services.AddThemisKeyedDecisionInferenceProvider("escalation", _ => escalation);
        services.AddThemisConfidenceEscalationProvider(
            "combined",
            "primary",
            "escalation",
            CreateOptions());
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredKeyedService<IDecisionInferenceProvider>("combined");

        // Act
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => provider.InferAsync(CreateRequest(), "fast-model", CancellationToken.None));

        // Assert
        Assert.AreSame(failure, actual);
        Assert.IsNull(escalation.Request);
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { account = "A-1" }),
            "Choose a route.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Choice, "Choose a route.")
            });

    private static DecisionResponse CreateResponse(string model, double confidence) =>
        new(
            new Dictionary<string, DecisionAnswer>
            {
                ["route"] = new ChoiceAnswer(
                    "billing",
                    new Dictionary<string, double> { ["billing"] = confidence, ["support"] = 1 - confidence },
                    confidence)
            },
            model,
            new(0, 1));

    private static ConfidenceEscalationOptions CreateOptions() =>
        new()
        {
            EscalationModel = "review-model",
            QuestionThresholds = new Dictionary<string, double> { ["route"] = 0.8 },
            MaximumHops = 2,
            MaximumConcurrency = 1
        };

    private sealed class StubDecisionProvider(object responseOrException) : IDecisionInferenceProvider
    {
        public DecisionRequest? Request { get; private set; }

        public string? Model { get; private set; }

        public Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default)
        {
            Request = request;
            Model = model;
            if (responseOrException is Exception exception)
                throw exception;
            if (responseOrException is not DecisionResponse response)
                throw new InvalidOperationException("A response or exception is required.");
            return Task.FromResult(response);
        }
    }
}

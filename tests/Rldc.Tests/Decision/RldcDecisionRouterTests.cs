using System.Text.Json;
using Rldc.Common;
using Rldc.Core;
using Rldc.Tests.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class RldcDecisionRouterTests
{
    [TestMethod]
    public async Task PredictAsync_WithTypedQuestions_ReturnsAllAnswerVariants()
    {
        // Arrange
        var provider = new TestDecisionInferenceProvider();
        var router = new RldcDecisionRouter(provider);
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { customer = "Mina", issue = "duplicate March invoice" }),
            "How should the support team resolve Mina's duplicate March invoice?",
            new Dictionary<string, QuestionDefinition>
            {
                ["department"] = new(
                    QuestionType.Choice,
                    "Which team should own the follow-up?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["billing"] = "payment corrections and refunds",
                        ["account_support"] = "account access and profile changes",
                        ["technical_support"] = "product defects and outages",
                        ["customer_care"] = "follow-up and retention"
                    })),
                ["urgency"] = new(
                    QuestionType.Score,
                    "How urgently should the team respond?",
                    JsonSerializer.SerializeToElement(new[] { "routine", "soon", "urgent", "critical" })),
                ["churn"] = new(QuestionType.Noul, "Is the customer likely to cancel after this billing issue?")
            });

        // Act
        var result = await router.PredictAsync(request, CancellationToken.None);

        // Assert
        Assert.HasCount(3, result.Answers);
        Assert.AreEqual("english", result.Model);
    }

    [TestMethod]
    public async Task PredictAsync_WhenSingleModelIdIsRouterAlias_PreservesManifestModelId()
    {
        // Arrange
        var router = new RldcDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions("en")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { customer = "Mina", request = "billing update" }),
            "How should the customer receive the billing update?",
            new Dictionary<string, QuestionDefinition>
            {
                ["decision"] = new(
                    QuestionType.Choice,
                    "Choose a contact method.",
                    JsonSerializer.SerializeToElement(
                        new[] { "email", "phone call", "text message", "scheduled appointment" }))
            });

        // Act
        var response = await router.PredictAsync(request, CancellationToken.None);

        // Assert
        Assert.AreEqual("en", response.Model);
    }

    [TestMethod]
    public void Preload_WhenSingleModelProviderUsesDefaultModelOnly()
    {
        // Arrange
        var router = new RldcDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions("vendor-model")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });

        // Act
        var loaded = router.Preload();

        // Assert
        CollectionAssert.AreEqual(
            new[] { "vendor-model" },
            loaded.Select(agent => agent.Model).ToArray());
    }

    [TestMethod]
    public void Route_WithExplicitModel_WinsOverTaskAndLanguage()
    {
        // Arrange
        var router = new RldcDecisionRouter(new TestDecisionInferenceProvider());
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("Привет"),
            "What decision should be made about this message?",
            new Dictionary<string, QuestionDefinition>(),
            "multi",
            "typed_decisions",
            "en");

        // Act
        var result = router.Route(request);

        // Assert
        Assert.AreEqual("multilingual", result.Model);
    }

    [TestMethod]
    public async Task Load_WhenRequestedConcurrently_ReturnsOneCachedAgent()
    {
        // Arrange
        var router = new RldcDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions(MaxLoaded: 4));

        // Act
        var agents = await Task.WhenAll(
            Enumerable.Range(0, 64)
                .Select(_ => Task.Run(() => router.Load("english"))));

        // Assert
        Assert.IsTrue(agents.All(agent => ReferenceEquals(agents[0], agent)));
        CollectionAssert.AreEqual(new[] { "english" }, router.Loaded.ToArray());
    }
}

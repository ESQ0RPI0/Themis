using System.Text.Json;
using Rldc.Common;
using Rldc.Core;
using Rldc.Tests.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class DecisionRouterTests
{
    [TestMethod]
    public async Task PredictAsync_WithTypedQuestions_ReturnsAllAnswerVariants()
    {
        var provider = new TestDecisionInferenceProvider();
        var router = new DecisionRouter(provider);
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("A duplicate invoice may cause churn."),
            "What typed decisions should be made about this customer state?",
            new Dictionary<string, QuestionDefinition>
            {
                ["department"] = new(QuestionType.Choice, "Which department?", JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["billing"] = "payments", ["support"] = "help" })),
                ["urgency"] = new(QuestionType.Score, "How urgent?", JsonSerializer.SerializeToElement(new[] { "low", "high" })),
                ["churn"] = new(QuestionType.Noul, "Will the customer leave?")
            });

        var result = await router.PredictAsync(request, CancellationToken.None);

        Assert.HasCount(3, result.Answers);
        Assert.AreEqual("english", result.Model);
    }

    [TestMethod]
    public async Task PredictAsync_WhenSingleModelIdIsRouterAlias_PreservesManifestModelId()
    {
        var router = new DecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions("en")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("An English request."),
            "Choose an answer.",
            new Dictionary<string, QuestionDefinition>
            {
                ["decision"] = new(QuestionType.Choice, "Which answer?", JsonSerializer.SerializeToElement(new[] { "yes", "no" }))
            });

        var response = await router.PredictAsync(request, CancellationToken.None);

        Assert.AreEqual("en", response.Model);
    }

    [TestMethod]
    public void Preload_WhenSingleModelProviderUsesDefaultModelOnly()
    {
        var router = new DecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions("vendor-model")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });

        var loaded = router.Preload();

        CollectionAssert.AreEqual(new[] { "vendor-model" }, loaded.Select(agent => agent.Model).ToArray());
    }

    [TestMethod]
    public void Route_WithExplicitModel_WinsOverTaskAndLanguage()
    {
        var router = new DecisionRouter(new TestDecisionInferenceProvider());
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("Привет"),
            "What decision should be made about this message?",
            new Dictionary<string, QuestionDefinition>(),
            "multi",
            "typed_decisions",
            "en");

        var result = router.Route(request);

        Assert.AreEqual("multilingual", result.Model);
    }

    [TestMethod]
    public async Task Load_WhenRequestedConcurrently_ReturnsOneCachedAgent()
    {
        var router = new DecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions(MaxLoaded: 4));

        var agents = await Task.WhenAll(
            Enumerable.Range(0, 64)
                .Select(_ => Task.Run(() => router.Load("english"))));

        Assert.IsTrue(agents.All(agent => ReferenceEquals(agents[0], agent)));
        CollectionAssert.AreEqual(new[] { "english" }, router.Loaded.ToArray());
    }
}

using System.Text.Json;
using Rldc.Common;
using Rldc.Core;

namespace Rldc.Tests;

[TestClass]
public sealed class DecisionRouterTests
{
    [TestMethod]
    public async Task PredictAsync_WithTypedQuestions_ReturnsAllAnswerVariants()
    {
        var provider = new DeterministicDecisionInferenceProvider();
        var router = new DecisionRouter(provider);
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("A duplicate invoice may cause churn."),
            new Dictionary<string, QuestionDefinition>
            {
                ["department"] = new(QuestionType.Choice, "Which department?", JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["billing"] = "payments", ["support"] = "help" })),
                ["urgency"] = new(QuestionType.Score, "How urgent?", JsonSerializer.SerializeToElement(new[] { "low", "high" })),
                ["churn"] = new(QuestionType.Noul, "Will the customer leave?")
            });

        var result = await router.PredictAsync(request, CancellationToken.None);

        Assert.AreEqual(3, result.Answers.Count);
        Assert.AreEqual("english", result.Model);
    }

    [TestMethod]
    public void Route_WithExplicitModel_WinsOverTaskAndLanguage()
    {
        var router = new DecisionRouter(new DeterministicDecisionInferenceProvider());
        var request = new DecisionRequest(JsonSerializer.SerializeToElement("Привет"), new Dictionary<string, QuestionDefinition>(), "multi", "typed_decisions", "en");

        var result = router.Route(request);

        Assert.AreEqual("multilingual", result.Model);
    }
}

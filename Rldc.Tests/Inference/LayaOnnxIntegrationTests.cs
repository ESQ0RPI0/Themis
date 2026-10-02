using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Tests.Fixtures;
using System.Text.Json;

namespace Rldc.Tests.Inference;

[TestClass]
[DoNotParallelize]
public sealed class LayaOnnxIntegrationTests
{
    private OnnxIntegrationTestFixture _fixture = null!;

    [TestInitialize]
    public void SetUp() => _fixture = OnnxIntegrationTestFixture.SetUp();

    [AssemblyCleanup]
    public static void TearDown() => OnnxIntegrationTestFixture.TearDown();

    [TestMethod]
    public async Task InferAsync_WhenPreparedSevenReasonsBundleIsAvailable_ReturnsAllTypedAnswers()
    {
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { text = "integration fixture" }),
            "What typed decisions should be made about this integration state?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonSerializer.SerializeToElement(new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonSerializer.SerializeToElement(new[] { "weak", "strong" })),
                ["noul"] = new(
                    QuestionType.Noul,
                    "Does the statement hold?",
                    default)
            });

        var response = await _fixture.InferAsync(request);

        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
    }
}

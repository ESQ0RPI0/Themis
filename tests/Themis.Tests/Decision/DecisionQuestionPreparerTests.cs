using System.Text.Json;
using Themis.Common;

namespace Themis.Tests.Decision;

[TestClass]
public sealed class DecisionQuestionPreparerTests
{
    [TestMethod]
    public void PrepareQuestions_WhenChoiceCriteriaAreValid_ReturnsLabels()
    {
        var request = CreateRequest(
            QuestionType.Choice,
            JsonSerializer.SerializeToElement(new
            {
                approve = (string?)null,
                review = "needs manual review"
            }));

        var result = DecisionQuestionPreparer.PrepareQuestions(request);

        CollectionAssert.AreEqual(new[] { "approve", "review" }, result["question"].Labels.ToArray());
    }

    [TestMethod]
    public void PrepareQuestions_WhenScoreCriteriaAreAnArray_ReturnsLabels()
    {
        var request = CreateRequest(
            QuestionType.Score,
            JsonSerializer.SerializeToElement(new[] { "low", "high" }));

        var result = DecisionQuestionPreparer.PrepareQuestions(request);

        CollectionAssert.AreEqual(new[] { "low", "high" }, result["question"].Labels.ToArray());
    }

    [TestMethod]
    public void PrepareQuestions_WhenScoreCriteriaAreAnObject_ReturnsCriterionNames()
    {
        var request = CreateRequest(
            QuestionType.Score,
            JsonSerializer.SerializeToElement(new
            {
                low = (string?)null,
                high = "requires immediate action"
            }));

        var result = DecisionQuestionPreparer.PrepareQuestions(request);

        CollectionAssert.AreEqual(new[] { "low", "high" }, result["question"].Labels.ToArray());
    }

    [TestMethod]
    public void PrepareQuestions_WhenNoulCriteriaAreUndefined_ReturnsNoulQuestion()
    {
        var request = CreateRequest(QuestionType.Noul, default);

        var result = DecisionQuestionPreparer.PrepareQuestions(request);

        Assert.AreEqual(QuestionType.Noul, result["question"].Type);
    }

    [TestMethod]
    public void PrepareQuestions_WhenNoulCriteriaAreValid_DoesNotAddLabels()
    {
        var request = CreateRequest(
            QuestionType.Noul,
            JsonSerializer.SerializeToElement(new
            {
                @false = "statement is false",
                @true = "statement is true"
            }));

        var result = DecisionQuestionPreparer.PrepareQuestions(request);

        Assert.AreEqual(0, result["question"].Labels.Count);
    }

    [TestMethod]
    [DataRow("""["only one"]""")]
    [DataRow("""{"first":"one","second":1}""")]
    public void PrepareQuestions_WhenChoiceCriteriaAreInvalid_ThrowsInvalidDataException(string criteriaJson)
    {
        var request = CreateRequest(
            QuestionType.Choice,
            JsonSerializer.Deserialize<JsonElement>(criteriaJson));

        Assert.ThrowsExactly<InvalidDataException>(
            () => DecisionQuestionPreparer.PrepareQuestions(request));
    }

    [TestMethod]
    [DataRow("""["same","same"]""")]
    [DataRow("""{"only":"one"}""")]
    [DataRow("""{"first":1,"second":"two"}""")]
    public void PrepareQuestions_WhenScoreCriteriaAreInvalid_ThrowsInvalidDataException(string criteriaJson)
    {
        var request = CreateRequest(
            QuestionType.Score,
            JsonSerializer.Deserialize<JsonElement>(criteriaJson));

        Assert.ThrowsExactly<InvalidDataException>(
            () => DecisionQuestionPreparer.PrepareQuestions(request));
    }

    [TestMethod]
    [DataRow("""[]""")]
    [DataRow("""{"unknown":"not supported"}""")]
    [DataRow("""{"false":null,"true":"statement is true"}""")]
    public void PrepareQuestions_WhenNoulCriteriaAreInvalid_ThrowsInvalidDataException(string criteriaJson)
    {
        var request = CreateRequest(
            QuestionType.Noul,
            JsonSerializer.Deserialize<JsonElement>(criteriaJson));

        Assert.ThrowsExactly<InvalidDataException>(
            () => DecisionQuestionPreparer.PrepareQuestions(request));
    }

    private static DecisionRequest CreateRequest(QuestionType questionType, JsonElement criteria) =>
        new(
            JsonSerializer.SerializeToElement(new { customer = "Mina" }),
            "What should happen?",
            new Dictionary<string, QuestionDefinition>
            {
                ["question"] = new(questionType, "Evaluate the state.", criteria)
            });
}

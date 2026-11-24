using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;

namespace Themis.Tests;

[TestClass]
public sealed class DecisionRequestTests
{
    [TestMethod]
    public void Constructor_WhenExtrasAreNotAnObject_ThrowsArgumentException()
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        using var extras = JsonDocument.Parse("""["not", "an", "object"]""");

        var exception = Assert.ThrowsExactly<ArgumentException>(() =>
            CreateRequest(state.RootElement.Clone(), extras.RootElement.Clone()));

        StringAssert.Contains(exception.Message, "JSON object or null");
    }

    [TestMethod]
    public void Constructor_WhenThemisExtrasNamespaceIsNotAnObject_ThrowsArgumentException()
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        using var extras = JsonDocument.Parse("""{"themis":["invalid"]}""");

        var exception = Assert.ThrowsExactly<ArgumentException>(() =>
            CreateRequest(state.RootElement.Clone(), extras.RootElement.Clone()));

        StringAssert.Contains(exception.Message, "reserved 'themis' extras namespace");
    }

    [TestMethod]
    public void Constructor_WhenExtrasAreValid_PreservesTheExtrasPayload()
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        using var extras = JsonDocument.Parse("""{"application":{"caseId":"case-42"}}""");

        var request = CreateRequest(state.RootElement.Clone(), extras.RootElement.Clone());
        var serialized = JsonSerializer.Serialize(request);
        using var serializedRequest = JsonDocument.Parse(serialized);

        Assert.AreEqual(
            "case-42",
            request.Extras?.GetProperty("application").GetProperty("caseId").GetString());
        Assert.AreEqual(
            "case-42",
            serializedRequest.RootElement.GetProperty("extras")
                .GetProperty("application")
                .GetProperty("caseId")
                .GetString());
    }

    private static DecisionRequest CreateRequest(JsonElement state, JsonElement? extras = null) =>
        new(
            state,
            "What should happen?",
            new Dictionary<string, QuestionDefinition>
            {
                ["answer"] = new(
                    QuestionType.Noul,
                    "Does the customer need follow-up?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>()))
            },
            extras: extras);
}

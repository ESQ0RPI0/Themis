using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;

namespace Themis.Tests;

[TestClass]
public sealed class DecisionRequestStateProjectionTests
{
    [TestMethod]
    public void ToModelInputJson_WhenExtrasAreMissing_PreservesStringState()
    {
        using var state = JsonDocument.Parse("\"customer details\"");
        var request = CreateRequest(state.RootElement.Clone());

        var projected = DecisionRequestStateProjection.ToModelInputJson(request);

        Assert.AreEqual("customer details", projected);
    }

    [TestMethod]
    public void ToModelInputJson_WhenOnlyPreviousResultsArePresent_UsesStateAndExtrasEnvelope()
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        using var extras = JsonDocument.Parse("""{"themis":{"currentResults":[{"type":"choice"}]}}""");
        var request = CreateRequest(state.RootElement.Clone(), extras.RootElement.Clone());

        var projected = DecisionRequestStateProjection.ToModelInputJson(request);

        using var projectedDocument = JsonDocument.Parse(projected);
        Assert.AreEqual("Mina", projectedDocument.RootElement.GetProperty("state").GetProperty("customer").GetString());
        Assert.AreEqual(
            "choice",
            projectedDocument.RootElement.GetProperty("extras")
                .GetProperty("themis")
                .GetProperty("currentResults")[0]
                .GetProperty("type")
                .GetString());
        Assert.IsFalse(projectedDocument.RootElement.TryGetProperty("currentResults", out _));
    }

    [TestMethod]
    public void ToModelInputJson_WhenApplicationExtrasArePresent_UsesExtensibleExtrasEnvelope()
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        using var extras = JsonDocument.Parse(
            """{"application":{"correlationId":"case-42"},"themis":{"currentResults":[]}}""");
        var request = CreateRequest(state.RootElement.Clone(), extras.RootElement.Clone());

        var projected = DecisionRequestStateProjection.ToModelInputJson(request);

        using var projectedDocument = JsonDocument.Parse(projected);
        Assert.AreEqual("Mina", projectedDocument.RootElement.GetProperty("state").GetProperty("customer").GetString());
        Assert.AreEqual(
            "case-42",
            projectedDocument.RootElement.GetProperty("extras")
                .GetProperty("application")
                .GetProperty("correlationId")
                .GetString());
        Assert.AreEqual(
            0,
            projectedDocument.RootElement.GetProperty("extras")
                .GetProperty("themis")
                .GetProperty("currentResults")
                .GetArrayLength());
    }

    private static DecisionRequest CreateRequest(JsonElement state, JsonElement? extras = null) =>
        new(
            state,
            "What should happen?",
            new Dictionary<string, QuestionDefinition>
            {
                ["answer"] = new(QuestionType.Noul, "Does the customer need follow-up?")
            },
            extras: extras);
}

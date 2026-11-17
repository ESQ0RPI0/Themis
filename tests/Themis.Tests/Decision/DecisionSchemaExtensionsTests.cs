using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Common.Interfaces;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Tests;

[TestClass]
public sealed class DecisionSchemaExtensionsTests
{
    [TestMethod]
    public async Task PredictSchemaAsync_WhenContextSelectsProviderAndModel_UsesExistingRoutedContract()
    {
        // Arrange
        var provider = new SchemaTestProvider();
        var router = new ThemisDecisionRouter(
            provider,
            new DecisionRouterOptions("default-model")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });
        var context = new DecisionSchemaContext<TicketState>(
            new TicketState("T-1"),
            Model: "triage-model",
            Task: "support",
            Language: "en",
            Extras: new { tenant = "sample" });

        // Act
        var result = await router.PredictSchemaAsync<TicketTriage, TicketState>(context, CancellationToken.None);

        // Assert
        Assert.AreEqual("billing", result.Department);
        Assert.AreEqual("triage-model", provider.Model);
        Assert.AreEqual("support", provider.Request?.Task);
        Assert.AreEqual("en", provider.Request?.Language);
        Assert.AreEqual("T-1", provider.Request?.State.GetProperty("ticket").GetString());
        Assert.IsNotNull(provider.Request?.Extras);
    }

    [TestMethod]
    public async Task PredictSchemaAsync_WhenContextSelectsProviderKey_UsesThatProvider()
    {
        // Arrange
        var keyedProvider = new SchemaTestProvider();
        var services = new ServiceCollection();
        services.AddThemisKeyedDecisionInferenceProvider("typed", _ => keyedProvider);
        services.AddThemisDecisionRouter(new DecisionRouterOptions("default-model")
        {
            RouteUnspecifiedRequestsToDefaultModel = true
        });
        using var serviceProvider = services.BuildServiceProvider();
        var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();
        var context = new DecisionSchemaContext<TicketState>(
            new TicketState("T-2"),
            ProviderKey: "typed");

        // Act
        var result = await router.PredictSchemaAsync<TicketTriage, TicketState>(context, CancellationToken.None);

        // Assert
        Assert.AreEqual("billing", result.Department);
        Assert.IsNotNull(keyedProvider.Request);
    }

    [TestMethod]
    public async Task PredictSchemaAsync_WhenJsonWrapperIsSupplied_UsesItForTypedInputSerialization()
    {
        // Arrange
        var provider = new SchemaTestProvider();
        var router = new ThemisDecisionRouter(provider);
        var jsonWrapper = new RecordingJsonWrapper();
        var context = new DecisionSchemaContext<TicketState>(new TicketState("T-3"));

        // Act
        _ = await router.PredictSchemaAsync<TicketTriage, TicketState>(
            context,
            jsonWrapper,
            CancellationToken.None);

        // Assert
        Assert.AreEqual(1, jsonWrapper.SerializationCount);
        Assert.AreEqual("T-3", provider.Request?.State.GetProperty("Ticket").GetString());
    }

    [TestMethod]
    public async Task PredictSchemaAsync_WhenJsonDefaultsAreSelected_UsesThemForTypedInputSerialization()
    {
        // Arrange
        var provider = new SchemaTestProvider();
        var router = new ThemisDecisionRouter(provider);
        var context = new DecisionSchemaContext<TicketState>(new TicketState("T-4"));

        // Act
        _ = await router.PredictSchemaAsync<TicketTriage, TicketState>(
            context,
            jsonSerializerDefaults: JsonSerializerDefaults.General);

        // Assert
        Assert.AreEqual("T-4", provider.Request?.State.GetProperty("Ticket").GetString());
    }

    [TestMethod]
    public void FromCriteria_WhenJsonWrapperIsSupplied_UsesItsSerializationSettings()
    {
        // Arrange
        var jsonWrapper = new RecordingJsonWrapper();

        // Act
        var definition = QuestionDefinition.FromCriteria(
            QuestionType.Choice,
            "Choose a support team.",
            new TicketCriteria("billing"),
            jsonWrapper);

        // Assert
        Assert.AreEqual("billing", definition.Criteria.GetProperty("Team").GetString());
    }

    [TestMethod]
    public void FromCriteria_WhenJsonDefaultsAreSelected_UsesThemForCriteriaSerialization()
    {
        // Act
        var definition = QuestionDefinition.FromCriteria(
            QuestionType.Choice,
            "Choose a support team.",
            new TicketCriteria("billing"),
            jsonSerializerDefaults: JsonSerializerDefaults.General);

        // Assert
        Assert.AreEqual("billing", definition.Criteria.GetProperty("Team").GetString());
    }

    [TestMethod]
    public void GetRequiredAnswer_WhenAnswerIsMissing_ThrowsThemisMappingException()
    {
        // Arrange
        var response = new DecisionResponse(
            new Dictionary<string, DecisionAnswer>(),
            "model",
            new(0, 0));

        // Act
        var exception = Assert.ThrowsExactly<ThemisMappingException>(
            () => response.GetRequiredAnswer<ChoiceAnswer>("department"));

        // Assert
        StringAssert.Contains(exception.Message, "department");
    }

    [TestMethod]
    public void GetRequiredAnswer_WhenAnswerKindIsUnexpected_ThrowsThemisMappingException()
    {
        // Arrange
        var response = new DecisionResponse(
            new Dictionary<string, DecisionAnswer>
            {
                ["department"] = new NoulAnswer(1, 0.9, 0.9)
            },
            "model",
            new(0, 0));

        // Act
        var exception = Assert.ThrowsExactly<ThemisMappingException>(
            () => response.GetRequiredAnswer<ChoiceAnswer>("department"));

        // Assert
        StringAssert.Contains(exception.Message, "expected ChoiceAnswer");
    }

    private sealed record TicketState(string Ticket);

    private sealed record TicketCriteria(string Team);

    private sealed record TicketTriage(string Department) : IDecisionSchema<TicketTriage, TicketState>
    {
        public static string CentralQuestion => "How should this ticket be routed?";

        public static IReadOnlyDictionary<string, QuestionDefinition> Questions { get; } =
            new Dictionary<string, QuestionDefinition>
            {
                ["department"] = QuestionDefinition.FromCriteria(
                    QuestionType.Choice,
                    "Choose a support team.",
                    new { billing = "payments", support = "technical issues" })
            };

        public static TicketTriage MapResponse(DecisionResponse response) =>
            new(response.GetRequiredAnswer<ChoiceAnswer>("department").Choice);
    }

    private sealed class SchemaTestProvider : IDecisionInferenceProvider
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
            DecisionResponse response = new(
                new Dictionary<string, DecisionAnswer>
                {
                    ["department"] = new ChoiceAnswer(
                        "billing",
                        new Dictionary<string, double> { ["billing"] = 1 },
                        1)
                },
                model,
                new(0, 0));
            return Task.FromResult(response);
        }
    }

    private sealed class RecordingJsonWrapper : IJsonWrapper
    {
        public int SerializationCount { get; private set; }

        public string Serialize<T>(T value)
        {
            SerializationCount++;
            return JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.General));
        }

        public T Deserialize<T>(string json) =>
            JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions(JsonSerializerDefaults.General))
            ?? throw new JsonException($"JSON could not be deserialized as {typeof(T).Name}.");
    }
}

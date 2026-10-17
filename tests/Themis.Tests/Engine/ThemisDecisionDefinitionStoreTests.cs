using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Engine.Extensions;
using Themis.Engine.Mapping;
using Themis.Engine.Storage;

namespace Themis.Tests;

[TestClass]
[TestCategory("EngineIntegration")]
public sealed class ThemisDecisionDefinitionStoreTests
{
    [TestMethod]
    public async Task GetAsync_AfterAddUpdateAndDelete_PersistsDefinitionsAsJson()
    {
        // Arrange
        var directoryPath = Path.Combine(
            Path.GetTempPath(),
            $"themis-decision-store-{Guid.NewGuid():N}");
        using var provider = new ServiceCollection()
            .AddThemisEngine()
            .BuildServiceProvider();
        var store = new JsonFileThemisDecisionDefinitionStore(
            Path.Combine(directoryPath, "decisions.json"),
            provider.GetRequiredService<Themis.Common.Interfaces.IJsonWrapper>());
        var definition = new ThemisDecisionDefinition(
            "Themis.Tests.Vehicle",
            "cars.under50k",
            "price-check",
            "Price",
            "Is this vehicle under the budget?",
            new Dictionary<string, QuestionDefinition>
            {
                ["answer"] = new(
                    QuestionType.Choice,
                    "Select the budget status.",
                    JsonSerializer.SerializeToElement(new[] { "yes", "no" }))
            },
            "answer");

        try
        {
            // Act
            await store.AddAsync(definition, CancellationToken.None);
            var added = await store.GetAsync("Themis.Tests.Vehicle", "cars.under50k", CancellationToken.None);
            var updatedDefinition = new ThemisDecisionDefinition(
                definition.InputType,
                definition.MappingKey,
                definition.DecisionKey,
                definition.MemberName,
                "Is this vehicle within the budget?",
                definition.Questions,
                definition.AnswerKey);
            await store.UpdateAsync(updatedDefinition, CancellationToken.None);
            var updated = await store.GetAsync("Themis.Tests.Vehicle", "cars.under50k", CancellationToken.None);
            var deleted = await store.DeleteAsync(
                "Themis.Tests.Vehicle",
                "cars.under50k",
                "price-check",
                CancellationToken.None);
            var afterDelete = await store.GetAsync("Themis.Tests.Vehicle", "cars.under50k", CancellationToken.None);

            // Assert
            Assert.AreEqual("Is this vehicle under the budget?", added.Single().CentralQuestion);
            Assert.AreEqual("Is this vehicle within the budget?", updated.Single().CentralQuestion);
            Assert.AreEqual(true, deleted);
            Assert.AreEqual(0, afterDelete.Count);
        }
        finally
        {
            if (Directory.Exists(directoryPath))
                Directory.Delete(directoryPath, recursive: true);
        }
    }
}

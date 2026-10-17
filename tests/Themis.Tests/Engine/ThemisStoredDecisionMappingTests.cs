using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Attributes;
using Themis.Common.Requests;
using Themis.Core.Interfaces;
using Themis.Engine;
using Themis.Engine.Extensions;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;
using Themis.Tests.Models;

namespace Themis.Tests;

[TestClass]
[TestCategory("EngineUnit")]
public sealed class ThemisStoredDecisionMappingTests
{
    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenStoredDefinitionsAreEnabled_AddsDecisionWithCurrentInputContext()
    {
        // Arrange
        var store = new InMemoryDecisionDefinitionStore(
        [
            CreateDefinition(nameof(VehicleInput.Name), "stored-description")
        ]);
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("accepted", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(store, inference);
        provider.GetRequiredService<IThemisMapper<VehicleInput>>()
            .CreateMap("vehicle-review")
            .ForMember(input => input.Name)
            .Map((input, name, _) => CreateContract(
                new { vehicleName = name },
                "Which category fits this vehicle?"))
            .Complete();

        // Act
        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(
                new VehicleInput("sedan", "family transport"),
                "vehicle-review"));

        // Assert
        Assert.AreEqual(2, result.Mappings.Count);
        Assert.AreEqual(2, inference.Requests.Count);
        var storedRequest = inference.Requests[1];
        var extras = storedRequest.Extras
            ?? throw new InvalidOperationException("Stored decision request did not contain extras.");
        Assert.AreEqual("Is this description useful?", storedRequest.CentralQuestion);
        Assert.AreEqual("family transport", extras
            .GetProperty("context").GetProperty("description").GetString());
        Assert.AreEqual(1, extras
            .GetProperty("rldc").GetProperty("currentResults").GetArrayLength());
        Assert.AreEqual(nameof(VehicleInput.Name), result.Mappings[1].Member.Name);
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenOnlyStoredDefinitionsExist_UsesExplicitScenarioKey()
    {
        // Arrange
        var store = new InMemoryDecisionDefinitionStore(
        [
            CreateDefinition(nameof(VehicleInput.Description), "stored-only")
        ]);
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("accepted", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(store, inference);

        // Act
        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(
                new VehicleInput("sedan", "family transport"),
                "vehicle-review"));

        // Assert
        Assert.AreEqual(1, result.Mappings.Count);
        Assert.AreEqual("stored-only", inference.Requests.Single().Questions.Keys.Single());
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenDefinitionHasResolverKey_UsesScopedResolver()
    {
        // Arrange
        var store = new InMemoryDecisionDefinitionStore(
        [
            CreateDefinition(nameof(VehicleInput.Description), "stored-only", "runtime")
        ]);
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("accepted", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(store, inference, services =>
        {
            services.AddScoped<ResolverProbe>();
            services.AddScoped<IThemisStoredDecisionResolver<VehicleInput>, TestStoredDecisionResolver>();
        });

        // Act
        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(
                new VehicleInput("sedan", "family transport"),
                "vehicle-review"));

        // Assert
        Assert.AreEqual(1, result.Mappings.Count);
        var extras = inference.Requests.Single().Extras
            ?? throw new InvalidOperationException("Resolver request did not contain extras.");
        Assert.AreEqual(true, extras.GetProperty("resolvedByService").GetBoolean());
    }

    private static ServiceProvider CreateServiceProvider(
        IThemisDecisionDefinitionStore store,
        IDecisionInferenceProvider inference,
        Action<IServiceCollection>? configureServices = null)
    {
        var services = new ServiceCollection();
        services.AddThemis(configureServices: registrations =>
            registrations.AddSingleton(inference));
        services.AddThemisEngine(options => options.EnableStoredDecisionMappings = true);
        services.AddSingleton(store);
        configureServices?.Invoke(services);
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private static ThemisDecisionDefinition CreateDefinition(
        string memberName,
        string answerKey,
        string? resolverKey = null) =>
        new(
            typeof(VehicleInput).FullName
                ?? throw new InvalidOperationException("Test input type has no full name."),
            "vehicle-review",
            answerKey,
            memberName,
            "Is this description useful?",
            new Dictionary<string, QuestionDefinition>
            {
                [answerKey] = new(
                    QuestionType.Choice,
                    "Choose whether the description is useful.",
                    JsonSerializer.SerializeToElement(new[] { "accepted", "rejected" }))
            },
            answerKey,
            resolverKey);

    private static ThemisMappingContract<VehicleInput> CreateContract(object state, string centralQuestion) =>
        new(
            new DecisionRequest(
                JsonSerializer.SerializeToElement(state),
                centralQuestion,
                new Dictionary<string, QuestionDefinition>
                {
                    ["answer"] = new(
                        QuestionType.Choice,
                        "Select a category.",
                        JsonSerializer.SerializeToElement(new[] { "sedan", "other" }))
                }),
            "answer");

    private static async Task<T> InHandlerScopeAsync<T>(
        ServiceProvider provider,
        Func<IThemisHandler, Task<T>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<IThemisHandler>())
            .ConfigureAwait(false);
    }

    [IncludePreviousResults, Mapping]
    private sealed record VehicleInput(string Name, string Description);

    private sealed class ResolverProbe
    {
        public bool IsAvailable => true;
    }

    private sealed class TestStoredDecisionResolver(ResolverProbe probe)
        : IThemisStoredDecisionResolver<VehicleInput>
    {
        private readonly ResolverProbe _probe = probe;

        public string Key => "runtime";

        public ValueTask<DecisionRequest> ResolveAsync(
            ThemisDecisionDefinition definition,
            VehicleInput input,
            MemberInfo member,
            IReadOnlyList<DecisionAnswer> currentResults,
            IServiceProvider serviceProvider,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isScopedServiceAvailable = _probe.IsAvailable &&
                ReferenceEquals(_probe, serviceProvider.GetRequiredService<ResolverProbe>());
            return ValueTask.FromResult(new DecisionRequest(
                JsonSerializer.SerializeToElement(new { input.Description }),
                definition.CentralQuestion,
                definition.Questions,
                extras: JsonSerializer.SerializeToElement(new
                {
                    resolvedByService = isScopedServiceAvailable
                })));
        }
    }

    private sealed class InMemoryDecisionDefinitionStore(
        IReadOnlyList<ThemisDecisionDefinition> definitions) : IThemisDecisionDefinitionStore
    {
        private readonly List<ThemisDecisionDefinition> _definitions = definitions.ToList();

        public ValueTask<IReadOnlyList<ThemisDecisionDefinition>> GetAsync(
            string inputType,
            string mappingKey,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<ThemisDecisionDefinition> result = _definitions
                .Where(definition =>
                    definition.InputType == inputType &&
                    definition.MappingKey == mappingKey)
                .ToArray();
            return ValueTask.FromResult(result);
        }

        public ValueTask AddAsync(
            ThemisDecisionDefinition definition,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask UpdateAsync(
            ThemisDecisionDefinition definition,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask<bool> DeleteAsync(
            string inputType,
            string mappingKey,
            string decisionKey,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}

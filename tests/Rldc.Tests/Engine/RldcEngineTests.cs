using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Attributes;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core;
using Rldc.Engine;
using Rldc.Engine.Extensions;
using Rldc.Engine.Interfaces;
using Rldc.Engine.Mapping;
using Rldc.Tests.Models;

namespace Rldc.Tests;

[TestClass]
public sealed class RldcEngineTests
{
    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenMappingAndChecksUseScopedServices_SharesAndDisposesScope()
    {
        var inference = new RecordingDecisionInferenceProvider((request, _) =>
            new ChoiceAnswer(GetStateValue(request), new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();
        var checksUsedMappingScopeAndAnswers = false;
        ScopedProbe? mappingProbe = null;
        mapper.CreateMap("caller-key")
            .ForMember(input => input.Name)
            .Map((input, value, _, services) =>
            {
                mappingProbe = services.GetRequiredService<ScopedProbe>();
                var options = services.GetRequiredService<VehicleMappingOptions>().Choices;
                return CreateContract<VehicleInput>(
                    new { value = $"{value}:{string.Join(",", options)}" },
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(options));
            })
            .PreHandling((preServices, answers, _) =>
            {
                var preProbe = preServices.GetRequiredService<ScopedProbe>();
                checksUsedMappingScopeAndAnswers =
                    mappingProbe is { IsDisposed: false } && ReferenceEquals(mappingProbe, preProbe) && answers.Count == 0;
                return ValueTask.FromResult(true);
            })
            .PostHandling((_, postServices, answers, _) =>
            {
                var postProbe = postServices.GetRequiredService<ScopedProbe>();
                checksUsedMappingScopeAndAnswers &=
                    mappingProbe is { IsDisposed: false } && ReferenceEquals(mappingProbe, postProbe) && answers.Count == 1;
                return ValueTask.FromResult(RldcCommandDirective.Continue);
            })
            .Complete();

        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(42, "car"), "caller-key"));

        Assert.AreEqual("car:sedan,van", ((ChoiceAnswer)result.Answers.Single()).Choice);
        Assert.AreEqual("car", result.Mappings.Single().Input.Name);
        Assert.AreEqual(nameof(VehicleInput.Name), result.Mappings.Single().Member.Name);
        Assert.IsNotNull(result.Mappings.Single().PreHandling);
        Assert.IsNotNull(result.Mappings.Single().PostHandling);
        Assert.IsTrue(checksUsedMappingScopeAndAnswers);
        Assert.IsTrue(provider.GetRequiredService<ScopeLedger>().WasDisposed);
        var criteria = inference.Requests.Single().Questions["answer"].Criteria;
        CollectionAssert.AreEqual(
            new[] { "sedan", "van" },
            criteria.EnumerateArray().Select(static option => option.GetString()).ToArray());
    }

    [TestMethod]
    public void CreateMap_WhenResolvingDifferentInputTypes_ProvidesSeparateTypedMappers()
    {
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));

        var vehicleMapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();
        var sameVehicleMapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();
        var sequenceMapper = provider.GetRequiredService<IRldcMapper<SequenceInput>>();

        Assert.AreSame(vehicleMapper, sameVehicleMapper);
        Assert.IsFalse(ReferenceEquals(vehicleMapper, sequenceMapper));
    }

    [TestMethod]
    public void CreateMap_WhenKeyIsBlank_ThrowsArgumentException()
    {
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        var mapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();

        Assert.ThrowsExactly<ArgumentException>(() => mapper.CreateMap(" "));
    }

    [TestMethod]
    public void Complete_WhenMappingScenarioIsNotSelected_ThrowsInvalidOperationException()
    {
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        var mapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();

        Assert.ThrowsExactly<InvalidOperationException>(
            () => mapper.CreateMap("missing-scenario")
                .ForMember(input => input.Name)
                .Complete());
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenMappingKeyIsMissing_ThrowsInvalidOperationException()
    {
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => InHandlerScopeAsync(
                provider,
                handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car"))));
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenMultipleMappingsExistWithoutKey_ThrowsInvalidOperationException()
    {
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();
        foreach (var key in new[] { "first", "second" })
        {
            mapper.CreateMap(key)
                .ForMember(input => input.Name)
                .Map((_, value, _) => CreateContract<VehicleInput>(
                    value,
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { value })))
                .Complete();
        }

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => InHandlerScopeAsync(
                provider,
                handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car"))));
    }

    [TestMethod]
    public void Complete_WhenMemberWasAlreadyCompletedForKey_ThrowsInvalidOperationException()
    {
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        var mapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();
        var map = mapper.CreateMap("duplicate");
        map.ForMember(input => input.Name)
            .Map((_, _, _) => CreateContract<VehicleInput>(
                "first",
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "first" })))
            .Complete();

        Assert.ThrowsExactly<InvalidOperationException>(
            () => map.ForMember(input => input.Name)
                .Map((_, _, _) => CreateContract<VehicleInput>(
                    "second",
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { "second" })))
                .Complete());
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenCallKeyOverridesAttributeKey_UsesCallSpecificProfile()
    {
        var inference = new RecordingDecisionInferenceProvider((request, _) =>
            new ChoiceAnswer(GetStateValue(request), new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IRldcMapper<VehicleInput>>();
        mapper.CreateMap("attribute-key")
            .ForMember(input => input.Name)
            .Map((_, _, _) => CreateContract<VehicleInput>("attribute-default", QuestionType.Choice, JsonSerializer.SerializeToElement(new[] { "default" })))
            .Complete();
        mapper.CreateMap("caller-key")
            .ForMember(input => input.Name)
            .Map((_, _, _) => CreateContract<VehicleInput>("caller-override", QuestionType.Choice, JsonSerializer.SerializeToElement(new[] { "override" })))
            .Complete();

        var attributeResult = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car"), "attribute-key"));
        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car"), "caller-key"));

        Assert.AreEqual("attribute-default", ((ChoiceAnswer)attributeResult.Answers.Single()).Choice);
        Assert.AreEqual("caller-override", ((ChoiceAnswer)result.Answers.Single()).Choice);
    }

    [TestMethod]
    public async Task HandleDetailedAsync_WhenTypeIncludesPreviousResults_AddsPriorAnswersToLaterRequest()
    {
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("accepted", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IRldcMapper<AccumulatingInput>>();
        var contextCounts = new List<int>();
        var builder = mapper.CreateMap("accumulating");
        builder.ForMember(input => input.First)
            .Map((_, value, context) =>
            {
                contextCounts.Add(context.CurrentResults.Count);
                return CreateContract<AccumulatingInput>(value, QuestionType.Choice, JsonSerializer.SerializeToElement(new[] { "yes", "no" }));
            })
            .Complete();
        builder.ForMember(input => input.Second)
            .Map((_, value, context) =>
            {
                contextCounts.Add(context.CurrentResults.Count);
                return CreateContract<AccumulatingInput>(value, QuestionType.Choice, JsonSerializer.SerializeToElement(new[] { "yes", "no" }));
            })
            .Complete();

        await InHandlerScopeAsync(
            provider,
            handler => handler.HandleDetailedAsync(new[]
            {
                new AccumulatingInput("first", "second"),
                new AccumulatingInput("third", "fourth")
            }));
        await InHandlerScopeAsync(
            provider,
            handler => handler.HandleDetailedAsync([new AccumulatingInput("isolated", "call")]));

        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 0, 1 }, contextCounts.ToArray());
        CollectionAssert.AreEqual(
            new[] { 0, 1, 2, 3, 0, 1 },
            inference.Requests.Select(request => request.State.GetProperty("currentResults").GetArrayLength()).ToArray());
    }

    [TestMethod]
    public async Task ProcessAsync_WhenRepeatRuleIsApplied_AveragesScoreAnswers()
    {
        var inference = new RecordingDecisionInferenceProvider((_, index) =>
            new ScoreAnswer(
                2 + (index * 2),
                2 + (index * 2),
                new Dictionary<string, double> { ["low"] = 0.5, ["high"] = 0.5 },
                new[] { "low", "high" },
                0.5));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IRldcMapper<RepeatedInput>>();
        mapper.CreateMap("repeat-call-key")
            .ForMember(input => input.Score)
            .Map((_, value, _) => CreateContract<RepeatedInput>(
                value,
                QuestionType.Score,
                JsonSerializer.SerializeToElement(new[] { "low", "high" })))
            .Complete();

        var results = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new RepeatedInput(1), "repeat-call-key"));

        Assert.HasCount(3, inference.Requests);
        Assert.AreEqual(4, ((ScoreAnswer)results.Answers.Single()).Score);
    }

    [TestMethod]
    public async Task ProcessAsync_WhenPostHandlingBreaksSequence_ContinuesWithNextQueuedCommand()
    {
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IRldcMapper<SequenceInput>>();
        var postAnswerCounts = new List<int>();
        mapper.CreateMap("sequence")
            .ForMember(input => input.Value)
            .Map((_, value, _) => CreateContract<SequenceInput>(
                value,
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "done" })))
            .PostHandling((result, _, answers, _) =>
            {
                postAnswerCounts.Add(answers.Count);
                return ValueTask.FromResult(
                    ((SequenceInput)result.Input).Value == 1
                        ? RldcCommandDirective.BreakCurrentSequence
                        : RldcCommandDirective.Continue);
            })
            .Complete();

        await using var scope = provider.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IRldcCommandQueue<SequenceInput>>();
        await queue.EnqueueAsync([new SequenceInput(1), new SequenceInput(2)], null, CancellationToken.None);
        await queue.EnqueueAsync([new SequenceInput(3)], null, CancellationToken.None);

        var result = await scope.ServiceProvider.GetRequiredService<IRldcProcessor<SequenceInput>>()
            .ProcessDetailedAsync(CancellationToken.None);

        CollectionAssert.AreEqual(new[] { 1, 3 }, result.Mappings.Select(mapping => ((SequenceInput)mapping.Input).Value).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, postAnswerCounts.ToArray());
        Assert.HasCount(2, inference.Requests);
    }

    [TestMethod]
    public async Task HandleManyAsync_WhenMappingChecksUseScopeAndCurrentAnswers_SkipsAndBreaksCommand()
    {
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IRldcMapper<SequenceInput>>();
        var preAnswerCounts = new List<int>();
        var postAnswerCounts = new List<int>();
        var probes = new Dictionary<int, ScopedProbe>();
        var checksUsedLiveScope = true;

        mapper.CreateMap("sequence")
            .ForMember(input => input.Value)
            .Map((input, value, _) => CreateContract<SequenceInput>(
                value,
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "done" })))
            .PreHandling((input, _, _) => (services, answers, _) =>
            {
                preAnswerCounts.Add(answers.Count);
                var probe = services.GetRequiredService<ScopedProbe>();
                probes.Add(input.Value, probe);
                checksUsedLiveScope &= !probe.IsDisposed;
                return ValueTask.FromResult(input.Value != 2);
            })
            .PostHandling((input, _, _) => (_, services, answers, _) =>
            {
                postAnswerCounts.Add(answers.Count);
                var probe = services.GetRequiredService<ScopedProbe>();
                checksUsedLiveScope &= !probe.IsDisposed && ReferenceEquals(probes[input.Value], probe);
                return ValueTask.FromResult(input.Value == 3
                    ? RldcCommandDirective.BreakCurrentSequence
                    : RldcCommandDirective.Continue);
            })
            .Complete();

        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleDetailedAsync(
                [new SequenceInput(1), new SequenceInput(2), new SequenceInput(3), new SequenceInput(4)]));

        CollectionAssert.AreEqual(new[] { 0, 1, 1 }, preAnswerCounts.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, postAnswerCounts.ToArray());
        CollectionAssert.AreEqual(
            new[] { 1, 3 },
            result.Mappings.Select(mapping => ((SequenceInput)mapping.Input).Value).ToArray());
        Assert.IsNotNull(result.Mappings[0].PreHandling);
        Assert.IsNotNull(result.Mappings[0].PostHandling);
        Assert.HasCount(2, inference.Requests);
        Assert.IsTrue(checksUsedLiveScope);
        Assert.IsTrue(provider.GetRequiredService<ScopeLedger>().WasDisposed);
    }

    [TestMethod]
    public async Task TryDequeue_WhenCommandsAreEnqueuedConcurrently_ReturnsEachCommandOnce()
    {
        const int commandCount = 128;
        var queue = new RldcCommandQueue<int>();

        await Parallel.ForEachAsync(
            Enumerable.Range(0, commandCount),
            async (value, cancellationToken) =>
                await queue.EnqueueAsync(value, cancellationToken).ConfigureAwait(false));

        var dequeuedValues = new HashSet<int>();
        while (queue.TryDequeue(out var command))
        {
            Assert.IsNotNull(command);
            Assert.IsTrue(dequeuedValues.Add(command.Inputs.Single()));
        }

        Assert.HasCount(commandCount, dequeuedValues);
    }

    [TestMethod]
    public async Task HandleOneAsync_WhenTokenIsCancelled_ThrowsOperationCanceledException()
    {
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => InHandlerScopeAsync(
                provider,
                handler => handler.HandleOneAsync(new VehicleInput(1, "car"), cancellationToken: source.Token)));
    }

    [TestMethod]
    public async Task HandleManyAsync_WhenInferenceCancelsToken_DoesNotEnumerateNextInput()
    {
        using var source = new CancellationTokenSource();
        var secondInputReached = false;
        IEnumerable<SequenceInput> Inputs()
        {
            yield return new SequenceInput(1);
            secondInputReached = true;
            yield return new SequenceInput(2);
        }

        var inference = new RecordingDecisionInferenceProvider((_, _) =>
        {
            source.Cancel();
            return new ChoiceAnswer("done", new Dictionary<string, double>(), 1);
        });
        using var provider = CreateServiceProvider(inference);
        RegisterSequenceMapping(provider);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => InHandlerScopeAsync(
                provider,
                handler => handler.HandleManyAsync(Inputs(), cancellationToken: source.Token)));

        Assert.IsFalse(secondInputReached);
    }

    private static async Task<T> InHandlerScopeAsync<T>(
        ServiceProvider provider,
        Func<IRldcHandler, Task<T>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<IRldcHandler>()).ConfigureAwait(false);
    }

    private static ServiceProvider CreateServiceProvider(RecordingDecisionInferenceProvider inference)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new DecisionRouter(inference));
        services.AddSingleton<ScopeLedger>();
        services.AddScoped<ScopedProbe>();
        services.AddScoped(_ => new VehicleMappingOptions(["sedan", "van"]));
        services.AddRldcEngine();
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private static void RegisterSequenceMapping(ServiceProvider provider)
    {
        provider.GetRequiredService<IRldcMapper<SequenceInput>>()
            .CreateMap("sequence")
            .ForMember(input => input.Value)
            .Map((_, value, _) => CreateContract<SequenceInput>(
                value,
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "done" })))
            .Complete();
    }

    private static RldcMappingContract<TInput> CreateContract<TInput>(
        object state,
        QuestionType type,
        JsonElement criteria,
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>? preHandling = null,
        Func<RldcMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<RldcCommandDirective>>? postHandling = null)
    {
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(state),
            "Make the requested decision.",
            new Dictionary<string, QuestionDefinition>
            {
                ["answer"] = new QuestionDefinition(type, "Evaluate the supplied value.", criteria)
            });
        return new RldcMappingContract<TInput>(
            request,
            "answer",
            preHandling: preHandling,
            postHandling: postHandling);
    }

    private static string GetStateValue(DecisionRequest request) =>
        request.State.ValueKind == JsonValueKind.Object &&
        request.State.TryGetProperty("value", out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : request.State.ValueKind == JsonValueKind.String
                ? request.State.GetString() ?? string.Empty
                : request.State.ToString();

    [IncludePreviousResults, Mapping]
    private sealed class AccumulatingInput(string first, string second)
    {
        [Mapping]
        public string First { get; } = first;

        [Mapping]
        public string Second { get; } = second;
    }

    [Mapping("repeat-attribute-key")]
    private sealed class RepeatedInput(double score)
    {
        [Mapping]
        [RepeatAndAverage(3)]
        public double Score { get; } = score;
    }

    [Mapping("attribute-key")]
    private sealed record VehicleInput(int Id, string Name);

    public sealed record VehicleMappingOptions(IReadOnlyList<string> Choices);

    [Mapping]
    private sealed record SequenceInput(int Value);

    public sealed class ScopeLedger
    {
        public bool WasDisposed { get; set; }
    }

    public sealed class ScopedProbe(ScopeLedger ledger) : IDisposable
    {
        private readonly ScopeLedger _ledger = ledger;

        public bool IsDisposed { get; private set; }

        public void Dispose()
        {
            IsDisposed = true;
            _ledger.WasDisposed = true;
        }
    }
}

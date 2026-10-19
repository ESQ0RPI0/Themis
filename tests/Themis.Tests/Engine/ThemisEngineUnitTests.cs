using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Attributes;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Core;
using Themis.Engine;
using Themis.Engine.Extensions;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;
using Themis;
using Themis.Tests.Models;

namespace Themis.Tests;

[TestClass]
[TestCategory("EngineUnit")]
public sealed class ThemisEngineUnitTests
{
    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenMappingAndChecksUseScopedServices_SharesAndDisposesScope()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("suv", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();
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
                return ValueTask.FromResult(ThemisCommandDirective.Continue);
            })
            .Complete();

        // Act
        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(42, "car"), "caller-key"));

        // Assert
        Assert.AreEqual("suv", ((ChoiceAnswer)result.Answers.Single()).Choice);
        Assert.AreEqual("car", result.Mappings.Single().Input.Name);
        Assert.AreEqual(nameof(VehicleInput.Name), result.Mappings.Single().Member.Name);
        Assert.IsNotNull(result.Mappings.Single().PreHandling);
        Assert.IsNotNull(result.Mappings.Single().PostHandling);
        Assert.IsTrue(checksUsedMappingScopeAndAnswers);
        Assert.IsTrue(provider.GetRequiredService<ScopeLedger>().WasDisposed);
        var criteria = inference.Requests.Single().Questions["answer"].Criteria;
        CollectionAssert.AreEqual(
            new[] { "sedan", "suv", "pickup", "minivan" },
            criteria.EnumerateArray().Select(static option => option.GetString()).ToArray());
    }

    [TestMethod]
    public async Task HandleIndependentBatchAsync_WhenInputsAreIndependent_PreservesOrderAndIsolatesHistory()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var historyCounts = new ConcurrentDictionary<int, ConcurrentQueue<int>>();
        var mapper = provider.GetRequiredService<IThemisMapper<IndependentBatchInput>>();
        var builder = mapper.CreateMap("independent-batch");
        builder.ForMember(input => input.First)
            .Map((input, value, context) =>
            {
                historyCounts.GetOrAdd(input.Id, static _ => new()).Enqueue(context.CurrentResults.Count);
                return CreateContract<IndependentBatchInput>(
                    new { input.Id, value },
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { "done", "blocked" }));
            })
            .Complete();
        builder.ForMember(input => input.Second)
            .Map((input, value, context) =>
            {
                historyCounts.GetOrAdd(input.Id, static _ => new()).Enqueue(context.CurrentResults.Count);
                return CreateContract<IndependentBatchInput>(
                    new { input.Id, value },
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { "done", "blocked" }));
            })
            .Complete();
        var inputs = new[]
        {
            new IndependentBatchInput(1, "first-a", "second-a"),
            new IndependentBatchInput(2, "first-b", "second-b")
        };

        // Act
        var results = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleIndependentBatchAsync(
                inputs,
                "independent-batch",
                maxConcurrency: 2,
                CancellationToken.None));

        // Assert
        CollectionAssert.AreEqual(new[] { 1, 2 }, results.Select(result => result.Input.Id).ToArray());
        Assert.IsTrue(results.All(static result => result.IsSuccess));
        Assert.AreEqual(2, results[0].Result?.Mappings.Count);
        Assert.AreEqual(2, results[1].Result?.Mappings.Count);
        CollectionAssert.AreEqual(new[] { 0, 1 }, historyCounts[1].ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1 }, historyCounts[2].ToArray());
    }

    [TestMethod]
    public async Task HandleIndependentBatchAsync_WhenOneInputFails_ReturnsItsErrorAndContinues()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        provider.GetRequiredService<IThemisMapper<VehicleInput>>()
            .CreateMap("independent-failure")
            .ForMember(input => input.Name)
            .Map((input, value, _) =>
            {
                if (input.Id == 2)
                    throw new InvalidOperationException("input-specific mapping failure");
                return CreateContract<VehicleInput>(
                    value,
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { "done", "blocked" }));
            })
            .Complete();

        // Act
        var results = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleIndependentBatchAsync(
                [new VehicleInput(1, "first"), new VehicleInput(2, "bad")],
                "independent-failure",
                maxConcurrency: 2,
                CancellationToken.None));

        // Assert
        Assert.IsTrue(results[0].IsSuccess);
        Assert.IsInstanceOfType<InvalidOperationException>(results[1].Error);
        Assert.AreEqual("input-specific mapping failure", results[1].Error?.Message);
    }

    [TestMethod]
    public async Task HandleIndependentBatchAsync_WhenConcurrencyIsConfigured_RespectsTheLimit()
    {
        // Arrange
        var activeCalls = 0;
        var maximumActiveCalls = 0;
        var firstPairStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inference = new BatchTestDecisionInferenceProvider(async (request, model, cancellationToken) =>
        {
            var active = Interlocked.Increment(ref activeCalls);
            UpdateMaximum(ref maximumActiveCalls, active);
            if (active >= 2)
                firstPairStarted.TrySetResult();

            try
            {
                await firstPairStarted.Task.WaitAsync(cancellationToken);
                var answers = request.Questions.Keys.ToDictionary(
                    static key => key,
                    static _ => (DecisionAnswer)new ChoiceAnswer("done", new Dictionary<string, double>(), 1),
                    StringComparer.Ordinal);
                return new DecisionResponse(answers, model, new(0, answers.Count));
            }
            finally
            {
                Interlocked.Decrement(ref activeCalls);
            }
        });
        using var provider = CreateServiceProvider(inference);
        provider.GetRequiredService<IThemisMapper<VehicleInput>>()
            .CreateMap("engine-independent-batch")
            .ForMember(input => input.Name)
            .Map((_, value, _) => CreateContract<VehicleInput>(
                value,
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "done", "blocked" })))
            .Complete();
        var inputs = Enumerable.Range(1, 4)
            .Select(id => new VehicleInput(id, $"input-{id}"))
            .ToArray();

        // Act
        var results = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleIndependentBatchAsync(
                inputs,
                "engine-independent-batch",
                maxConcurrency: 2,
                CancellationToken.None));

        // Assert
        Assert.AreEqual(2, maximumActiveCalls);
        Assert.HasCount(inputs.Length, results);
        Assert.IsTrue(results.All(static result => result.IsSuccess));
    }

    [TestMethod]
    public async Task HandleIndependentBatchAsync_WhenCancellationIsRequested_ThrowsOperationCanceledException()
    {
        // Arrange
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        // Act
        Func<Task> act = () => InHandlerScopeAsync(
            provider,
            handler => handler.HandleIndependentBatchAsync(
                [new VehicleInput(1, "input")],
                cancellationToken: cancellationTokenSource.Token));

        // Assert
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(act);
    }

    [TestMethod]
    public void CreateMap_WhenResolvingDifferentInputTypes_ProvidesSeparateTypedMappers()
    {
        // Arrange
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));

        // Act
        var vehicleMapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();
        var sameVehicleMapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();
        var sequenceMapper = provider.GetRequiredService<IThemisMapper<SequenceInput>>();

        // Assert
        Assert.AreSame(vehicleMapper, sameVehicleMapper);
        Assert.IsFalse(ReferenceEquals(vehicleMapper, sequenceMapper));
    }

    [TestMethod]
    public void CreateMap_WhenKeyIsBlank_ThrowsArgumentException()
    {
        // Arrange
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        var mapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();

        // Act
        Action act = () => mapper.CreateMap(" ");

        // Assert
        Assert.ThrowsExactly<ArgumentException>(act);
    }

    [TestMethod]
    public void Complete_WhenMappingScenarioIsNotSelected_ThrowsThemisMappingException()
    {
        // Arrange
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        var mapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();

        // Act
        Action act = () => mapper.CreateMap("missing-scenario")
            .ForMember(input => input.Name)
            .Complete();

        // Assert
        Assert.ThrowsExactly<ThemisMappingException>(act);
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenMappingKeyIsMissing_ThrowsThemisMappingException()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("sedan", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);

        // Act
        Func<Task> act = () => InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car")));

        // Assert
        await Assert.ThrowsExactlyAsync<ThemisMappingException>(act);
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenMultipleMappingsExistWithoutKey_ThrowsThemisMappingException()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("sedan", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();
        foreach (var key in new[] { "vehicle-body-style", "vehicle-ownership" })
        {
            mapper.CreateMap(key)
                .ForMember(input => input.Name)
                .Map((_, value, _) => CreateContract<VehicleInput>(
                    value,
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { "sedan", "suv", "pickup", "minivan" })))
                .Complete();
        }

        // Act
        Func<Task> act = () => InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car")));

        // Assert
        await Assert.ThrowsExactlyAsync<ThemisMappingException>(act);
    }

    [TestMethod]
    public void Complete_WhenMemberWasAlreadyCompletedForKey_ThrowsThemisMappingException()
    {
        // Arrange
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("sedan", new Dictionary<string, double>(), 1)));
        var mapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();
        var map = mapper.CreateMap("vehicle-profile");
        map.ForMember(input => input.Name)
            .Map((_, _, _) => CreateContract<VehicleInput>(
                "sedan",
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "sedan", "suv", "pickup", "minivan" })))
            .Complete();

        // Act
        Action completeDuplicateMapping = () => map.ForMember(input => input.Name)
            .Map((_, _, _) => CreateContract<VehicleInput>(
                "minivan",
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "sedan", "suv", "pickup", "minivan" })))
            .Complete();

        // Assert
        Assert.ThrowsExactly<ThemisMappingException>(completeDuplicateMapping);
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenCallKeyOverridesAttributeKey_UsesCallSpecificProfile()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((request, _) =>
            new ChoiceAnswer(GetStateValue(request), new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IThemisMapper<VehicleInput>>();
        mapper.CreateMap("attribute-key")
            .ForMember(input => input.Name)
            .Map((_, _, _) => CreateContract<VehicleInput>(
                "sedan",
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "sedan", "suv", "pickup", "minivan" })))
            .Complete();
        mapper.CreateMap("caller-key")
            .ForMember(input => input.Name)
            .Map((_, _, _) => CreateContract<VehicleInput>(
                "electric vehicle",
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "electric vehicle", "hybrid", "plug-in hybrid", "gasoline" })))
            .Complete();

        // Act
        var attributeResult = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car"), "attribute-key"));
        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new VehicleInput(1, "car"), "caller-key"));

        // Assert
        Assert.AreEqual("sedan", ((ChoiceAnswer)attributeResult.Answers.Single()).Choice);
        Assert.AreEqual("electric vehicle", ((ChoiceAnswer)result.Answers.Single()).Choice);
    }

    [TestMethod]
    public async Task HandleDetailedAsync_WhenTypeIncludesPreviousResults_AddsPriorAnswersToLaterRequest()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("approve", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IThemisMapper<CustomerCaseInput>>();
        var contextCounts = new List<int>();
        var builder = mapper.CreateMap("customer-case");
        builder.ForMember(input => input.InitialReview)
            .Map((_, value, context) =>
            {
                contextCounts.Add(context.CurrentResults.Count);
                return CreateContract<CustomerCaseInput>(
                    value,
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { "approve", "request changes", "escalate", "defer" }));
            })
            .Complete();
        builder.ForMember(input => input.Resolution)
            .Map((_, value, context) =>
            {
                contextCounts.Add(context.CurrentResults.Count);
                return CreateContract<CustomerCaseInput>(
                    value,
                    QuestionType.Choice,
                    JsonSerializer.SerializeToElement(new[] { "approve", "request changes", "escalate", "defer" }),
                    extras: JsonSerializer.SerializeToElement(new
                    {
                        application = new { correlationId = "case-42", traceId = "trace-42" }
                    }));
            })
            .Complete();

        // Act
        await InHandlerScopeAsync(
            provider,
            handler => handler.HandleDetailedAsync(new[]
            {
                new CustomerCaseInput("verify duplicate charge", "confirm refund eligibility"),
                new CustomerCaseInput("notify the customer", "record the resolution")
            }));
        await InHandlerScopeAsync(
            provider,
            handler => handler.HandleDetailedAsync(
                [new CustomerCaseInput("review account history", "send billing summary")]));

        // Assert
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 0, 1 }, contextCounts.ToArray());
        CollectionAssert.AreEqual(
            new[] { 0, 1, 2, 3, 0, 1 },
            inference.Requests.Select(request =>
                request.Extras.GetValueOrDefault()
                    .GetProperty("rldc")
                    .GetProperty("currentResults")
                    .GetArrayLength()).ToArray());
        Assert.AreEqual("case-42", inference.Requests[1].Extras.GetValueOrDefault()
            .GetProperty("application").GetProperty("correlationId").GetString());
        Assert.AreEqual("trace-42", inference.Requests[1].Extras.GetValueOrDefault()
            .GetProperty("application").GetProperty("traceId").GetString());
        Assert.AreEqual("confirm refund eligibility", GetStateValue(inference.Requests[1]));
    }

    [TestMethod]
    public async Task ProcessAsync_WhenRepeatRuleIsApplied_AveragesScoreAnswers()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, index) =>
            new ScoreAnswer(
                2 + (index * 2),
                2 + (index * 2),
                new Dictionary<string, double>
                {
                    ["very low"] = 0.1,
                    ["low"] = 0.2,
                    ["moderate"] = 0.3,
                    ["high"] = 0.25,
                    ["very high"] = 0.15
                },
                new[] { "very low", "low", "moderate", "high", "very high" },
                0.5));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IThemisMapper<RepeatedInput>>();
        mapper.CreateMap("repeat-call-key")
            .ForMember(input => input.Score)
            .Map((_, value, _) => CreateContract<RepeatedInput>(
                value,
                QuestionType.Score,
                JsonSerializer.SerializeToElement(new[] { "very low", "low", "moderate", "high", "very high" })))
            .Complete();

        // Act
        var results = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(new RepeatedInput(1), "repeat-call-key"));

        // Assert
        Assert.HasCount(3, inference.Requests);
        Assert.AreEqual(4, ((ScoreAnswer)results.Answers.Single()).Score);
    }

    [TestMethod]
    public async Task ProcessAsync_WhenPostHandlingBreaksSequence_ContinuesWithNextQueuedCommand()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IThemisMapper<SequenceInput>>();
        var postAnswerCounts = new List<int>();
        mapper.CreateMap("sequence")
            .ForMember(input => input.Value)
            .Map((_, value, _) => CreateContract<SequenceInput>(
                value,
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "done", "in progress", "blocked", "needs review" })))
            .PostHandling((result, _, answers, _) =>
            {
                postAnswerCounts.Add(answers.Count);
                return ValueTask.FromResult(
                    ((SequenceInput)result.Input).Value == 1
                        ? ThemisCommandDirective.BreakCurrentSequence
                        : ThemisCommandDirective.Continue);
            })
            .Complete();

        // Act
        await using var scope = provider.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IThemisCommandQueue<SequenceInput>>();
        await queue.EnqueueAsync([new SequenceInput(1), new SequenceInput(2)], null, CancellationToken.None);
        await queue.EnqueueAsync([new SequenceInput(3)], null, CancellationToken.None);

        var result = await scope.ServiceProvider.GetRequiredService<IThemisProcessor<SequenceInput>>()
            .ProcessDetailedAsync(CancellationToken.None);

        CollectionAssert.AreEqual(new[] { 1, 3 }, result.Mappings.Select(mapping => ((SequenceInput)mapping.Input).Value).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, postAnswerCounts.ToArray());
        Assert.HasCount(2, inference.Requests);
    }

    [TestMethod]
    public async Task HandleManyAsync_WhenMappingChecksUseScopeAndCurrentAnswers_SkipsAndBreaksCommand()
    {
        // Arrange
        var inference = new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1));
        using var provider = CreateServiceProvider(inference);
        var mapper = provider.GetRequiredService<IThemisMapper<SequenceInput>>();
        var preAnswerCounts = new List<int>();
        var postAnswerCounts = new List<int>();
        var probes = new Dictionary<int, ScopedProbe>();
        var checksUsedLiveScope = true;

        mapper.CreateMap("sequence")
            .ForMember(input => input.Value)
            .Map((input, value, _) => CreateContract<SequenceInput>(
                value,
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "done", "in progress", "blocked", "needs review" })))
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
                    ? ThemisCommandDirective.BreakCurrentSequence
                    : ThemisCommandDirective.Continue);
            })
            .Complete();

        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleDetailedAsync(
                [new SequenceInput(1), new SequenceInput(2), new SequenceInput(3), new SequenceInput(4)]));

        // Assert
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
        // Arrange
        const int commandCount = 128;
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        await using var scope = provider.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IThemisCommandQueue<int>>();

        // Act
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

        // Assert
        Assert.HasCount(commandCount, dequeuedValues);
    }

    [TestMethod]
    public async Task HandleOneAsync_WhenTokenIsCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        using var provider = CreateServiceProvider(new RecordingDecisionInferenceProvider((_, _) =>
            new ChoiceAnswer("done", new Dictionary<string, double>(), 1)));
        using var source = new CancellationTokenSource();
        source.Cancel();

        // Act
        Func<Task> act = () => InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneAsync(new VehicleInput(1, "car"), cancellationToken: source.Token));

        // Assert
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(act);
    }

    [TestMethod]
    public async Task HandleManyAsync_WhenInferenceCancelsToken_DoesNotEnumerateNextInput()
    {
        // Arrange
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

        // Act
        Func<Task> act = () => InHandlerScopeAsync(
            provider,
            handler => handler.HandleManyAsync(Inputs(), cancellationToken: source.Token));

        // Assert
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(act);
        Assert.IsFalse(secondInputReached);
    }

    private static async Task<T> InHandlerScopeAsync<T>(
        ServiceProvider provider,
        Func<IThemisHandler, Task<T>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<IThemisHandler>()).ConfigureAwait(false);
    }

    private static ServiceProvider CreateServiceProvider(IDecisionInferenceProvider inference)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ScopeLedger>();
        services.AddScoped<ScopedProbe>();
        services.AddScoped(_ => new VehicleMappingOptions(["sedan", "suv", "pickup", "minivan"]));
        services.AddThemis(configureServices: registrations =>
            registrations.AddSingleton<IDecisionInferenceProvider>(inference));
        services.AddThemisEngine();
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private static void UpdateMaximum(ref int maximum, int candidate)
    {
        int current;
        do
        {
            current = Volatile.Read(ref maximum);
            if (candidate <= current)
                return;
        }
        while (Interlocked.CompareExchange(ref maximum, candidate, current) != current);
    }

    private static void RegisterSequenceMapping(ServiceProvider provider)
    {
        provider.GetRequiredService<IThemisMapper<SequenceInput>>()
            .CreateMap("sequence")
            .ForMember(input => input.Value)
            .Map((_, value, _) => CreateContract<SequenceInput>(
                value,
                QuestionType.Choice,
                JsonSerializer.SerializeToElement(new[] { "done", "in progress", "blocked", "needs review" })))
            .Complete();
    }

    private static ThemisMappingContract<TInput> CreateContract<TInput>(
        object state,
        QuestionType type,
        JsonElement criteria,
        Func<IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<bool>>? preHandling = null,
        Func<ThemisMappingResult<TInput>, IServiceProvider, IReadOnlyList<DecisionAnswer>, CancellationToken, ValueTask<ThemisCommandDirective>>? postHandling = null,
        JsonElement? extras = null)
    {
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(state),
            "Based on the information provided, what is the most appropriate decision?",
            new Dictionary<string, QuestionDefinition>
            {
                ["answer"] = new QuestionDefinition(
                    type,
                    "Choose the option or rating that best fits the situation.",
                    criteria)
            },
            extras: extras);
        return new ThemisMappingContract<TInput>(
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
    private sealed class CustomerCaseInput(string initialReview, string resolution)
    {
        [Mapping]
        public string InitialReview { get; } = initialReview;

        [Mapping]
        public string Resolution { get; } = resolution;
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

    [Mapping("independent-batch")]
    private sealed record IndependentBatchInput(
        [property: Mapping] int Id,
        [property: Mapping] string First,
        [property: Mapping] string Second);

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

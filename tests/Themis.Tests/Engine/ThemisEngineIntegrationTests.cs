using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Attributes;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Engine;
using Themis.Engine.Extensions;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;
using Themis.Inference.Artifacts;
using Themis.Inference.Providers;
using Themis.TestSupport;

namespace Themis.Tests;

[TestClass]
[TestCategory("EngineIntegration")]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class ThemisEngineIntegrationTests
{
    private static readonly string[] ChoiceOptions = ["email", "phone call", "phone_call"];
    private static ServiceProvider? _serviceProvider;
    private static string _modelId = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static async Task InitializeAsync(TestContext _)
    {
        var bundlePath = await RlcdIntegrationModelBundles.EnsureBundleAsync(RlcdIntegrationModelVariant.Default);
        _modelId = new InferenceArtifactBundleLoader().Load(bundlePath).Manifest.ModelId;

        var services = new ServiceCollection();
        services.AddThemis(options => options.ModelBundleDirectory = bundlePath);
        services.AddThemisEngine();
        _serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        Assert.IsInstanceOfType<OnnxDecisionInferenceProvider>(
            _serviceProvider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [ClassCleanup]
    public static void Cleanup() => _serviceProvider?.Dispose();

    [TestMethod]
    public async Task HandleOneDetailedAsync_MapsInputThroughTheOnnxRuntime()
    {
        var provider = GetServiceProvider();
        var input = new BillingRequest("Mina", "billing update");
        provider.GetRequiredService<IThemisMapper<BillingRequest>>()
            .CreateMap("engine-onnx-single")
            .ForMember(request => request.Issue)
            .Map((request, issue, _) => CreateChoiceContract<BillingRequest>(new
            {
                customer = request.Customer,
                issue
            }))
            .Complete();

        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(input, "engine-onnx-single"));

        var answer = (ChoiceAnswer)result.Answers.Single();
        CollectionAssert.Contains(ChoiceOptions, answer.Choice);
        Assert.AreSame(input, result.Mappings.Single().Input);
        Assert.AreEqual(nameof(BillingRequest.Issue), result.Mappings.Single().Member.Name);
        Assert.AreEqual(_modelId, result.Mappings.Single().Response.Model);
        TestContext.WriteLine($"engine_onnx_model={_modelId};choice={answer.Choice}");
    }

    [TestMethod]
    public async Task HandleOneDetailedAsync_WhenInputIncludesPreviousResults_UsesRealInferenceForEachMapping()
    {
        var provider = GetServiceProvider();
        var currentAnswerCounts = new List<int>();
        var mapper = provider.GetRequiredService<IThemisMapper<CustomerCase>>();
        var builder = mapper.CreateMap("engine-onnx-history");
        builder.ForMember(input => input.InitialReview)
            .Map((input, value, context) =>
            {
                currentAnswerCounts.Add(context.CurrentResults.Count);
                return CreateChoiceContract<CustomerCase>(new
                {
                    customer = input.Customer,
                    decision = value
                });
            })
            .Complete();
        builder.ForMember(input => input.Resolution)
            .Map((input, value, context) =>
            {
                currentAnswerCounts.Add(context.CurrentResults.Count);
                return CreateChoiceContract<CustomerCase>(new
                {
                    customer = input.Customer,
                    decision = value
                });
            })
            .Complete();

        var result = await InHandlerScopeAsync(
            provider,
            handler => handler.HandleOneDetailedAsync(
                new CustomerCase("Mina", "review account history", "send billing summary"),
                "engine-onnx-history"));

        CollectionAssert.AreEqual(new[] { 0, 1 }, currentAnswerCounts);
        Assert.HasCount(2, result.Mappings);
        Assert.HasCount(2, result.Answers);
        foreach (var answer in result.Answers.Cast<ChoiceAnswer>())
            CollectionAssert.Contains(ChoiceOptions, answer.Choice);
        TestContext.WriteLine($"engine_onnx_model={_modelId};mapped_decisions={result.Answers.Count()}");
    }

    [TestMethod]
    public async Task ProcessDetailedAsync_WhenPostHandlingBreaksASequence_ContinuesWithNextQueuedCommand()
    {
        var provider = GetServiceProvider();
        provider.GetRequiredService<IThemisMapper<QueuedInput>>()
            .CreateMap("engine-onnx-queue")
            .ForMember(input => input.Description)
            .Map((input, description, _) => CreateChoiceContract<QueuedInput>(new
            {
                sequence = input.Sequence,
                description
            }))
            .PostHandling((result, _, _, _) => ValueTask.FromResult(
                ((QueuedInput)result.Input).Sequence == 1
                    ? ThemisCommandDirective.BreakCurrentSequence
                    : ThemisCommandDirective.Continue))
            .Complete();

        await using var scope = provider.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IThemisCommandQueue<QueuedInput>>();
        await queue.EnqueueAsync(
            [new QueuedInput(1, "email the customer"), new QueuedInput(2, "call the customer")],
            "engine-onnx-queue",
            CancellationToken.None);
        await queue.EnqueueAsync(
            [new QueuedInput(3, "send a billing summary")],
            "engine-onnx-queue",
            CancellationToken.None);

        var result = await scope.ServiceProvider.GetRequiredService<IThemisProcessor<QueuedInput>>()
            .ProcessDetailedAsync(CancellationToken.None);

        CollectionAssert.AreEqual(
            new[] { 1, 3 },
            result.Mappings.Select(mapping => ((QueuedInput)mapping.Input).Sequence).ToArray());
        Assert.HasCount(2, result.Answers);
        foreach (var answer in result.Answers.Cast<ChoiceAnswer>())
            CollectionAssert.Contains(ChoiceOptions, answer.Choice);
        TestContext.WriteLine($"engine_onnx_model={_modelId};processed_sequences=1,3");
    }

    private static ServiceProvider GetServiceProvider() =>
        _serviceProvider ?? throw new InvalidOperationException("The ONNX integration service provider is not initialized.");

    private static async Task<T> InHandlerScopeAsync<T>(
        ServiceProvider provider,
        Func<IThemisHandler, Task<T>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<IThemisHandler>()).ConfigureAwait(false);
    }

    private static ThemisMappingContract<TInput> CreateChoiceContract<TInput>(object state)
    {
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(state),
            "Choose a clear, customer-friendly way to deliver this billing update.",
            new Dictionary<string, QuestionDefinition>
            {
                ["answer"] = new(
                    QuestionType.Choice,
                    "Which contact channel should we use?",
                    JsonSerializer.SerializeToElement(new
                    {
                        email = "email",
                        phone_call = "phone call"
                    }))
            });
        return new ThemisMappingContract<TInput>(request, "answer");
    }

    [Mapping]
    private sealed record BillingRequest(string Customer, string Issue);

    [IncludePreviousResults, Mapping]
    private sealed record CustomerCase(
        string Customer,
        [property: Mapping] string InitialReview,
        [property: Mapping] string Resolution);

    [Mapping]
    private sealed record QueuedInput(int Sequence, string Description);
}

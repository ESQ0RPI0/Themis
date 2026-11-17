using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Tests;

[TestClass]
public sealed class DecisionProviderLifecycleTests
{
    [TestMethod]
    public async Task InferAsync_WhenFirstUsedConcurrently_InitializesOnlyOnce()
    {
        // Arrange
        var creationCount = 0;
        var provider = new LifecycleTestProvider();
        var services = new ServiceCollection();
        services.AddThemisDecisionProviderLifecycle(async (_, cancellationToken) =>
        {
            Interlocked.Increment(ref creationCount);
            await Task.Delay(10, cancellationToken);
            return provider;
        });
        await using var serviceProvider = services.BuildServiceProvider();
        var lifecycle = serviceProvider.GetRequiredService<IDecisionProviderLifecycle>();
        var inferenceProvider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = CreateRequest();

        // Act
        await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => inferenceProvider.InferAsync(request, "model", CancellationToken.None)));

        // Assert
        Assert.AreEqual(1, creationCount);
    }

    [TestMethod]
    public async Task RetireAsync_WhenInferenceIsActive_WaitsForCallThenDisposesProvider()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new LifecycleTestProvider(async cancellationToken =>
        {
            started.SetResult();
            await finish.Task.WaitAsync(cancellationToken);
        });
        var services = new ServiceCollection();
        services.AddThemisDecisionProviderLifecycle(
            (_, _) => Task.FromResult<IDecisionInferenceProvider>(provider));
        await using var serviceProvider = services.BuildServiceProvider();
        var lifecycle = serviceProvider.GetRequiredService<IDecisionProviderLifecycle>();
        var inferenceProvider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var inference = inferenceProvider.InferAsync(CreateRequest(), "model", CancellationToken.None);
        await started.Task;

        // Act
        var retirement = lifecycle.RetireAsync();

        // Assert
        Assert.IsFalse(retirement.IsCompleted);
        finish.SetResult();
        await inference;
        await retirement;
        Assert.IsTrue(provider.IsDisposed);
    }

    [TestMethod]
    public async Task RetireAsync_WhenProviderDisposalIsInProgress_DoesNotReinitialize()
    {
        // Arrange
        var disposalStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishDisposal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstProvider = new LifecycleTestProvider(dispose: async () =>
        {
            disposalStarted.SetResult();
            await finishDisposal.Task;
        });
        var creationCount = 0;
        var services = new ServiceCollection();
        services.AddThemisDecisionProviderLifecycle(
            (_, _) => Task.FromResult<IDecisionInferenceProvider>(
                Interlocked.Increment(ref creationCount) == 1
                    ? firstProvider
                    : new LifecycleTestProvider()));
        await using var serviceProvider = services.BuildServiceProvider();
        var lifecycle = serviceProvider.GetRequiredService<IDecisionProviderLifecycle>();
        var inferenceProvider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        await inferenceProvider.InferAsync(CreateRequest(), "model", CancellationToken.None);

        // Act
        var retirement = lifecycle.RetireAsync();
        await disposalStarted.Task;
        var exception = await Assert.ThrowsExactlyAsync<ThemisException>(
            () => inferenceProvider.InferAsync(CreateRequest(), "model", CancellationToken.None));

        // Assert
        Assert.AreEqual(1, creationCount);
        Assert.IsNotNull(exception);
        finishDisposal.SetResult();
        await retirement;
        await inferenceProvider.InferAsync(CreateRequest(), "model", CancellationToken.None);
        Assert.AreEqual(2, creationCount);
        Assert.AreEqual(1, firstProvider.DisposeCount);
    }

    [TestMethod]
    public async Task ServiceProviderDisposal_WhenLifecycleAliasesAreResolved_DisposesOwnedProviderOnce()
    {
        // Arrange
        var provider = new LifecycleTestProvider();
        var services = new ServiceCollection();
        services.AddThemisDecisionProviderLifecycle(
            (_, _) => Task.FromResult<IDecisionInferenceProvider>(provider));
        var serviceProvider = services.BuildServiceProvider();
        _ = serviceProvider.GetRequiredService<IDecisionProviderLifecycle>();
        await serviceProvider.GetRequiredService<IDecisionInferenceProvider>()
            .InferAsync(CreateRequest(), "model", CancellationToken.None);

        // Act
        await serviceProvider.DisposeAsync();

        // Assert
        Assert.AreEqual(1, provider.DisposeCount);
    }

    [TestMethod]
    public async Task InferAsync_WhenActivationIsExplicit_RequiresInitializationAndSupportsReinitialization()
    {
        // Arrange
        var creationCount = 0;
        var services = new ServiceCollection();
        services.AddThemisDecisionProviderLifecycle(
            (_, _) =>
            {
                Interlocked.Increment(ref creationCount);
                return Task.FromResult<IDecisionInferenceProvider>(new LifecycleTestProvider());
            },
            DecisionProviderActivationMode.Explicit);
        await using var serviceProvider = services.BuildServiceProvider();
        var lifecycle = serviceProvider.GetRequiredService<IDecisionProviderLifecycle>();
        var inferenceProvider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();

        // Act
        await Assert.ThrowsExactlyAsync<ThemisException>(
            () => inferenceProvider.InferAsync(CreateRequest(), "model", CancellationToken.None));
        await lifecycle.InitializeAsync(CancellationToken.None);
        await lifecycle.RetireAsync(CancellationToken.None);
        await lifecycle.InitializeAsync(CancellationToken.None);
        await inferenceProvider.InferAsync(CreateRequest(), "model", CancellationToken.None);

        // Assert
        Assert.AreEqual(2, creationCount);
    }

    [TestMethod]
    public async Task AddThemisKeyedDecisionProviderLifecycle_WhenRegistered_RoutesAndExposesHostControl()
    {
        // Arrange
        var provider = new LifecycleTestProvider();
        var services = new ServiceCollection();
        services.AddThemisKeyedDecisionProviderLifecycle(
            "local",
            (_, _) => Task.FromResult<IDecisionInferenceProvider>(provider),
            DecisionProviderActivationMode.Explicit);
        services.AddThemisDecisionRouter(new DecisionRouterOptions("model")
        {
            RouteUnspecifiedRequestsToDefaultModel = true
        });
        await using var serviceProvider = services.BuildServiceProvider();
        var lifecycle = serviceProvider.GetRequiredKeyedService<IDecisionProviderLifecycle>("local");
        var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();

        // Act
        await lifecycle.InitializeAsync(CancellationToken.None);
        var response = await router.PredictRoutedAsync(
            new RouteRequest(CreateRequest(), "local"),
            CancellationToken.None);

        // Assert
        Assert.AreEqual("local", response.Routing?.ProviderKey);
        Assert.IsFalse(provider.IsDisposed);
    }

    [TestMethod]
    public void AddThemisKeyedDecisionProviderLifecycle_WhenProviderKeyExists_LeavesServicesUnchanged()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddThemisKeyedDecisionInferenceProvider(
            "local",
            _ => new LifecycleTestProvider());

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            services.AddThemisKeyedDecisionProviderLifecycle(
                "local",
                (_, _) => Task.FromResult<IDecisionInferenceProvider>(new LifecycleTestProvider())));

        // Assert
        Assert.IsNotNull(exception);
        Assert.AreEqual(
            0,
            services.Count(descriptor =>
                descriptor.ServiceType == typeof(IDecisionProviderLifecycle) &&
                Equals(descriptor.ServiceKey, "local")));
    }

    [TestMethod]
    public void AddThemisDecisionProviderLifecycle_WhenDefaultProviderExists_RejectsAmbiguousRegistration()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IDecisionInferenceProvider>(new LifecycleTestProvider());

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            services.AddThemisDecisionProviderLifecycle(
                (_, _) => Task.FromResult<IDecisionInferenceProvider>(new LifecycleTestProvider())));

        // Assert
        Assert.IsNotNull(exception);
        Assert.AreEqual(
            0,
            services.Count(descriptor => descriptor.ServiceType == typeof(IDecisionProviderLifecycle)));
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { input = "value" }),
            "Choose an outcome.",
            new Dictionary<string, QuestionDefinition>());

    private sealed class LifecycleTestProvider(
        Func<CancellationToken, Task>? inference = null,
        Func<Task>? dispose = null) : IDecisionInferenceProvider, IAsyncDisposable
    {
        private int _disposeCount;

        public bool IsDisposed { get; private set; }

        public int DisposeCount => Volatile.Read(ref _disposeCount);

        public async Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default)
        {
            if (inference is not null)
                await inference(cancellationToken);
            return new(new Dictionary<string, DecisionAnswer>(), model, new(0, 0));
        }

        public async ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref _disposeCount);
            IsDisposed = true;
            if (dispose is not null)
                await dispose();
        }
    }
}

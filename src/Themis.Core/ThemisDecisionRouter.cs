using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Core;

/// <summary>Routes decision requests and manages loaded decision agents.</summary>
public sealed class ThemisDecisionRouter
{
    private readonly IDecisionInferenceProvider? _provider;
    private readonly IServiceProvider? _keyedServices;
    private readonly DecisionRouterOptions _options;
    private readonly DecisionRouteResolver _routeResolver;
    private readonly DecisionAgentCache _agentCache;
    private readonly ILogger<ThemisDecisionRouter> _logger;

    /// <summary>Creates a decision router.</summary>
    /// <param name="provider">Provider used to create decision agents.</param>
    /// <param name="options">Optional routing and cache settings.</param>
    /// <param name="logger">Optional logger for routing, cache, and inference events.</param>
    public ThemisDecisionRouter(
        IDecisionInferenceProvider provider,
        DecisionRouterOptions? options = null,
        ILogger<ThemisDecisionRouter>? logger = null)
        : this(provider ?? throw new ArgumentNullException(nameof(provider)), null, options, logger)
    {
    }

    internal ThemisDecisionRouter(
        IDecisionInferenceProvider? provider,
        IServiceProvider? keyedServices,
        DecisionRouterOptions? options = null,
        ILogger<ThemisDecisionRouter>? logger = null)
    {
        _provider = provider;
        _keyedServices = keyedServices;
        _options = options ?? new();
        _routeResolver = new(_options);
        _logger = logger ?? NullLogger<ThemisDecisionRouter>.Instance;
        if (_options.MaxLoaded <= 0)
            throw new ArgumentOutOfRangeException(nameof(options));
        _agentCache = new(
            ResolveProvider,
            _routeResolver.CanonicalModel,
            _options.RouteUnspecifiedRequestsToDefaultModel,
            _options.MaxLoaded,
            _logger);
    }

    /// <summary>Gets model identifiers currently loaded, ordered by recent use.</summary>
    public IReadOnlyList<string> Loaded => _agentCache.Loaded;

    /// <summary>Loads or reuses an agent for a model.</summary>
    /// <param name="model">Model identifier or alias.</param>
    /// <returns>The loaded decision agent.</returns>
    public ThemisDecisionAgent Load(string model)
    {
        return _agentCache.Load(null, model);
    }

    /// <summary>Loads or reuses an agent for the provider and model selected by a request.</summary>
    /// <param name="request">Request identifying the provider and model to load.</param>
    /// <returns>The loaded decision agent.</returns>
    public ThemisDecisionAgent LoadRouted(RouteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = RouteRouted(request);
        return _agentCache.Load(route.ProviderKey, route.Model);
    }
    /// <summary>Loads a set of models and returns their agents.</summary>
    /// <param name="models">Models to load, or the configured default model for a single-model provider and standard set otherwise.</param>
    /// <returns>The loaded agents in requested order.</returns>
    public IReadOnlyList<ThemisDecisionAgent> Preload(IEnumerable<string>? models = null)
    {
        string[] defaultModels = _options.RouteUnspecifiedRequestsToDefaultModel
            ? [_options.DefaultModel]
            : ["english", "multilingual", "themis"];
        return _agentCache.Preload(models, defaultModels);
    }

    /// <summary>Associates an existing agent with a model.</summary>
    /// <param name="model">Model identifier or alias.</param>
    /// <param name="agent">Agent to attach.</param>
    public void Attach(string model, ThemisDecisionAgent agent)
    {
        _agentCache.Attach(model, agent);
    }

    /// <summary>Associates an existing agent with a routed provider and model.</summary>
    /// <param name="request">Request identifying the provider and model.</param>
    /// <param name="agent">Agent to attach.</param>
    public void AttachRouted(RouteRequest request, ThemisDecisionAgent agent)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = RouteRouted(request);
        _agentCache.AttachRouted(route.ProviderKey, route.Model, agent);
    }

    /// <summary>Unloads one model or clears all loaded agents.</summary>
    /// <param name="model">Model identifier to unload, or null for all models.</param>
    public void Unload(string? model = null)
    {
        _agentCache.Unload(model);
    }

    /// <summary>Unloads the agent associated with a routed provider and model.</summary>
    /// <param name="request">Request identifying the provider and model to unload.</param>
    public void UnloadRouted(RouteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = RouteRouted(request);
        _agentCache.UnloadRouted(route.ProviderKey, route.Model);
    }

    /// <summary>Routes and evaluates a decision request.</summary>
    /// <param name="request">Decision request to evaluate using the unkeyed provider.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The response with routing metadata.</returns>
    public async Task<DecisionResponse> PredictAsync(DecisionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = Route(request);
        using var activity = DecisionInferenceDiagnostics.ActivitySource.StartActivity("decision.route");
        activity?.SetTag("routing.reason", route.Reason);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Routed decision request to {ModelId} using {RoutingReason}",
                route.Model,
                route.Reason);
        try
        {
            var response = await _agentCache.Load(null, route.Model)
                .PredictAsync(request, cancellationToken)
                .ConfigureAwait(false);
            activity?.SetTag("outcome", "success");
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Decision inference completed for {ModelId} with {QuestionCount} questions and {InputTokens} input tokens",
                    route.Model,
                    request.Questions.Count,
                    response.Usage.InputTokens);
            return response with { Routing = route };
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag("outcome", "canceled");
            activity?.SetStatus(ActivityStatusCode.Error, "canceled");
            throw;
        }
        catch (Exception exception)
        {
            activity?.SetTag("outcome", "failure");
            activity?.SetStatus(ActivityStatusCode.Error);
            _logger.LogError(exception, "Decision inference failed for model {ModelId}", route.Model);
            throw;
        }
    }

    /// <summary>Routes and evaluates a decision request through the selected provider.</summary>
    /// <param name="request">Request containing the decision and optional provider key.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The response with provider and model routing metadata.</returns>
    public async Task<DecisionResponse> PredictRoutedAsync(RouteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = RouteRouted(request);
        using var activity = DecisionInferenceDiagnostics.ActivitySource.StartActivity("decision.route");
        activity?.SetTag("routing.reason", route.Reason);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Routed decision request to {ModelId} using provider {ProviderKey} and {RoutingReason}",
                route.Model,
                route.ProviderKey,
                route.Reason);
        try
        {
            var response = await _agentCache.Load(route.ProviderKey, route.Model)
                .PredictAsync(request.Request, cancellationToken)
                .ConfigureAwait(false);
            activity?.SetTag("outcome", "success");
            return response with { Routing = route };
        }
        catch (OperationCanceledException)
        {
            activity?.SetTag("outcome", "canceled");
            activity?.SetStatus(ActivityStatusCode.Error, "canceled");
            throw;
        }
        catch (Exception exception)
        {
            activity?.SetTag("outcome", "failure");
            activity?.SetStatus(ActivityStatusCode.Error);
            _logger.LogError(
                exception,
                "Decision inference failed for model {ModelId} using provider {ProviderKey}",
                route.Model,
                route.ProviderKey);
            throw;
        }
    }

    /// <summary>Evaluates independent decision requests with a bounded number of concurrent provider calls.</summary>
    /// <param name="requests">Decision requests to evaluate in input order.</param>
    /// <param name="maxConcurrency">Maximum number of provider calls active at once; defaults to one.</param>
    /// <param name="cancellationToken">Token used to cancel the batch.</param>
    /// <returns>One ordered result for each input, including request-specific inference errors.</returns>
    public Task<IReadOnlyList<DecisionInferenceBatchItemResult>> PredictBatchAsync(
        IReadOnlyList<DecisionRequest> requests,
        int maxConcurrency = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        return PredictBatchCoreAsync(
            requests.Select(static request => new RouteRequest(request)).ToArray(),
            maxConcurrency,
            cancellationToken);
    }

    /// <summary>Evaluates routed requests with a bounded number of concurrent provider calls.</summary>
    /// <param name="requests">Routed decision requests to evaluate in input order.</param>
    /// <param name="maxConcurrency">Maximum number of provider calls active at once; defaults to one.</param>
    /// <param name="cancellationToken">Token used to cancel the batch.</param>
    /// <returns>One ordered result for each input, including request-specific inference errors.</returns>
    public Task<IReadOnlyList<DecisionInferenceBatchItemResult>> PredictRoutedBatchAsync(
        IReadOnlyList<RouteRequest> requests,
        int maxConcurrency = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        return PredictBatchCoreAsync(requests, maxConcurrency, cancellationToken);
    }

    private async Task<IReadOnlyList<DecisionInferenceBatchItemResult>> PredictBatchCoreAsync(
        IReadOnlyList<RouteRequest> requests,
        int maxConcurrency,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency, nameof(maxConcurrency));
        using var activity = DecisionInferenceDiagnostics.ActivitySource.StartActivity("decision.batch");
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Starting decision batch with {RequestCount} requests and maximum concurrency {MaxConcurrency}",
                requests.Count,
                maxConcurrency);

        var routes = new RoutingMetadata[requests.Count];
        for (var index = 0; index < requests.Count; index++)
        {
            ArgumentNullException.ThrowIfNull(requests[index]);
            routes[index] = RouteRouted(requests[index]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var providerGroup in routes.GroupBy(static route => route.ProviderKey, StringComparer.Ordinal))
        {
            var provider = ResolveProvider(providerGroup.Key);
            if (provider is IDecisionInferenceBatchInitializer initializer)
            {
                var models = providerGroup.Select(static route => route.Model)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                try
                {
                    await initializer.PrepareBatchAsync(models, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    if (providerGroup.Key is null)
                        _logger.LogError(
                            exception,
                            "Failed to initialize the decision provider for a batch of {ModelCount} models",
                            models.Length);
                    else
                        _logger.LogError(
                            exception,
                            "Failed to initialize the decision provider {ProviderKey} for a batch of {ModelCount} models",
                            providerGroup.Key,
                            models.Length);
                    throw;
                }
            }
        }

        using var concurrencyGate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var tasks = Enumerable.Range(0, requests.Count)
            .Select(index => PredictBatchItemAsync(
                requests[index].Request,
                routes[index],
                index,
                concurrencyGate,
                cancellationToken))
            .ToArray();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Completed decision batch with {RequestCount} requests and {FailureCount} failures",
                results.Length,
                results.Count(static result => !result.IsSuccess));
        activity?.SetTag("outcome", results.All(static result => result.IsSuccess) ? "success" : "partial_failure");
        return results;
    }

    /// <summary>Selects a model and explains the routing decision.</summary>
    /// <param name="request">Decision request to route.</param>
    /// <returns>Metadata describing the selected route.</returns>
    public RoutingMetadata Route(DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _routeResolver.Route(request);
    }

    /// <summary>Selects a model and provider and explains the routing decision.</summary>
    /// <param name="request">Routed decision request.</param>
    /// <returns>Metadata describing the selected provider and model.</returns>
    public RoutingMetadata RouteRouted(RouteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _routeResolver.RouteRouted(request);
    }

    private async Task<DecisionInferenceBatchItemResult> PredictBatchItemAsync(
        DecisionRequest request,
        RoutingMetadata route,
        int index,
        SemaphoreSlim concurrencyGate,
        CancellationToken cancellationToken)
    {
        await concurrencyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var response = await _agentCache.Load(route.ProviderKey, route.Model)
                    .PredictAsync(request, cancellationToken)
                    .ConfigureAwait(false);
                return new DecisionInferenceBatchItemResult(index, route, response with { Routing = route }, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (!IsFatal(exception))
            {
                _logger.LogError(
                    exception,
                    "Decision batch item {BatchIndex} failed for model {ModelId}",
                    index,
                    route.Model);
                return new DecisionInferenceBatchItemResult(index, route, null, exception);
            }
        }
        finally
        {
            concurrencyGate.Release();
        }
    }

    private static bool IsFatal(Exception exception) =>
        exception is OutOfMemoryException or StackOverflowException or AccessViolationException or AppDomainUnloadedException;

    private IDecisionInferenceProvider ResolveProvider(string? providerKey)
    {
        if (providerKey is null)
            return _provider
                ?? throw new InvalidOperationException(
                    "No unkeyed IDecisionInferenceProvider is registered. Supply a provider key in RouteRequest.");

        return (_keyedServices
                ?? throw new InvalidOperationException(
                    "This decision router was not created with keyed provider resolution."))
            .GetRequiredKeyedService<IDecisionInferenceProvider>(providerKey);
    }
}

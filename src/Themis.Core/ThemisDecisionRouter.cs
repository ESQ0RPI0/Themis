using System.Collections.Concurrent;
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
    private readonly ILogger<ThemisDecisionRouter> _logger;
    private readonly ConcurrentDictionary<AgentCacheKey, ThemisDecisionAgent> _agents =
        new(AgentCacheKeyComparer.Instance);
    private readonly List<AgentCacheKey> _usage = [];
    private readonly SemaphoreSlim _cacheSemaphore = new(1, 1);
    private int _maxLoaded;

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
        _logger = logger ?? NullLogger<ThemisDecisionRouter>.Instance;
        if (_options.MaxLoaded <= 0)
            throw new ArgumentOutOfRangeException(nameof(options));

        _maxLoaded = _options.MaxLoaded;
    }

    /// <summary>Gets model identifiers currently loaded, ordered by recent use.</summary>
    public IReadOnlyList<string> Loaded
    {
        get
        {
            _cacheSemaphore.Wait();
            try
            {
                return _usage.Select(static key => key.Model).ToArray();
            }
            finally
            {
                _cacheSemaphore.Release();
            }
        }
    }

    /// <summary>Loads or reuses an agent for a model.</summary>
    /// <param name="model">Model identifier or alias.</param>
    /// <returns>The loaded decision agent.</returns>
    public ThemisDecisionAgent Load(string model)
    {
        return Load(null, model);
    }

    /// <summary>Loads or reuses an agent for the provider and model selected by a request.</summary>
    /// <param name="request">Request identifying the provider and model to load.</param>
    /// <returns>The loaded decision agent.</returns>
    public ThemisDecisionAgent LoadRouted(RouteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = RouteRouted(request);
        return Load(route.ProviderKey, route.Model);
    }

    private ThemisDecisionAgent Load(string? providerKey, string model)
    {
        var canonical = _options.RouteUnspecifiedRequestsToDefaultModel
            ? model.Trim()
            : CanonicalModel(model);

        var cacheKey = new AgentCacheKey(providerKey, canonical);
        _cacheSemaphore.Wait();
        try
        {
            var isNewAgent = !_agents.ContainsKey(cacheKey);
            var agent = _agents.GetOrAdd(
                cacheKey,
                key => new ThemisDecisionAgent(key.Model, ResolveProvider(key.ProviderKey)));
            if (isNewAgent && _logger.IsEnabled(LogLevel.Information))
            {
                if (providerKey is null)
                    _logger.LogInformation("Loaded decision agent for model {ModelId}", canonical);
                else
                    _logger.LogInformation(
                        "Loaded decision agent for model {ModelId} using provider {ProviderKey}",
                        canonical,
                        providerKey);
            }
            Touch(cacheKey);
            Evict();
            return agent;
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }
    /// <summary>Loads a set of models and returns their agents.</summary>
    /// <param name="models">Models to load, or the configured default model for a single-model provider and standard set otherwise.</param>
    /// <returns>The loaded agents in requested order.</returns>
    public IReadOnlyList<ThemisDecisionAgent> Preload(IEnumerable<string>? models = null)
    {
        var selected = models?.ToArray() ??
            (_options.RouteUnspecifiedRequestsToDefaultModel
                ? [_options.DefaultModel]
                : ["english", "multilingual", "themis"]);
        _cacheSemaphore.Wait();
        try
        {
            _maxLoaded = Math.Max(_maxLoaded, selected.Length);
        }
        finally
        {
            _cacheSemaphore.Release();
        }

        return selected.Select(Load).ToArray();
    }

    /// <summary>Associates an existing agent with a model.</summary>
    /// <param name="model">Model identifier or alias.</param>
    /// <param name="agent">Agent to attach.</param>
    public void Attach(string model, ThemisDecisionAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        var canonical = CanonicalModel(model);
        _cacheSemaphore.Wait();
        try
        {
            var key = new AgentCacheKey(null, canonical);
            _agents[key] = agent;
            _maxLoaded = Math.Max(_maxLoaded, _agents.Count);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Attached decision agent for model {ModelId}", canonical);
            Touch(key);
            Evict();
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>Associates an existing agent with a routed provider and model.</summary>
    /// <param name="request">Request identifying the provider and model.</param>
    /// <param name="agent">Agent to attach.</param>
    public void AttachRouted(RouteRequest request, ThemisDecisionAgent agent)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(agent);
        var route = RouteRouted(request);
        var key = new AgentCacheKey(route.ProviderKey, route.Model);
        _cacheSemaphore.Wait();
        try
        {
            _agents[key] = agent;
            _maxLoaded = Math.Max(_maxLoaded, _agents.Count);
            Touch(key);
            Evict();
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>Unloads one model or clears all loaded agents.</summary>
    /// <param name="model">Model identifier to unload, or null for all models.</param>
    public void Unload(string? model = null)
    {
        _cacheSemaphore.Wait();
        try
        {
            if (model is null)
            {
                if (!_agents.IsEmpty && _logger.IsEnabled(LogLevel.Information))
                    _logger.LogInformation("Unloaded all decision agents ({ModelCount})", _agents.Count);
                _agents.Clear();
                _usage.Clear();
                return;
            }

            var key = new AgentCacheKey(null, CanonicalModel(model));
            if (_agents.TryRemove(key, out _) && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Unloaded decision agent for model {ModelId}", key.Model);
            RemoveUsage(key);
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>Unloads the agent associated with a routed provider and model.</summary>
    /// <param name="request">Request identifying the provider and model to unload.</param>
    public void UnloadRouted(RouteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = RouteRouted(request);
        var key = new AgentCacheKey(route.ProviderKey, route.Model);
        _cacheSemaphore.Wait();
        try
        {
            if (_agents.TryRemove(key, out _) && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Unloaded decision agent for model {ModelId} using provider {ProviderKey}",
                    key.Model,
                    key.ProviderKey);
            RemoveUsage(key);
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>Routes and evaluates a decision request.</summary>
    /// <param name="request">Decision request to evaluate using the unkeyed provider.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The response with routing metadata.</returns>
    public async Task<DecisionResponse> PredictAsync(DecisionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var route = Route(request);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Routed decision request to {ModelId} using {RoutingReason}",
                route.Model,
                route.Reason);
        try
        {
            var response = await Load(route.Model).PredictAsync(request, cancellationToken).ConfigureAwait(false);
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
            throw;
        }
        catch (Exception exception)
        {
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
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Routed decision request to {ModelId} using provider {ProviderKey} and {RoutingReason}",
                route.Model,
                route.ProviderKey,
                route.Reason);
        try
        {
            var response = await Load(route.ProviderKey, route.Model)
                .PredictAsync(request.Request, cancellationToken)
                .ConfigureAwait(false);
            return response with { Routing = route };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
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
        return results;
    }

    /// <summary>Selects a model and explains the routing decision.</summary>
    /// <param name="request">Decision request to route.</param>
    /// <returns>Metadata describing the selected route.</returns>
    public RoutingMetadata Route(DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.IsNullOrWhiteSpace(request.Model))
        {
            var model = _options.RouteUnspecifiedRequestsToDefaultModel
                ? request.Model.Trim()
                : CanonicalModel(request.Model);
            return new(model, "explicit model", request.Language);
        }

        if (_options.RouteUnspecifiedRequestsToDefaultModel)
            return new(_options.DefaultModel, "single-model provider", request.Language);

        if (string.Equals(request.Task, "typed_decisions", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.Task, "themis", StringComparison.OrdinalIgnoreCase))
            return new("themis", "explicit task", request.Language);

        var workflow = MatchTypedWorkflow(request);
        if (_options.AutoTaskDetection && workflow is not null) 
            return new("themis", $"exact typed-workflow detection: {workflow}", request.Language, Workflow: workflow);

        if (!string.IsNullOrWhiteSpace(request.Language)) 
            return RouteLanguage(request.Language, "explicit language");

        var stateText = DecisionRequestStateProjection.ToModelInputJson(request);
        if (string.IsNullOrWhiteSpace(stateText)) 
            return new(CanonicalModel(_options.DefaultModel), "default", _options.DefaultLanguage);

        var detected = LanguageDetector.Detect(stateText);
        return detected.Script is not "unknown" ? RouteLanguage(detected.Language, "detected language/script", detected) : new(CanonicalModel(_options.DefaultModel), "default", _options.DefaultLanguage);
    }

    /// <summary>Selects a model and provider and explains the routing decision.</summary>
    /// <param name="request">Routed decision request.</param>
    /// <returns>Metadata describing the selected provider and model.</returns>
    public RoutingMetadata RouteRouted(RouteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Request);
        if (request.ProviderKey is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(request.ProviderKey);
        return Route(request.Request) with { ProviderKey = request.ProviderKey };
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
                var response = await Load(route.ProviderKey, route.Model)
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

    private static RoutingMetadata RouteLanguage(string language, string reason, LanguageInfo? detected = null)
    {
        return new(language.Equals("en", StringComparison.OrdinalIgnoreCase) ? "english" : "multilingual", reason, language, detected?.Script);
    }

    private void Evict()
    {
        while (_agents.Count > _maxLoaded)
        {
            if (_usage.Count == 0)
                break;
            var old = _usage[0];
            RemoveUsage(old);
            if (_agents.TryRemove(old, out _) && _logger.IsEnabled(LogLevel.Information))
            {
                if (old.ProviderKey is null)
                    _logger.LogInformation(
                        "Evicted decision agent for model {ModelId} because the cache reached capacity {CacheCapacity}",
                        old.Model,
                        _maxLoaded);
                else
                    _logger.LogInformation(
                        "Evicted decision agent for model {ModelId} using provider {ProviderKey} because the cache reached capacity {CacheCapacity}",
                        old.Model,
                        old.ProviderKey,
                        _maxLoaded);
            }
        }
    }

    private void Touch(AgentCacheKey key)
    {
        RemoveUsage(key);
        _usage.Add(key);
    }

    private void RemoveUsage(AgentCacheKey key)
    {
        var index = _usage.FindIndex(existing => AgentCacheKeyComparer.Instance.Equals(existing, key));
        if (index >= 0)
            _usage.RemoveAt(index);
    }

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

    private static string? MatchTypedWorkflow(DecisionRequest request)
    {
        var ids = request.Questions.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var workflow in TypedWorkflows)
        {
            if (ids.SetEquals(workflow.Value))
                return workflow.Key;
        }

        return null;
    }

    private static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> TypedWorkflows =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            ["agent_trace_observability"] = new HashSet<string>(["action", "needs_review", "outcome", "risk", "urgency"]),
            ["customer_service"] = new HashSet<string>(["action", "category", "churn_risk", "needs_human", "urgency"]),
            ["invoice_processing"] = new HashSet<string>(["discrepancy_severity", "disposition", "duplicate", "matches_order", "urgency"]),
            ["security_incidents"] = new HashSet<string>(["credential_compromise", "disposition", "severity", "true_positive", "urgency"])
        };

    private static string CanonicalModel(string model)
    {
        return model.Trim().ToLowerInvariant() switch
        {
            "en" or "laya" or "base" or "default" => "english",
            "multi" or "ml" or "multilingual" or "laya-multilingual" => "multilingual",
            "typed" or "typed_decisions" or "themis" or "decisions" or "laya-themis" => "themis",
            var value => value
        };
    }

    private readonly record struct AgentCacheKey(string? ProviderKey, string Model);

    private sealed class AgentCacheKeyComparer : IEqualityComparer<AgentCacheKey>
    {
        public static AgentCacheKeyComparer Instance { get; } = new();

        public bool Equals(AgentCacheKey left, AgentCacheKey right) =>
            string.Equals(left.ProviderKey, right.ProviderKey, StringComparison.Ordinal) &&
            string.Equals(left.Model, right.Model, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(AgentCacheKey key) =>
            HashCode.Combine(
                key.ProviderKey is null ? 0 : StringComparer.Ordinal.GetHashCode(key.ProviderKey),
                StringComparer.OrdinalIgnoreCase.GetHashCode(key.Model));
    }
}

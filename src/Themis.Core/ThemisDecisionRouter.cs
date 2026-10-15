using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;

namespace Rldc.Core;

/// <summary>Routes decision requests and manages loaded decision agents.</summary>
public sealed class RldcDecisionRouter
{
    private readonly IDecisionInferenceProvider _provider;
    private readonly DecisionRouterOptions _options;
    private readonly ILogger<RldcDecisionRouter> _logger;
    private readonly ConcurrentDictionary<string, RldcDecisionAgent> _agents = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _usage = [];
    private readonly SemaphoreSlim _cacheSemaphore = new(1, 1);
    private int _maxLoaded;

    /// <summary>Creates a decision router.</summary>
    /// <param name="provider">Provider used to create decision agents.</param>
    /// <param name="options">Optional routing and cache settings.</param>
    /// <param name="logger">Optional logger for routing, cache, and inference events.</param>
    public RldcDecisionRouter(
        IDecisionInferenceProvider provider,
        DecisionRouterOptions? options = null,
        ILogger<RldcDecisionRouter>? logger = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _options = options ?? new();
        _logger = logger ?? NullLogger<RldcDecisionRouter>.Instance;
        if (_options.MaxLoaded <= 0) throw new ArgumentOutOfRangeException(nameof(options));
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
                return _usage.ToArray();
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
    public RldcDecisionAgent Load(string model)
    {
        var canonical = _options.RouteUnspecifiedRequestsToDefaultModel
            ? model.Trim()
            : CanonicalModel(model);
        _cacheSemaphore.Wait();
        try
        {
            var isNewAgent = !_agents.ContainsKey(canonical);
            var agent = _agents.GetOrAdd(canonical, value => new RldcDecisionAgent(value, _provider));
            if (isNewAgent && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Loaded decision agent for model {ModelId}", canonical);
            Touch(canonical);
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
    public IReadOnlyList<RldcDecisionAgent> Preload(IEnumerable<string>? models = null)
    {
        var selected = models?.ToArray() ??
            (_options.RouteUnspecifiedRequestsToDefaultModel
                ? [_options.DefaultModel]
                : ["english", "multilingual", "typed-decisions"]);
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
    public void Attach(string model, RldcDecisionAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        var canonical = CanonicalModel(model);
        _cacheSemaphore.Wait();
        try
        {
            _agents[canonical] = agent;
            _maxLoaded = Math.Max(_maxLoaded, _agents.Count);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Attached decision agent for model {ModelId}", canonical);
            Touch(canonical);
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

            var canonical = CanonicalModel(model);
            if (_agents.TryRemove(canonical, out _) && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Unloaded decision agent for model {ModelId}", canonical);
            _usage.Remove(canonical);
        }
        finally
        {
            _cacheSemaphore.Release();
        }
    }

    /// <summary>Routes and evaluates a decision request.</summary>
    /// <param name="request">Decision request to evaluate.</param>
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

    /// <summary>Evaluates independent decision requests with a bounded number of concurrent provider calls.</summary>
    /// <param name="requests">Decision requests to evaluate in input order.</param>
    /// <param name="maxConcurrency">Maximum number of provider calls active at once; defaults to one.</param>
    /// <param name="cancellationToken">Token used to cancel the batch.</param>
    /// <returns>One ordered result for each input, including request-specific inference errors.</returns>
    public async Task<IReadOnlyList<DecisionInferenceBatchItemResult>> PredictBatchAsync(
        IReadOnlyList<DecisionRequest> requests,
        int maxConcurrency = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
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
            routes[index] = Route(requests[index]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var models = routes.Select(static route => route.Model)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (models.Length > 0 && _provider is IDecisionInferenceBatchInitializer initializer)
        {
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
                _logger.LogError(
                    exception,
                    "Failed to initialize the decision provider for a batch of {ModelCount} models",
                    models.Length);
                throw;
            }
        }

        using var concurrencyGate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var tasks = Enumerable.Range(0, requests.Count)
            .Select(index => PredictBatchItemAsync(
                requests[index],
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

        if (string.Equals(request.Task, "typed_decisions", StringComparison.OrdinalIgnoreCase) || string.Equals(request.Task, "typed-decisions", StringComparison.OrdinalIgnoreCase)) 
            return new("typed-decisions", "explicit task", request.Language);

        var workflow = MatchTypedWorkflow(request);
        if (_options.AutoTaskDetection && workflow is not null) 
            return new("typed-decisions", $"exact typed-workflow detection: {workflow}", request.Language, Workflow: workflow);

        if (!string.IsNullOrWhiteSpace(request.Language)) 
            return RouteLanguage(request.Language, "explicit language");

        var stateText = DecisionRequestStateProjection.ToModelInputJson(request);
        if (string.IsNullOrWhiteSpace(stateText)) 
            return new(CanonicalModel(_options.DefaultModel), "default", _options.DefaultLanguage);

        var detected = LanguageDetector.Detect(stateText);
        return detected.Script is not "unknown" ? RouteLanguage(detected.Language, "detected language/script", detected) : new(CanonicalModel(_options.DefaultModel), "default", _options.DefaultLanguage);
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
                var response = await Load(route.Model).PredictAsync(request, cancellationToken).ConfigureAwait(false);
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
            var old = _usage.FirstOrDefault();
            if (old is null)
                break;
            _usage.Remove(old);
            if (_agents.TryRemove(old, out _) && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Evicted decision agent for model {ModelId} because the cache reached capacity {CacheCapacity}",
                    old,
                    _maxLoaded);
        }
    }

    private void Touch(string model)
    {
        _usage.Remove(model);
        _usage.Add(model);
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
            "typed" or "typed_decisions" or "typed-decisions" or "decisions" or "laya-typed-decisions" => "typed-decisions",
            var value => value
        };
    }
}

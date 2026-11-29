using Microsoft.ML.OnnxRuntime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Core.Configuration;
using Themis.Inference.Artifacts;
using Themis.Inference.Onnx;
using System.Diagnostics;
using Themis.Common.Exceptions;

namespace Themis.Inference.Providers;

/// <summary>Runs themis against a validated ONNX model bundle.</summary>
/// <remarks>
/// The provider owns its artifact bundle and delegates session lifecycle and execution to a session executor.
/// Transformers sequence-classification is a private contract path that shares the ONNX runtime and BPE components.
/// </remarks>
public sealed class OnnxDecisionInferenceProvider :
    IDecisionInferenceProvider,
    IDecisionInferenceBatchInitializer,
    IDisposable
{
    private static readonly ActivitySource DiagnosticActivities = new("Themis.Inference.Onnx");
    private readonly InferenceArtifactBundle _bundle;
    private readonly OnnxInferenceSessionExecutor _sessionExecutor;
    private readonly IOnnxDecisionContractHandler _contractHandler;
    private readonly ILogger<OnnxDecisionInferenceProvider> _logger;
    private readonly object _lifecycleLock = new();

    private int _activeInferenceCount;
    private bool _disposeStarted;
    private bool _disposed;

    /// <summary>Gets the model identifier declared by the loaded bundle.</summary>
    public string ModelId => _bundle.Manifest.ModelId;

    /// <summary>Initializes an ONNX provider using the default ONNX Runtime setup.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    public OnnxDecisionInferenceProvider(InferenceArtifactBundle bundle, RunOptions runOptions)
        : this(bundle, runOptions, new OnnxInferenceRuntimeInitializer(), null, null, null)
    {
    }

    /// <summary>Initializes an ONNX provider with a selected runtime initializer.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer)
        : this(bundle, runOptions, runtimeInitializer, null, null, null)
    {
    }

    /// <summary>Initializes an ONNX provider and creates category-specific loggers from the supplied factory.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    /// <param name="loggerFactory">Optional factory used to create provider and session loggers.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory)
        : this(bundle, runOptions, runtimeInitializer, loggerFactory, null, null)
    {
    }

    /// <summary>Initializes an ONNX provider with additional execution-provider policies.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    /// <param name="loggerFactory">Optional factory used to create provider and session loggers.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific selection, session, and run policies.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies)
        : this(bundle, runOptions, runtimeInitializer, loggerFactory, executionProviderPolicies, null)
    {
    }

    /// <summary>Initializes an ONNX provider with additional execution-provider policies.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    /// <param name="loggerFactory">Optional factory used to create provider and session loggers.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific selection, session, and run policies.</param>
    /// <param name="rlcdInputOptions">Optional token-budget policy for RLCD input preprocessing.</param>
    /// <param name="providerConfiguration">Optional provider-specific artifact path overrides.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies,
        RlcdInputOptions? rlcdInputOptions,
        ThemisProviderConfiguration? providerConfiguration = null)
        : this(
            bundle,
            runOptions,
            runtimeInitializer,
            loggerFactory,
            executionProviderPolicies,
            rlcdInputOptions,
            providerConfiguration,
            null)
    {
    }

    /// <summary>Initializes an ONNX provider with custom model-contract factories.</summary>
    /// <param name="bundle">Validated artifact bundle.</param>
    /// <param name="runOptions">Options for running the ONNX model. Ownership transfers to the provider.</param>
    /// <param name="runtimeInitializer">Runtime initialization performed before the session is created.</param>
    /// <param name="loggerFactory">Optional factory used to create provider and session loggers.</param>
    /// <param name="executionProviderPolicies">Optional provider-specific selection, session, and run policies.</param>
    /// <param name="rlcdInputOptions">Optional token-budget policy for RLCD input preprocessing.</param>
    /// <param name="providerConfiguration">Optional provider-specific artifact path overrides.</param>
    /// <param name="contractFactories">Optional custom model-contract factories; matching factories override built-ins.</param>
    public OnnxDecisionInferenceProvider(
        InferenceArtifactBundle bundle,
        RunOptions runOptions,
        IInferenceRuntimeInitializer runtimeInitializer,
        ILoggerFactory? loggerFactory,
        IEnumerable<IOnnxExecutionProviderPolicy>? executionProviderPolicies,
        RlcdInputOptions? rlcdInputOptions,
        ThemisProviderConfiguration? providerConfiguration,
        IEnumerable<IOnnxDecisionContractFactory>? contractFactories)
    {
        _bundle = bundle ?? throw new ArgumentNullException(nameof(bundle));
        var resolvedRlcdInputOptions = rlcdInputOptions ?? new RlcdInputOptions();
        _logger = loggerFactory?.CreateLogger<OnnxDecisionInferenceProvider>()
            ?? NullLogger<OnnxDecisionInferenceProvider>.Instance;
        if (!_bundle.Manifest.Runtime.Equals("onnx", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("OnnxDecisionInferenceProvider requires an onnx manifest runtime.");
        ArgumentNullException.ThrowIfNull(runOptions);
        ArgumentNullException.ThrowIfNull(runtimeInitializer);
        var runtimeConfiguration = runtimeInitializer.Configuration
            ?? throw new ThemisException("The inference runtime returned a null configuration.");
        if (runtimeConfiguration.ProfileFilePrefix is { } profileFilePrefix)
            ArgumentException.ThrowIfNullOrWhiteSpace(profileFilePrefix, nameof(profileFilePrefix));

        IOnnxDecisionContractHandler? contractHandler = null;
        OnnxInferenceSessionExecutor? sessionExecutor = null;
        try
        {
            var rlcdModelContract = _bundle.Manifest.RlcdModelContract;
            if (rlcdModelContract is not null)
                resolvedRlcdInputOptions.ValidateForSequenceLength(rlcdModelContract.SequenceLength);

            var tokenizerPath = string.IsNullOrWhiteSpace(_bundle.Manifest.TokenizerFile)
                ? null
                : ResolveArtifactPath(
                    _bundle,
                    _bundle.Manifest.TokenizerFile,
                    providerConfiguration,
                    "tokenizerFile");

            var modelPath = ResolveArtifactPath(
                _bundle,
                _bundle.Manifest.OnnxModelFile!,
                providerConfiguration,
                "onnxModelFile");

            var artifactPaths = _bundle.Manifest.Files.ToDictionary(
                static artifact => artifact.Path,
                artifact => _bundle.GetArtifactPath(artifact.Path),
                StringComparer.Ordinal);

            contractHandler = OnnxDecisionContractHandlerFactory.Create(
                new OnnxDecisionContractContext(
                    _bundle.Manifest,
                    artifactPaths,
                    modelPath,
                    tokenizerPath),
                contractFactories,
                resolvedRlcdInputOptions);

            sessionExecutor = new OnnxInferenceSessionExecutor(
                modelPath,
                runOptions,
                runtimeInitializer,
                runtimeConfiguration,
                contractHandler.FreeDimensionOverrides,
                ModelId,
                loggerFactory?.CreateLogger<OnnxInferenceSessionExecutor>()
                    ?? NullLogger<OnnxInferenceSessionExecutor>.Instance,
                executionProviderPolicies);

            _contractHandler = contractHandler;
            _sessionExecutor = sessionExecutor;

            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Loaded ONNX inference bundle {ModelId} with contract {ContractType}",
                    ModelId,
                    _bundle.Manifest.ContractType);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to load ONNX inference bundle {ModelId}",
                _bundle.Manifest.ModelId);
            try
            {
                contractHandler?.Dispose();
            }
            finally
            {
                try
                {
                    if (sessionExecutor is not null)
                        sessionExecutor.Dispose();
                    else
                        runOptions.Dispose();
                }
                finally
                {
                    _bundle.Dispose();
                }
            }

            if (exception is InvalidDataException or NotSupportedException or ThemisConfigurationException)
                throw;
            throw new InvalidDataException(
                $"ONNX model bundle '{_bundle.RootPath}' could not be loaded.",
                exception);
        }
    }

    /// <summary>Runs ONNX inference and maps typed logits to decision answers.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Model identifier requested by the router.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The typed decision response produced by the ONNX model.</returns>
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        request.ValidateEnvelope();
        BeginInference();
        try
        {
            var response = await InferCoreAsync(request, model, cancellationToken).ConfigureAwait(false);
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "ONNX inference completed for {ModelId} with {QuestionCount} questions, {InputTokens} input tokens, and {LatencyMilliseconds} ms",
                    model,
                    request.Questions.Count,
                    response.Usage.InputTokens,
                    response.Usage.LatencyMilliseconds);
            return response;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "ONNX inference failed for {ModelId} with {QuestionCount} questions",
                model,
                request.Questions.Count);
            throw;
        }
        finally
        {
            EndInference();
        }
    }

    /// <inheritdoc />
    public async Task PrepareBatchAsync(
        IReadOnlyList<string> models,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(models);
        if (models.Count == 0 ||
            !models.Any(model => ModelId.Equals(model, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        BeginInference();
        try
        {
            await _sessionExecutor.EnsureSessionAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            EndInference();
        }
    }

    private async Task<DecisionResponse> InferCoreAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        using var activity = DiagnosticActivities.StartActivity("Inference");
        activity?.SetTag("model", model);
        activity?.SetTag("question_count", request.Questions.Count);

        cancellationToken.ThrowIfCancellationRequested();
        if (!model.Equals(_bundle.Manifest.ModelId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Model '{model}' does not match bundle modelId '{_bundle.Manifest.ModelId}'.");

        var session = await _sessionExecutor.EnsureSessionAsync(cancellationToken).ConfigureAwait(false);
        var stopwatch = Stopwatch.StartNew();
        var response = await _contractHandler.InferAsync(
            request,
            session,
            _sessionExecutor,
            cancellationToken).ConfigureAwait(false);
        return WithLatency(response, stopwatch);
    }

    private static DecisionResponse WithLatency(DecisionResponse response, Stopwatch stopwatch)
    {
        stopwatch.Stop();
        return response with
        {
            Usage = response.Usage with { LatencyMilliseconds = stopwatch.Elapsed.TotalMilliseconds }
        };
    }

    internal static bool ShouldBatchRlcdQuestions(RlcdOnnxModelContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return contract.SupportsQuestionBatching;
    }

    /// <summary>Releases the ONNX session, run options, tokenizer, and bundle.</summary>
    public void Dispose()
    {
        using var activity = DiagnosticActivities.StartActivity("Session.Dispose");
        lock (_lifecycleLock)
        {
            if (_disposed)
                return;
            if (_disposeStarted)
            {
                while (!_disposed)
                    Monitor.Wait(_lifecycleLock);
                return;
            }

            _disposeStarted = true;
            activity?.SetTag("active_inferences", _activeInferenceCount);
            while (_activeInferenceCount > 0)
                Monitor.Wait(_lifecycleLock);
        }

        activity?.SetTag("session_created", _sessionExecutor.HasSession);
        activity?.SetTag("execution_provider", _sessionExecutor.ExecutionProviderName);
        try
        {
            try
            {
                _contractHandler.Dispose();
            }
            finally
            {
                try
                {
                    _sessionExecutor.Dispose();
                }
                finally
                {
                    _bundle.Dispose();
                }
            }
        }
        finally
        {
            lock (_lifecycleLock)
            {
                _disposed = true;
                Monitor.PulseAll(_lifecycleLock);
            }
        }
    }

    private void BeginInference()
    {
        lock (_lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(_disposeStarted || _disposed, this);
            _activeInferenceCount++;
        }
    }

    private static string ResolveArtifactPath(
        InferenceArtifactBundle bundle,
        string manifestPath,
        ThemisProviderConfiguration? providerConfiguration,
        string configurationProperty)
    {
        var configuredPath = providerConfiguration?.GetProperty<string>(configurationProperty);
        var relativePath = string.IsNullOrWhiteSpace(configuredPath)
            ? manifestPath
            : configuredPath;
        if (!bundle.Manifest.Files.Any(file => file.Path.Equals(relativePath, StringComparison.Ordinal)))
        {
            throw new ThemisConfigurationException(
                $"ONNX provider path '{relativePath}' for '{configurationProperty}' must name an artifact declared in the bundle manifest.");
        }

        return bundle.GetArtifactPath(relativePath);
    }

    private void EndInference()
    {
        lock (_lifecycleLock)
        {
            _activeInferenceCount--;
            if (_activeInferenceCount == 0)
                Monitor.PulseAll(_lifecycleLock);
        }
    }
}

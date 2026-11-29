using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Common.Exceptions;
using Themis.Inference.Tokenizers;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Runs typed decisions with a GGUF backbone served by an external llama.cpp process.</summary>
public class RlcdGgufDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly IGgufEmbeddingClient _embeddingClient;
    private readonly RlcdGgufBundle _bundle;
    private readonly IRlcdGgufDecisionContract _decisionContract;
    private readonly ILogger _logger;
    private readonly object _lifecycleLock = new();
    private int _activeInferenceCount;
    private bool _disposeStarted;
    private bool _disposed;

    /// <summary>Creates a provider for a packed RLCD GGUF bundle.</summary>
    /// <param name="httpClient">HTTP client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for bundle lifecycle and inference events.</param>
    public RlcdGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<RlcdGgufOptions> options,
        ILogger? logger = null)
        : this(httpClient, options, logger, null, null)
    {
    }

    /// <summary>Creates a GGUF provider with optional custom decision-contract factories.</summary>
    /// <param name="httpClient">HTTP client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for bundle lifecycle and inference events.</param>
    /// <param name="contractFactories">Optional factories that override or extend built-in contracts.</param>
    public RlcdGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<RlcdGgufOptions> options,
        ILogger? logger,
        IEnumerable<IRlcdGgufDecisionContractFactory>? contractFactories)
        : this(httpClient, options, logger, contractFactories, null)
    {
    }

    /// <summary>Creates a GGUF provider with custom contracts and an optional embedding runtime.</summary>
    /// <param name="httpClient">HTTP client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for bundle lifecycle and inference events.</param>
    /// <param name="contractFactories">Optional factories that override or extend built-in contracts.</param>
    /// <param name="embeddingClient">Optional caller-owned embedding runtime; otherwise the built-in llama.cpp client is used.</param>
    public RlcdGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<RlcdGgufOptions> options,
        ILogger? logger,
        IEnumerable<IRlcdGgufDecisionContractFactory>? contractFactories,
        IGgufEmbeddingClient? embeddingClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? NullLogger.Instance;
        ArgumentNullException.ThrowIfNull(options);
        var configuration = options.Value ?? throw new ThemisConfigurationException("RLCD GGUF options are missing.");
        var embeddingsEndpoint = configuration.EmbeddingsEndpoint;
        if (!embeddingsEndpoint.IsAbsoluteUri ||
            (embeddingsEndpoint.Scheme is not "http" and not "https") ||
            !string.IsNullOrEmpty(embeddingsEndpoint.Query) ||
            !string.IsNullOrEmpty(embeddingsEndpoint.Fragment))
        {
            throw new ThemisConfigurationException(
                "RlcdGgufOptions.EmbeddingsEndpoint must be an absolute HTTP or HTTPS URI without a query or fragment.");
        }
        _embeddingClient = embeddingClient ?? new LlamaCppEmbeddingClient(_httpClient, embeddingsEndpoint);

        var bundleDirectory = ResolveBundleDirectory(configuration.BundleDirectory);
        RlcdGgufBundle? bundle = null;
        IRlcdGgufDecisionContract? decisionContract = null;
        try
        {
            var registeredFactories = contractFactories?.ToArray() ?? [];
            bundle = RlcdGgufBundle.Load(bundleDirectory, registeredFactories);
            var tokenizerFile = ResolveOptionalArtifactPath(
                configuration.TokenizerFile,
                bundle.Manifest.TokenizerFile,
                nameof(configuration.TokenizerFile),
                bundle);
            var headFile = ResolveOptionalArtifactPath(
                configuration.HeadFile,
                bundle.Manifest.HeadFile,
                nameof(configuration.HeadFile),
                bundle);
            var artifactPaths = bundle.Manifest.Files.ToDictionary(
                static file => file.Path,
                file => bundle.GetArtifactPath(file.Path),
                StringComparer.OrdinalIgnoreCase);
            var context = new RlcdGgufDecisionContractContext(
                bundle.Manifest,
                artifactPaths,
                bundle.GetArtifactPath(bundle.Manifest.ModelFile),
                tokenizerFile is null ? null : bundle.GetArtifactPath(tokenizerFile),
                headFile is null ? null : bundle.GetArtifactPath(headFile));
            var matchingFactories = registeredFactories
                .Where(factory =>
                {
                    ArgumentNullException.ThrowIfNull(factory);
                    return factory.CanHandle(bundle.Manifest);
                })
                .ToArray();
            if (matchingFactories.Length > 1)
            {
                throw new InvalidDataException(
                    $"More than one registered GGUF decision contract factory supports model '{bundle.Manifest.ModelId}'.");
            }

            var factory = matchingFactories.SingleOrDefault();
            if (factory is null && bundle.Manifest.ContractType.Equals(
                    "rlcd-gguf-v1",
                    StringComparison.OrdinalIgnoreCase))
                factory = new RlcdGgufDecisionContractFactory();
            if (factory is null || !factory.CanHandle(bundle.Manifest))
                throw new NotSupportedException(
                    $"No GGUF decision contract factory supports contract '{bundle.Manifest.ContractType}'.");
            decisionContract = factory.Create(context)
                ?? throw new InvalidDataException(
                    $"GGUF decision contract factory for model '{bundle.Manifest.ModelId}' returned null.");
            _bundle = bundle;
            _decisionContract = decisionContract;
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Loaded RLCD GGUF model {ModelId} with hidden size {HiddenSize} and {LayerCount} head layers",
                    bundle.Manifest.ModelId,
                    bundle.Manifest.HiddenSize,
                    bundle.Manifest.HeadLayers);
        }
        catch (Exception exception)
        {
            try
            {
                decisionContract?.Dispose();
            }
            finally
            {
                try
                {
                    bundle?.Dispose();
                }
                finally
                {
                    _httpClient.Dispose();
                }
            }
            _logger.LogError(exception, "Failed to load RLCD GGUF model bundle");
            if (exception is InvalidDataException or
                IOException or
                UnauthorizedAccessException or
                JsonException or
                NotSupportedException or
                ArgumentException)
            {
                throw new InvalidDataException(
                    $"RLCD GGUF bundle '{bundleDirectory}' could not be loaded. Pack the model first or provide a valid local bundle.",
                    exception);
            }

            throw;
        }
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        BeginInference();
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentException.ThrowIfNullOrWhiteSpace(model);
            request.ValidateEnvelope();
            if (!_decisionContract.ModelId.Equals(model, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(
                    $"Model '{model}' does not match GGUF contract modelId '{_decisionContract.ModelId}'.");
            cancellationToken.ThrowIfCancellationRequested();

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var response = await _decisionContract.InferAsync(
                    request,
                    _embeddingClient,
                    cancellationToken).ConfigureAwait(false);
                stopwatch.Stop();
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug(
                        "RLCD GGUF inference completed for {ModelId} with {QuestionCount} questions, {InputTokens} input tokens, and {LatencyMilliseconds} ms",
                        _bundle.Manifest.ModelId,
                        request.Questions.Count,
                        response.Usage.InputTokens,
                        stopwatch.Elapsed.TotalMilliseconds);
                return response with
                {
                    Usage = response.Usage with { LatencyMilliseconds = stopwatch.Elapsed.TotalMilliseconds }
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "RLCD GGUF inference failed for {ModelId} with {QuestionCount} questions",
                    _bundle.Manifest.ModelId,
                    request.Questions.Count);
                throw;
            }
        }
        finally
        {
            EndInference();
        }
    }

    /// <summary>Disposes the HTTP client and releases the loaded RLCD bundle.</summary>
    public void Dispose()
    {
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
            while (_activeInferenceCount > 0)
                Monitor.Wait(_lifecycleLock);
        }

        try
        {
            try
            {
                _decisionContract.Dispose();
            }
            finally
            {
                try
                {
                    _httpClient.Dispose();
                }
                finally
                {
                    _bundle.Dispose();
                    if (_logger.IsEnabled(LogLevel.Information))
                        _logger.LogInformation(
                            "Disposed RLCD GGUF provider for {ModelId}",
                            _bundle.Manifest.ModelId);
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

    private static string ResolveBundleDirectory(string? configuredDirectory)
    {
        var path = configuredDirectory;
        if (string.IsNullOrWhiteSpace(path))
            path = Environment.GetEnvironmentVariable(RlcdGgufModelPacker.ModelPathEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(path))
            throw new ThemisConfigurationException(
                $"Set {RlcdGgufModelPacker.ModelPathEnvironmentVariable} or RlcdGgufOptions.BundleDirectory to an absolute bundle directory.");

        if (!Path.IsPathRooted(path))
            throw new ThemisConfigurationException(
                $"{RlcdGgufModelPacker.ModelPathEnvironmentVariable} must contain an absolute bundle directory path.");
        return Path.GetFullPath(path);
    }

    private static string? ResolveOptionalArtifactPath(
        string? configuredPath,
        string? manifestPath,
        string settingName,
        RlcdGgufBundle bundle)
    {
        var path = string.IsNullOrWhiteSpace(configuredPath) ? manifestPath : configuredPath;
        if (string.IsNullOrWhiteSpace(path))
            return null;
        if (!bundle.Manifest.Files.Any(file => file.Path.Equals(path, StringComparison.Ordinal)))
        {
            throw new ThemisConfigurationException(
                $"RlcdGgufOptions.{settingName} must name an artifact declared in the GGUF bundle manifest.");
        }

        return path;
    }

    private void BeginInference()
    {
        lock (_lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(_disposeStarted || _disposed, this);
            _activeInferenceCount++;
        }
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

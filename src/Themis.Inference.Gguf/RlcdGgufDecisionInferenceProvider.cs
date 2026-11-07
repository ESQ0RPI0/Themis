using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Inference.Decisions;
using Themis.Inference.Tokenizers;
using Themis.Common.Exceptions;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Runs typed decisions with a GGUF backbone served by an external llama.cpp process.</summary>
public class RlcdGgufDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly Uri _embeddingsEndpoint;
    private readonly RlcdGgufBundle _bundle;
    private readonly ThemisRlcdTokenizer _tokenizer;
    private readonly RlcdGgufDecisionHead _head;
    private readonly ILogger _logger;
    private bool _disposed;

    /// <summary>Creates a provider for a packed RLCD GGUF bundle.</summary>
    /// <param name="httpClient">HTTP client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for bundle lifecycle and inference events.</param>
    public RlcdGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<RlcdGgufOptions> options,
        ILogger? logger = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? NullLogger.Instance;
        ArgumentNullException.ThrowIfNull(options);
        var configuration = options.Value ?? throw new ThemisConfigurationException("RLCD GGUF options are missing.");
        _embeddingsEndpoint = configuration.EmbeddingsEndpoint;
        if (!_embeddingsEndpoint.IsAbsoluteUri ||
            (_embeddingsEndpoint.Scheme is not "http" and not "https") ||
            !string.IsNullOrEmpty(_embeddingsEndpoint.Query) ||
            !string.IsNullOrEmpty(_embeddingsEndpoint.Fragment))
        {
            throw new ThemisConfigurationException(
                "RlcdGgufOptions.EmbeddingsEndpoint must be an absolute HTTP or HTTPS URI without a query or fragment.");
        }

        var bundleDirectory = ResolveBundleDirectory(configuration.BundleDirectory);
        try
        {
            _bundle = RlcdGgufBundle.Load(bundleDirectory);
            var tokenizerFile = ResolveArtifactPath(
                configuration.TokenizerFile,
                _bundle.Manifest.TokenizerFile,
                nameof(configuration.TokenizerFile));
            var headFile = ResolveArtifactPath(
                configuration.HeadFile,
                _bundle.Manifest.HeadFile,
                nameof(configuration.HeadFile));
            _tokenizer = ThemisRlcdTokenizer.Load(_bundle.GetArtifactPath(tokenizerFile));
            _head = new RlcdGgufDecisionHead(
                _bundle.GetArtifactPath(headFile),
                _bundle.Manifest.HiddenSize,
                _bundle.Manifest.HeadLayers);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Loaded RLCD GGUF model {ModelId} with hidden size {HiddenSize} and {LayerCount} head layers",
                    _bundle.Manifest.ModelId,
                    _bundle.Manifest.HiddenSize,
                    _bundle.Manifest.HeadLayers);
        }
        catch (Exception exception) when (
            exception is InvalidDataException or
                IOException or
                UnauthorizedAccessException or
                JsonException or
                NotSupportedException or
                ArgumentException)
        {
            _logger.LogError(exception, "Failed to load RLCD GGUF model bundle");
            throw new InvalidDataException(
                $"RLCD GGUF bundle '{bundleDirectory}' could not be loaded. Pack the model first or provide a valid local bundle.",
                exception);
        }
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var rows = RlcdGgufInputBuilder.CreateRows(request, _bundle.Manifest, _tokenizer, cancellationToken);
            // Send every question's tokens together so the embedding server handles one request per decision.
            var tokenSequences = rows.Select(static row => row.TokenIds).ToArray();
            var embeddingsByQuestion = await GetEmbeddingsAsync(tokenSequences, cancellationToken)
                .ConfigureAwait(false);
            var logits = new float[rows.Count][];
            var inputTokens = 0;
            for (var index = 0; index < rows.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = rows[index];
                logits[index] = _head.Score(
                    embeddingsByQuestion[index],
                    row.MarkerPositions,
                    row.QuestionType,
                    cancellationToken);
                inputTokens = checked(inputTokens + row.TokenIds.Count);
            }

            var answers = DecisionAnswerMapper.MapRlcd(
                request,
                logits,
                _bundle.Manifest.Temperature,
                _bundle.Manifest.TemperatureByOptions);
            stopwatch.Stop();
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "RLCD GGUF inference completed for {ModelId} with {QuestionCount} questions, {InputTokens} input tokens, and {LatencyMilliseconds} ms",
                    _bundle.Manifest.ModelId,
                    request.Questions.Count,
                    inputTokens,
                    stopwatch.Elapsed.TotalMilliseconds);
            return new DecisionResponse(
                answers,
                _bundle.Manifest.ModelId,
                new DecisionUsage(inputTokens, request.Questions.Count, stopwatch.Elapsed.TotalMilliseconds));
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

    /// <summary>Disposes the HTTP client and releases the loaded RLCD bundle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _httpClient.Dispose();
        _bundle.Dispose();
        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation("Disposed RLCD GGUF provider for {ModelId}", _bundle.Manifest.ModelId);
        _disposed = true;
    }

    private async Task<IReadOnlyList<IReadOnlyList<float[]>>> GetEmbeddingsAsync(
        IReadOnlyList<IReadOnlyList<int>> tokenSequences,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            _embeddingsEndpoint,
            new EmbeddingsRequest(tokenSequences),
            cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new HttpRequestException(
                $"The llama.cpp embeddings endpoint returned {(int)response.StatusCode} " +
                $"{response.ReasonPhrase}: {detail}",
                null,
                response.StatusCode);
        }

        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        var embeddingsByQuestion = LlamaCppEmbeddingResponseParser.ReadBatch(
            document.RootElement,
            tokenSequences.Count);
        for (var questionIndex = 0; questionIndex < tokenSequences.Count; questionIndex++)
        {
            var embeddings = embeddingsByQuestion[questionIndex];
            if (embeddings.Count != tokenSequences[questionIndex].Count)
            {
                throw new InvalidDataException(
                    $"The llama.cpp embeddings endpoint returned {embeddings.Count} token vectors for " +
                    $"{tokenSequences[questionIndex].Count} input tokens in question {questionIndex}.");
            }

            foreach (var embedding in embeddings)
            {
                if (embedding.Length != _bundle.Manifest.HiddenSize ||
                    embedding.Any(static value => !float.IsFinite(value)))
                    throw new InvalidDataException("The llama.cpp endpoint returned an invalid RLCD token embedding.");
            }
        }

        return embeddingsByQuestion;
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

    private string ResolveArtifactPath(string? configuredPath, string manifestPath, string settingName)
    {
        var path = string.IsNullOrWhiteSpace(configuredPath) ? manifestPath : configuredPath;
        if (!_bundle.Manifest.Files.Any(file => file.Path.Equals(path, StringComparison.Ordinal)))
        {
            throw new ThemisConfigurationException(
                $"RlcdGgufOptions.{settingName} must name an artifact declared in the GGUF bundle manifest.");
        }

        return path;
    }

    private sealed record EmbeddingsRequest(IReadOnlyList<IReadOnlyList<int>> Content);
}

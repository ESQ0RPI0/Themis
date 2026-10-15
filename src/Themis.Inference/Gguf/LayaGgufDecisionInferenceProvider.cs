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
using Themis.Inference.Onnx;
using Themis.Inference.Tokenizers;

namespace Themis.Inference.Gguf;

/// <summary>Runs Laya themis with a GGUF backbone served by an external llama.cpp process.</summary>
public sealed class LayaGgufDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly Uri _embeddingsEndpoint;
    private readonly LayaGgufBundle _bundle;
    private readonly ThemisLayaTokenizer _tokenizer;
    private readonly LayaGgufDecisionHead _head;
    private readonly ILogger<LayaGgufDecisionInferenceProvider> _logger;
    private bool _disposed;

    /// <summary>Creates a provider for a packed Laya GGUF bundle.</summary>
    /// <param name="httpClient">HTTP client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Endpoint and local bundle configuration.</param>
    /// <param name="logger">Optional logger for bundle lifecycle and inference events.</param>
    public LayaGgufDecisionInferenceProvider(
        HttpClient httpClient,
        IOptions<LayaGgufOptions> options,
        ILogger<LayaGgufDecisionInferenceProvider>? logger = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? NullLogger<LayaGgufDecisionInferenceProvider>.Instance;
        ArgumentNullException.ThrowIfNull(options);
        var configuration = options.Value ?? throw new InvalidOperationException("Laya GGUF options are missing.");
        _embeddingsEndpoint = configuration.EmbeddingsEndpoint;
        if (!_embeddingsEndpoint.IsAbsoluteUri ||
            (_embeddingsEndpoint.Scheme is not "http" and not "https") ||
            !string.IsNullOrEmpty(_embeddingsEndpoint.Query) ||
            !string.IsNullOrEmpty(_embeddingsEndpoint.Fragment))
        {
            throw new InvalidOperationException(
                "LayaGgufOptions.EmbeddingsEndpoint must be an absolute HTTP or HTTPS URI without a query or fragment.");
        }

        var bundleDirectory = ResolveBundleDirectory(configuration.BundleDirectory);
        try
        {
            _bundle = LayaGgufBundle.Load(bundleDirectory);
            _tokenizer = ThemisLayaTokenizer.Load(_bundle.GetArtifactPath(_bundle.Manifest.TokenizerFile));
            _head = new LayaGgufDecisionHead(
                _bundle.GetArtifactPath(_bundle.Manifest.HeadFile),
                _bundle.Manifest.HiddenSize,
                _bundle.Manifest.HeadLayers);
            if (_logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation(
                    "Loaded Laya GGUF model {ModelId} with hidden size {HiddenSize} and {LayerCount} head layers",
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
            _logger.LogError(exception, "Failed to load Laya GGUF model bundle");
            throw new InvalidDataException(
                $"Laya GGUF bundle '{bundleDirectory}' could not be loaded. Pack the model first or provide a valid local bundle.",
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
            var rows = LayaGgufInputBuilder.CreateRows(request, _bundle.Manifest, _tokenizer, cancellationToken);
            var logits = new float[rows.Count][];
            var inputTokens = 0;
            for (var index = 0; index < rows.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = rows[index];
                var embeddings = await GetEmbeddingsAsync(row.TokenIds, cancellationToken).ConfigureAwait(false);
                logits[index] = _head.Score(
                    embeddings,
                    row.MarkerPositions,
                    row.QuestionType,
                    cancellationToken);
                inputTokens = checked(inputTokens + row.TokenIds.Count);
            }

            var answers = OnnxDecisionAnswerMapper.MapLaya(
                request,
                logits,
                _bundle.Manifest.Temperature,
                _bundle.Manifest.TemperatureByOptions);
            stopwatch.Stop();
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Laya GGUF inference completed for {ModelId} with {QuestionCount} questions, {InputTokens} input tokens, and {LatencyMilliseconds} ms",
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
                "Laya GGUF inference failed for {ModelId} with {QuestionCount} questions",
                _bundle.Manifest.ModelId,
                request.Questions.Count);
            throw;
        }
    }

    /// <summary>Disposes the HTTP client and releases the loaded Laya bundle.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _httpClient.Dispose();
        _bundle.Dispose();
        if (_logger.IsEnabled(LogLevel.Information))
            _logger.LogInformation("Disposed Laya GGUF provider for {ModelId}", _bundle.Manifest.ModelId);
        _disposed = true;
    }

    private async Task<IReadOnlyList<float[]>> GetEmbeddingsAsync(
        IReadOnlyList<int> tokenIds,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            _embeddingsEndpoint,
            new EmbeddingsRequest([tokenIds]),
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
        var embeddings = LlamaCppEmbeddingResponseParser.Read(document.RootElement);
        if (embeddings.Count != tokenIds.Count)
        {
            throw new InvalidDataException(
                $"The llama.cpp embeddings endpoint returned {embeddings.Count} token vectors for " +
                $"{tokenIds.Count} input tokens.");
        }

        foreach (var embedding in embeddings)
        {
            if (embedding.Length != _bundle.Manifest.HiddenSize ||
                embedding.Any(static value => !float.IsFinite(value)))
                throw new InvalidDataException("The llama.cpp endpoint returned an invalid Laya token embedding.");
        }

        return embeddings;
    }

    private static string ResolveBundleDirectory(string? configuredDirectory)
    {
        var path = configuredDirectory;
        if (string.IsNullOrWhiteSpace(path))
            path = Environment.GetEnvironmentVariable(LayaGgufModelPacker.ModelPathEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(path))
        {
            path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Rldc",
                "models",
                "laya-gguf");
        }

        if (!Path.IsPathRooted(path))
            throw new InvalidOperationException(
                $"{LayaGgufModelPacker.ModelPathEnvironmentVariable} must contain an absolute bundle directory path.");
        return Path.GetFullPath(path);
    }

    private sealed record EmbeddingsRequest(IReadOnlyList<IReadOnlyList<int>> Content);
}

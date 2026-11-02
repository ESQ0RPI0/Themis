using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Inference.Remote.Http;

/// <summary>Sends routed decision requests through a configurable HTTP protocol.</summary>
public sealed class RemoteHttpDecisionInferenceProvider : IDecisionInferenceProvider, IDisposable
{
    /// <summary>The named HTTP client used by this provider.</summary>
    public const string HttpClientName = "Themis.Remote.DecisionInference";

    private readonly HttpClient _httpClient;
    private readonly IRemoteDecisionHttpProtocol _protocol;
    private readonly ILogger<RemoteHttpDecisionInferenceProvider> _logger;

    /// <summary>Creates a provider using a configured HTTP client and protocol mapper.</summary>
    /// <param name="httpClient">HTTP client configured by the host.</param>
    /// <param name="protocol">Protocol-specific request and response mapper.</param>
    /// <param name="logger">Optional logger for request lifecycle events.</param>
    public RemoteHttpDecisionInferenceProvider(
        HttpClient httpClient,
        IRemoteDecisionHttpProtocol protocol,
        ILogger<RemoteHttpDecisionInferenceProvider>? logger = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _protocol = protocol ?? throw new ArgumentNullException(nameof(protocol));
        _logger = logger ?? NullLogger<RemoteHttpDecisionInferenceProvider>.Instance;
    }

    /// <inheritdoc />
    public async Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Questions);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var stopwatch = Stopwatch.StartNew();
            using var httpRequest = _protocol.CreateRequest(request, model)
                ?? throw new InvalidOperationException("The remote HTTP protocol returned a null request.");
            using var httpResponse = await _httpClient.SendAsync(
                httpRequest,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            httpResponse.EnsureSuccessStatusCode();

            var response = await _protocol.ReadResponseAsync(
                request,
                model,
                httpResponse,
                cancellationToken).ConfigureAwait(false);
            if (response is null)
                throw new InvalidDataException("The remote HTTP protocol returned a null decision response.");

            var usage = response.Usage
                ?? throw new InvalidDataException("The remote HTTP protocol returned null decision usage.");
            response = response with
            {
                Usage = usage with { LatencyMilliseconds = stopwatch.Elapsed.TotalMilliseconds }
            };
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Remote HTTP inference completed for {ModelId} with {QuestionCount} questions",
                    model,
                    request.Questions.Count);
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
                "Remote HTTP inference failed for {ModelId} with {QuestionCount} questions",
                model,
                request.Questions.Count);
            throw;
        }

    }

    /// <summary>Releases the configured HTTP client.</summary>
    public void Dispose() => _httpClient.Dispose();
}

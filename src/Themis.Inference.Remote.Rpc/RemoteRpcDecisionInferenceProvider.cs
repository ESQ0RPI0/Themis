using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Inference.Remote.Rpc;

/// <summary>Provides routed decision inference through a service-specific RPC protocol.</summary>
public sealed class RemoteRpcDecisionInferenceProvider : IDecisionInferenceProvider
{
    private readonly IRemoteDecisionRpcProtocol _protocol;
    private readonly ILogger<RemoteRpcDecisionInferenceProvider> _logger;

    /// <summary>Creates a provider that delegates RPC invocation and mapping to its protocol.</summary>
    /// <param name="protocol">Service-specific RPC invocation and response mapper.</param>
    /// <param name="logger">Optional logger for request lifecycle events.</param>
    public RemoteRpcDecisionInferenceProvider(
        IRemoteDecisionRpcProtocol protocol,
        ILogger<RemoteRpcDecisionInferenceProvider>? logger = null)
    {
        _protocol = protocol ?? throw new ArgumentNullException(nameof(protocol));
        _logger = logger ?? NullLogger<RemoteRpcDecisionInferenceProvider>.Instance;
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
            var response = await _protocol.InvokeAsync(
                request,
                model,
                cancellationToken).ConfigureAwait(false);
            if (response is null)
                throw new InvalidDataException("The remote RPC protocol returned a null decision response.");

            var usage = response.Usage
                ?? throw new InvalidDataException("The remote RPC protocol returned null decision usage.");
            response = response with
            {
                Usage = usage with { LatencyMilliseconds = stopwatch.Elapsed.TotalMilliseconds }
            };
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Remote RPC inference completed for {ModelId} with {QuestionCount} questions",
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
                "Remote RPC inference failed for {ModelId} with {QuestionCount} questions",
                model,
                request.Questions.Count);
            throw;
        }
    }
}

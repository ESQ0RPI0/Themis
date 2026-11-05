using Grpc.Core;
using Themis.Core;
using Themis.Inference.Remote.Grpc.V1;

namespace Themis.Inference.Remote.Grpc;

/// <summary>Exposes a Themis decision router through the default gRPC service.</summary>
public sealed class ThemisDecisionInferenceGrpcService(ThemisDecisionRouter router) :
    ThemisDecisionInference.ThemisDecisionInferenceBase
{
    private readonly ThemisDecisionRouter _router =
        router ?? throw new ArgumentNullException(nameof(router));

    /// <inheritdoc />
    public override async Task<DecisionInferenceResponse> Infer(
        DecisionInferenceRequest request,
        ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);

        var decisionRequest = GrpcDecisionMapper.ToThemisRequest(request);
        var response = await _router.PredictAsync(
            decisionRequest,
            context.CancellationToken).ConfigureAwait(false);
        return GrpcDecisionMapper.ToGrpcResponse(response, decisionRequest);
    }

    /// <inheritdoc />
    public override async Task<DecisionInferenceResponse> InferRouted(
        RoutedDecisionInferenceRequest request,
        ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (request.Request is null)
            throw new InvalidDataException("The routed RPC request omitted the decision request.");
        if (request.HasProviderKey && string.IsNullOrWhiteSpace(request.ProviderKey))
            throw new InvalidDataException("The routed RPC request contains an empty provider key.");

        var decisionRequest = GrpcDecisionMapper.ToThemisRequest(request.Request);
        var routedRequest = new Themis.Common.Requests.RouteRequest(
            decisionRequest,
            request.HasProviderKey ? request.ProviderKey : null);
        var response = await _router.PredictRoutedAsync(
            routedRequest,
            context.CancellationToken).ConfigureAwait(false);
        return GrpcDecisionMapper.ToGrpcResponse(response, decisionRequest);
    }
}

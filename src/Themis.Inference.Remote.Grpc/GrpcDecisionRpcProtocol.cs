using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Remote.Grpc.V1;
using Themis.Inference.Remote.Rpc;

namespace Themis.Inference.Remote.Grpc;

/// <summary>Maps Themis decision requests and responses to the default gRPC wire contract.</summary>
public sealed class GrpcDecisionRpcProtocol(
    ThemisDecisionInference.ThemisDecisionInferenceClient client) : IRemoteDecisionRpcProtocol
{
    private readonly ThemisDecisionInference.ThemisDecisionInferenceClient _client =
        client ?? throw new ArgumentNullException(nameof(client));

    /// <inheritdoc />
    public async Task<DecisionResponse> InvokeAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Questions);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        cancellationToken.ThrowIfCancellationRequested();

        var grpcResponse = await _client.InferAsync(
            GrpcDecisionMapper.ToGrpcRequest(request, model),
            cancellationToken: cancellationToken).ResponseAsync.ConfigureAwait(false);

        return GrpcDecisionMapper.ToThemisResponse(grpcResponse, request);
    }
}

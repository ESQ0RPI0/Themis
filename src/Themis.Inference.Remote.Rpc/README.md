# Themis.Inference.Remote.Rpc

`Themis.Inference.Remote.Rpc` is a transport-neutral bridge between your RPC client and Themis' `IDecisionInferenceProvider`. It handles routing, cancellation forwarding, end-to-end latency in `DecisionUsage`, and safe lifecycle logging (without logging decision payloads) while staying free of any gRPC or wire-format dependency.

## Quick start

Implement `IRemoteDecisionRpcProtocol` around your RPC client, then register it with the router:

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Remote.Rpc;

services.AddThemisRemoteRpcDecisionInference<MyDecisionRpcProtocol>();
services.AddThemisDecisionRouter(new DecisionRouterOptions("model-v1")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
```

Need multiple RPC backends? Pass a provider key:

```csharp
services.AddThemisRemoteRpcDecisionInference<MySecondaryDecisionRpcProtocol>("secondary");
```

## Responsibilities

- **This package**: provider lifecycle, cancellation forwarding (cancellations are not logged as inference failures), latency measurement, and exception propagation.
- **Your protocol & host**: RPC client registration, auth, metadata, deadlines, retries, and mapping to/from typed Themis decisions.

If you want a ready-made gRPC contract and server instead of rolling your own, use `Themis.Inference.Remote.Grpc`.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

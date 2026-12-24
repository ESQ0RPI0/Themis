# Themis.Inference.Remote.Http

`Themis.Inference.Remote.Http` is the shared HTTP transport for remote decision providers. You write an `IRemoteDecisionHttpProtocol` that maps your service's wire JSON to and from Themis' typed decision contracts; this package handles dispatch, HTTP message lifetime, cancellation, status handling, and latency measurement.

## Quick start

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Remote.Http;

services.AddThemisRemoteHttpDecisionInference<MyDecisionHttpProtocol>()
    .ConfigureHttpClient((_, client) =>
    {
        client.BaseAddress = new Uri("https://inference.example/");
        client.Timeout = TimeSpan.FromSeconds(30);
    });
services.AddThemisDecisionRouter(new DecisionRouterOptions("model-v1")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
```

## How ownership is split

- **Your protocol (`IRemoteDecisionHttpProtocol`)**: request/response wire schemas, payload validation, and answer mapping. Use the factory overload when a mapper needs registration-specific state; keyed registrations isolate mappers per provider key.
- **Your host (`IHttpClientBuilder`)**: auth headers, retries/resilience, caching, timeouts, and logging handlers.
- **This package**: HTTP dispatch, `HttpRequestException` / transport error propagation, cancellation forwarding, and latency tracking.

> **Redirects**: Automatic HTTP redirects are disabled by default (`AllowAutoRedirect = false`) so a 307/308 response can't replay sensitive state or credentials to another origin. Preserve that setting if you swap out the primary HTTP message handler.

For RPC/gRPC transports, use `Themis.Inference.Remote.Rpc` or `Themis.Inference.Remote.Grpc` instead.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

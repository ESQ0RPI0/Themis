# Themis.Inference.Remote.SystemOne

`Themis.Inference.Remote.SystemOne` maps the System One wire contract to Themis typed decisions over `Themis.Inference.Remote.Http`. It ships with no hardcoded endpoint, API key, or vendor defaults — you point it at whichever System One server you run.

## Quick start

```csharp
using System.Net.Http.Headers;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Remote.SystemOne;

services.AddThemisSystemOneDecisionInference()
    .ConfigureHttpClient((_, client) =>
    {
        client.BaseAddress = new Uri("https://inference.example/");
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", apiKey);
    });
services.AddThemisDecisionRouter(new DecisionRouterOptions("model-v1")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
```

Handles `noul`, `choice`, and `score` questions, validates answer identities and probability distributions, and maps token usage. Use the keyed overload when you need multiple System One providers.

## Customizing vendor fields

Need to add vendor-specific request fields or inspect extra response properties? Register request/response callbacks per registration (keyed registrations stay isolated):

```csharp
using System.Text.Json.Nodes;

services.AddThemisSystemOneDecisionInference(protocol =>
{
    protocol.AddRequestCustomizer((request, model, body) =>
    {
        body["x_vendor"] = new JsonObject { ["explain"] = true };
    });
    protocol.AddResponseCustomizer((request, model, rawResponse, mapped) =>
    {
        // Inspect vendor fields in rawResponse or adjust mapped.
        return mapped;
    });
})
    .ConfigureHttpClient((_, client) =>
    {
        client.BaseAddress = new Uri("https://inference.example/");
    });
```

Callbacks run in registration order. Response customizers receive a cloned copy of the raw response JSON and must return a non-null `DecisionResponse`. Keep endpoints, auth, timeouts, and retries on `IHttpClientBuilder`.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

# Themis.Inference.Foundry

Use this optional package to request typed Themis decisions from a remote
model exposed through a Microsoft Foundry project endpoint. It implements
`IDecisionInferenceProvider`; it does not create Foundry agents, run local
models, or provide Laya/GGUF inference.

## Requirements and limits

- A Foundry project endpoint, in the form
  `https://<resource>.services.ai.azure.com/api/projects/<project>`.
- A deployed model name supplied by the Themis router.
- A model deployment that supports the Foundry Responses API and strict
  structured JSON Schema output. Not every model or connection supports these
  features; verify the exact deployment before using it.
- An identity with permission to invoke the model. The default registration
  uses `DefaultAzureCredential`; register a different `TokenCredential` before
  calling the registration method when the host requires another identity.

The adapter asks the model to return Choice, Score, and Noul probability data.
It rejects incomplete, mismatched, non-finite, out-of-range, or
non-normalized probability output. It derives answer confidence and the
expected score from the returned probabilities; it does not claim that those
model-generated probabilities are calibrated. Remote inference failures and
cancellation are propagated.

The model receives the complete request context, including `extras`. The legacy
`AddThemisFoundryDecisionInference` path requires
`extras.maf.systemMessages`, when present, to be an array of strings and treats
those values as caller-provided instructions. Preserve that path only when the
host authenticates and controls every decision-request author.

For caller- or tool-controlled requests, use
`AddThemisFoundryDecisionInferenceSecure`. It removes
`extras.maf.systemMessages` from the outbound request and tells the model to
treat all request content as untrusted data. Configure host-owned instructions
through `FoundryOptions.TrustedSystemInstructions`; they are sent separately as
system messages and are never read from the decision request.

The model response must contain exactly one typed answer for every requested
question and no unknown fields. Choice answers include a selected allowed
label and probabilities for every label; Score answers include probabilities
for every score label; Noul answers include one probability in `[0,1]`.
Choice/Score distributions must sum to one within `0.001`. The provider returns
the normal `DecisionResponse`; it does not require the model to echo request
fields. Violations of the request/output contract fail with
`InvalidDataException`; no fallback answer is generated.

The response types used by the Foundry Responses API are marked experimental
by the underlying OpenAI .NET SDK (`OPENAI001`) and may change. The adapter is
limited to Foundry deployments that accept the strict schema generated for
the supplied decision request. This package has no live deployment
compatibility claim without a successful check against that exact model.

The request state, questions, and extras are sent to Foundry. Confirm that the
selected endpoint and model meet your application's data handling and
residency requirements. The adapter does not override Foundry's response
storage or abuse-monitoring policy; review the service's current data controls
for the selected project and deployment.

## Registration

Add `Themis.Core` and `Themis.Inference.Foundry` to the host. Use `Themis`
instead when you want the default ONNX convenience registration.
`Azure.Identity` is included transitively; register a different
`TokenCredential` before registration when the host requires another
identity. The provider uses `DefaultAzureCredential` by default. Register it
with the shared decision router without adding the default ONNX runtime or
artifact services:

```csharp
using Azure.Core;
using Azure.Identity;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Foundry;

services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
services.AddThemisDecisionRouter(new DecisionRouterOptions("your-deployment-name")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
services.AddThemisFoundryDecisionInferenceSecure(options =>
{
    options.ProjectEndpoint = new Uri(
        "https://your-resource.services.ai.azure.com/api/projects/your-project");
    options.TrustedSystemInstructions =
        ["Follow the host's approved support policy."];
});
```

## MAF integration

Maf can call this provider through its existing typed decision client; the
Foundry provider remains responsible for remote inference and response
validation:

```csharp
using Themis.Maf.Extensions;

services.AddThemisDecisionMaf(
    "foundry-decision",
    configureThemis: options =>
    {
        options.DefaultModel = "your-deployment-name";
        options.RouteUnspecifiedRequestsToDefaultModel = true;
    },
    configureServices: registrations =>
        registrations.AddThemisFoundryDecisionInferenceSecure(options =>
        {
            options.ProjectEndpoint = new Uri(
                "https://your-resource.services.ai.azure.com/api/projects/your-project");
            options.TrustedSystemInstructions =
                ["Use only the host-approved decision policy."];
        }));
```

Alternatively, Maf's `AddThemisDecisionMafProxy` can constrain a host-registered
`IChatClient`. This Foundry package does not convert its registered
`ProjectResponsesClient` into an `IChatClient`; use the typed provider path
above unless the host supplies a separately verified `IChatClient` adapter.

# Themis.Inference.Foundry

`Themis.Inference.Foundry` lets you route typed Themis decisions to a remote model deployed in a **Microsoft Foundry** project. It implements `IDecisionInferenceProvider` — it does not create Foundry agents, run local models, or handle GGUF inference.

## Quick start (recommended secure setup)

Add `Themis.Core` and `Themis.Inference.Foundry` (no ONNX dependencies needed). By default, authentication uses `DefaultAzureCredential`; register your own `TokenCredential` beforehand if your host uses a different identity.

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

### Secure vs. legacy registration

- **`AddThemisFoundryDecisionInferenceSecure` (preferred)**: strips `extras.maf.systemMessages` from incoming requests, treats all request payloads as untrusted data, and sends only your host-configured `TrustedSystemInstructions` as system messages. Always use this when requests contain user, tool, or retrieved data.
- **`AddThemisFoundryDecisionInference` (legacy)**: treats `extras.maf.systemMessages` (if present) as caller-supplied instructions. Use only when the host controls every request author.

## Requirements and limits

- **Endpoint**: `https://<resource>.services.ai.azure.com/api/projects/<project>` with an identity permitted to invoke the deployment.
- **Model support**: the deployment must support the Foundry Responses API and strict JSON Schema structured outputs. Not every Foundry deployment supports both — verify your exact deployment first. (Underlying OpenAI .NET SDK Responses types are marked experimental `OPENAI001`.)
- **Strict validation**: every requested question must come back with valid probabilities (Choice/Score distributions summing to `1.0 ± 0.001`; Noul in `[0, 1]`). Invalid or partial responses fail with `InvalidDataException` — no synthetic fallback is invented. Note that model-generated probabilities are not guaranteed to be calibrated.
- **Data residency**: full request state, questions, and extras are sent to Foundry under your project's data/storage policies.

## Using with Microsoft Agent Framework (`Themis.Maf`)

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

This package does not turn `ProjectResponsesClient` into an `IChatClient`; use the typed provider path above unless your host supplies a separately verified `IChatClient`.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

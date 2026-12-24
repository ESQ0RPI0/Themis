# Themis.Inference.Ollama

Use `Themis.Inference.Ollama` to get typed System One decisions from a local Ollama server — without pulling in ONNX Runtime or tokenizer dependencies.

## Quick start

Register the router from `Themis.Core` and point this provider at your Ollama server:

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Ollama.Extensions;

services.AddThemisDecisionRouter(new DecisionRouterOptions("nimble")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
services.AddThemisOllamaSystemOneDecisionInference(
    options => options.Endpoint = new Uri("http://localhost:11434/"));
```

If your app already uses `AddThemis(...)`, you can also register the Ollama provider inside its `configureServices` callback.

## Requirements and limits

- **Ollama 0.35.0+** and a local model specifically trained for Ollama's `/v1/systemone` API. A regular chat or GGUF model won't work just because Ollama can load it.
- **Supported answers**: `choice` (2–255 options; models may enforce a lower cap), `score` (2–10 ordered levels), and `noul`.
- **Not supported**: chat tools, streaming, or text-generation parameters.
- **Routing & envelopes**: an explicit `DecisionRequest.Model` overrides the default model. `state` and namespaced `extras` (including `extras.themis` for the central question and prior results) are sent inside a versioned System One `state` envelope; `Task` and `Language` stay routing hints.
- **Security**: automatic HTTP redirects are disabled. Keep the Ollama endpoint in host configuration, never in user or tenant input.

Result probabilities are mapped to Themis answer confidence semantics (rather than reusing System One's concentration score), and input/output token counts are preserved in `DecisionUsage`.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

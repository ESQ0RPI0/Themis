<p align="center">
  <img src="https://raw.githubusercontent.com/ESQ0RPI0/Themis/master/assets/images/themis-icon.png" alt="Themis" width="96" />
</p>

# Themis

`Themis` is the main starting package for a .NET 10 application that needs structured decisions from a model — choices, scores, or yes/no answers — without parsing free-form text.

It wires up dependency injection, routing, and the default local ONNX decision provider in one call. Conversational chat is intentionally separate; use your preferred chat library for text generation, and add `Themis.Maf` only if you need the Microsoft Agent Framework adapter.

## Simplest local setup

Point Themis at an absolute directory containing a prepared ONNX bundle:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\support-triage";
    options.PackOnMissingManifest = true;
});
```

Here's what happens under the hood:

- `ModelBundleDirectory` must be an absolute path.
- When `PackOnMissingManifest` is `true` (default is `false`), Themis uses an existing valid `manifest.json` or generates one from compatible local source files (`model.onnx`, `tokenizer.json`, or unambiguous local equivalents) after validating the RLCD ONNX contract. It won't pack arbitrary ONNX graphs.
- The bundle's manifest `modelId` becomes the default route, so requests without an explicit model go straight to that bundle. `THEMIS_MODEL_PATH` is not needed for this setup.

Themis does not train or bundle models. See the
[model setup guide](https://github.com/ESQ0RPI0/Themis/blob/master/docs/configuration.md#configure-a-model)
for preparing or downloading a compatible bundle.

## Resolving models by name or Hugging Face URL

If you prefer managing multiple bundles under one root folder, set `THEMIS_MODEL_PATH` to an absolute directory and pass the bundle name:

```csharp
services.AddThemis(options => options.Model = "support-triage");
```

If `THEMIS_MODEL_PATH` is missing or relative, provider resolution fails explicitly — Themis won't silently fall back to a temp or app directory.

You can also point `Model` at a pinned Hugging Face repository URL:

```csharp
services.AddThemis(options =>
{
    options.Model = "https://huggingface.co/my-org/my-decision-model/tree/<commit-sha>";
    options.HuggingFaceCacheDirectory = "cache";
});
```

Remote downloads require `AllowModelDownloads = true` and a registered downloader. Private repository tokens are read only from `HF_TOKEN` (keep secrets in environment variables or a secret manager, never in code). Configure either `ModelBundleDirectory` or `Model`, not both.

## Using non-ONNX providers (Ollama, remote, or custom)

If you don't want ONNX Runtime or tokenizer dependencies in your app, skip `AddThemis` and register the router from `Themis.Core` directly with your chosen provider.

For example, using a local Ollama System One model (Ollama 0.35.0+):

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

For custom `IDecisionInferenceProvider` implementations, use `DecisionRequestStateProjection.ToModelInputJson(request)` so `extras` (including `[IncludePreviousResults]` values under `extras.themis.currentResults`) are preserved cleanly.

## License

Themis is licensed under MIT, and the license text is included in the NuGet package. Dependencies and model assets keep their own licenses — review them separately before redistributing.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

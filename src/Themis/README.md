# Themis

`Themis` is the usual starting point for a .NET application that needs structured
model decisions. Register it with dependency injection, provide a compatible
prepared ONNX bundle, and use typed answers in application code instead of
parsing free-form model text.

The package targets .NET 10. Its dependencies include the default inference
and routing components. Conversational inference is separate; choose a chat
provider from the library that fits your application, and add `Themis.Maf` only
when you need its Microsoft Agent Framework adapter.

For the simplest local client, point Themis at a compatible ONNX directory.
The directory may already be prepared, or Themis can prepare its artifacts
when explicitly opted in:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"E:\models\mattepiu-laya-onnx";
    options.PackOnMissingManifest = true;
});
```

`ModelBundleDirectory` must be an absolute path. With packing enabled, Themis
uses a valid existing manifest or creates one from compatible source artifacts
when the manifest is missing or invalid. Without the opt-in, the folder must
already contain a valid prepared bundle. The default packer expects the common
`model.onnx` and `tokenizer.json` names (it can discover unambiguous local
alternatives) and validates the Themis RLCD ONNX contract. It does not prepare
arbitrary ONNX graphs.

Themis validates the bundle when the decision provider is resolved and uses
its manifest `modelId` as the default route. Requests without an explicit model
are sent to that single bundle instead of language aliases such as `english`.
An explicit `DefaultModel` or request model must match the manifest ID.
`THEMIS_MODEL_PATH` is not needed for a direct `ModelBundleDirectory` setup.

Themis does not train or include models. Prepare or obtain the model bundle
separately; see the root README's
[model setup guide](https://github.com/ESQ0RPI0/Themis#configure-a-model).

To resolve a bundle by local name instead, configure `Model` and set
`THEMIS_MODEL_PATH` to the absolute directory containing bundles and downloaded
model/cache data:

```csharp
services.AddThemis(options => options.Model = "mattepiu-laya-onnx");
```

Provider resolution fails explicitly if `THEMIS_MODEL_PATH` is missing or
relative; there is no machine-local or application-base fallback. If
`ThemisOptions.ModelStorageDirectory` is set, it must match the environment
value.

Or configure a prepared Hugging Face bundle URL:

```csharp
services.AddThemis(options =>
{
    options.Model =
        "https://huggingface.co/my-org/laya-receptron/tree/<commit-sha>";
    options.HuggingFaceCacheDirectory = "cache";
});
```

The optional cache path must stay beneath `THEMIS_MODEL_PATH`. Private Hugging
Face credentials are read only from `HF_TOKEN`; supply the secret through the
host environment or a secret manager, not source code.

Configure either `ModelBundleDirectory` or `Model` for built-in ONNX inference,
not both. `PackOnMissingManifest` defaults to `false` and can
be enabled to pack local source directories or raw Hugging Face repositories
without requiring a manual `ModelPackRequest`. Remote downloads still require
`AllowModelDownloads = true` and a registered downloader. A prepared bundle
continues to load as before; the opt-in only changes behavior when its manifest
is missing.

For tests, development without a model, or a model contract Themis does not
support, register a custom `IDecisionInferenceProvider`. Use
`AddThemisDecisionRouter` from `Themis.Core` with `DecisionRouterOptions` to
route typed decisions without registering the default ONNX services. For a
custom provider bound to one model, set
`DefaultModel` and `RouteUnspecifiedRequestsToDefaultModel = true` to route
requests without an explicit model to that ID rather than language aliases.
Custom decision providers should use
`DecisionRequestStateProjection.ToModelInputJson(request)` when building model
context so extras, including attribute-driven prior results, are preserved.

## Use Ollama System One models for decisions

For a local Ollama model trained for typed System One decisions, register the
shared decision router and provider directly:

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

This uses Ollama's `/v1/systemone` API (Ollama 0.35.0 or later) and supports
choice, score, and noul decisions. The model must be locally available and
trained for System One; arbitrary GGUF models are not compatible merely
because Ollama can serve GGUF. System One does not support chat tools or
streaming. This composition does not register the default ONNX runtime or
artifact services. Existing applications can continue to register the Ollama
provider through `AddThemis`'s `configureServices` callback.

`DecisionRequest` follows the shared `model`/`state`/`questions` decision
contract and accepts optional JSON-object `extras`. `[IncludePreviousResults]`
adds prior answers under `extras.themis.currentResults` without replacing the
original state. Application-defined extras can use their own top-level
namespace; `themis` is reserved for framework-owned values. `Task` and
`Language` remain optional routing hints and are not sent as model context.
The Ollama adapter maps state plus extras into System One's `state` payload;
ONNX and RLCD GGUF receive raw state when extras are absent and a state/extras
envelope when extras are present.

## License

The Themis package code is licensed under MIT, and its NuGet package includes
the license text. Dependencies and any model assets keep their own license
terms; review those terms separately before redistribution.

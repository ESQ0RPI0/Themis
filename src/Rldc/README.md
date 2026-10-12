# Rldc

`Rldc` is the usual starting point for a .NET application that needs structured
model decisions. Register it with dependency injection, provide a compatible
prepared ONNX bundle, and use typed answers in application code instead of
parsing free-form model text.

The package targets .NET 10. Its dependencies include the default inference
and routing components. Conversational inference is separate; add a provider
such as Ollama or the `Rldc.Maf` adapter when you need chat.

For the simplest local client, point Rldc at a prepared ONNX bundle:

```csharp
services.AddRldc(options =>
{
    options.ModelBundleDirectory = @"E:\models\mattepiu-laya-onnx";
});
```

`ModelBundleDirectory` must be an absolute path to a prepared directory with a
valid `manifest.json`, ONNX graph, tokenizer, and declared artifacts. Rldc
validates the bundle when the decision provider is resolved and uses its
manifest `modelId` as the default route. Requests without an explicit model
are sent to that single bundle instead of language aliases such as `english`.
An explicit `DefaultModel` or request model must match the manifest ID.
`RLDC_MODEL_PATH` is not needed for this direct-bundle setup.

Rldc does not train or include models. Prepare or obtain the model bundle
separately; see the root README's
[model setup guide](https://github.com/ESQ0RPI0/Rldc#configure-a-model).

To resolve a bundle by local name instead, configure `Model` and set
`RLDC_MODEL_PATH` to the absolute directory containing bundles and downloaded
model/cache data:

```csharp
services.AddRldc(options => options.Model = "mattepiu-laya-onnx");
```

Provider resolution fails explicitly if `RLDC_MODEL_PATH` is missing or
relative; there is no machine-local or application-base fallback. If
`RldcOptions.ModelStorageDirectory` is set, it must match the environment
value.

Or configure a prepared Hugging Face bundle URL:

```csharp
services.AddRldc(options =>
{
    options.Model =
        "https://huggingface.co/my-org/laya-receptron/tree/<commit-sha>";
    options.HuggingFaceCacheDirectory = "cache";
});
```

The optional cache path must stay beneath `RLDC_MODEL_PATH`. Private Hugging
Face credentials are read only from `HF_TOKEN`; supply the secret through the
host environment or a secret manager, not source code.

Configure either `ModelBundleDirectory` or `Model` for built-in ONNX
inference. A local name must resolve to a directory containing `manifest.json`,
an ONNX graph, tokenizer data, and any declared external data files. A
Hugging Face repository must already contain the same prepared bundle. Raw
ONNX repositories without `manifest.json` are rejected explicitly.

For tests, development without a model, or a model contract Rldc does not
support, register a custom `IDecisionInferenceProvider` or
`IInferenceProvider`. For a custom provider bound to one model, set
`DefaultModel` and `RouteUnspecifiedRequestsToDefaultModel = true` to route
requests without an explicit model to that ID rather than language aliases.
Custom decision providers should use
`DecisionRequestStateProjection.ToModelInputJson(request)` when building model
context so extras, including attribute-driven prior results, are preserved.

## Use local Ollama models

Ollama is an optional conversational provider for applications that need chat
or a backend for `Rldc.Maf`; it is separate from the built-in RLDC model
decision path. Applications that use only typed RLDC decisions do not need to
register Ollama. Its selected chat model is served by Ollama and is not an
RLDC decision model.

Register Ollama as the conversational provider without changing the existing
ONNX decision-inference path:

```csharp
services.AddRldc();
services.AddRldcOllama(options =>
{
    options.DefaultModel = "qwen2.5:latest";
    options.Endpoint = new Uri("http://localhost:11434/");
});
```

`OllamaOptions.DefaultModel` is used when an `InferenceRequest` has no model
name; a model name on the request takes precedence. Resolve
`IOllamaModelCatalog` to list models available from the configured Ollama
server. Ollama must be running and the selected model must already be
available locally; Rldc does not download Ollama models. Ollama settings are
typed configuration and do not require environment variables.

## Use Ollama System One models for decisions

For a local Ollama model trained for typed System One decisions, register the
separate decision provider through `AddRldc`:

```csharp
services.AddRldc(
    options =>
    {
        options.DefaultModel = "nimble";
        options.RouteUnspecifiedRequestsToDefaultModel = true;
    },
    configureServices: registrations =>
        registrations.AddRldcOllamaSystemOneDecisionInference(options =>
            options.Endpoint = new Uri("http://localhost:11434/")));
```

This uses Ollama's `/v1/systemone` API (Ollama 0.35.0 or later) and supports
choice, score, and noul decisions. The model must be locally available and
trained for System One; arbitrary GGUF models are not compatible merely
because Ollama can serve GGUF. System One does not support chat tools or
streaming. This registration replaces the default ONNX decision provider for
that `AddRldc` service collection; it does not replace or modify the optional
Ollama chat provider.

`DecisionRequest` follows the shared `model`/`state`/`questions` decision
contract and accepts optional JSON-object `extras`. `[IncludePreviousResults]`
adds prior answers under `extras.rldc.currentResults` without replacing the
original state. Application-defined extras can use their own top-level
namespace; `rldc` is reserved for framework-owned values. `Task` and
`Language` remain optional routing hints and are not sent as model context.
The Ollama adapter maps state plus extras into System One's `state` payload;
ONNX and Laya GGUF retain their existing input format through a compatibility
projection.

## License

The Rldc package code is licensed under MIT, and its NuGet package includes
the license text. Dependencies and any model assets keep their own license
terms; review those terms separately before redistribution.

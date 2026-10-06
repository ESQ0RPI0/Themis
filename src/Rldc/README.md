# Rldc composition root

`Rldc` is the dependency-injection composition root for the typed-decision
SDK. Typed decision inference uses prepared ONNX bundles through
`Rldc.Inference`; conversational inference can also use an Ollama server
running on the local machine.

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

## Use local Ollama models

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

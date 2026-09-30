# Rldc composition root

`Rldc` is the dependency-injection composition root for the typed-decision
SDK. Production inference uses prepared ONNX bundles through
`Rldc.Inference`; no Python runtime or model exporter is required.

Configure a local model name:

```csharp
services.AddRldc(options =>
{
    options.Model = "laya-production";
});
```

Set `RLDC_MODEL_PATH` in the host environment to the absolute directory
containing local bundles and downloaded model/cache data. Provider resolution
fails explicitly when it is missing or relative; there is no machine-local or
application-base fallback. If `RldcOptions.ModelStorageDirectory` is set, it
must match this environment value.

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

`Model` is mandatory for real inference. A local name must resolve to a
directory containing `manifest.json`, an ONNX graph, tokenizer data, and any
declared external data files. A Hugging Face repository must already contain
the same prepared bundle. Raw ONNX repositories without `manifest.json` are
rejected explicitly.

For tests or development without a model, register a custom
`IDecisionInferenceProvider` or `IInferenceProvider`.

# Rldc composition root

`Rldc` is the dependency-injection composition root for the typed-decision
SDK. Production inference uses prepared ONNX bundles through
`Rldc.Inference`; no Python runtime or model exporter is required.

Configure a local model name:

```csharp
services.AddRldc(options =>
{
    options.Model = "laya-production";
    options.ModelStorageDirectory = @"C:\models";
});
```

Or configure a prepared Hugging Face bundle URL:

```csharp
services.AddRldc(options =>
{
    options.Model =
        "https://huggingface.co/my-org/laya-receptron/tree/<commit-sha>";
    options.HuggingFaceCacheDirectory = @"C:\models\cache";
});
```

`Model` is mandatory for real inference. A local name must resolve to a
directory containing `manifest.json`, an ONNX graph, tokenizer data, and any
declared external data files. A Hugging Face repository must already contain
the same prepared bundle. Raw ONNX repositories without `manifest.json` are
rejected explicitly.

Use `UseDeterministicProvider = true` only for tests or development without a
model.

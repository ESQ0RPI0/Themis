# Rldc.Inference

`Rldc.Inference` validates prepared ONNX and Laya GGUF bundles, runs typed
inference, and provides keyed model packers. Ollama conversational inference is
implemented by `Rldc.Inference.Ollama`, a provider package that does not depend
on ONNX Runtime or tokenizers.

The package targets `net10.0` and provides the default ONNX Runtime path.
Windows applications can add the optional `Rldc.Inference.WinML` package and
call `AddRldcWinML()` from `Rldc.Inference.Extensions` to enable Windows ML
execution-provider discovery.

For compatibility, the Rldc composition root continues to expose
`AddRldcOllama()`. Chat-only applications can reference
`Rldc.Inference.Ollama` directly and call `AddRldcOllamaChat()` to register an
`IInferenceProvider` and `IOllamaModelCatalog` without registering decision
inference. Configure the endpoint and optional default model through
`OllamaOptions`; this does not replace ONNX decision inference.

## Hugging Face downloads

All Hugging Face artifact downloads are disabled by default. Runtime
acquisition requires both `RldcOptions.AllowModelDownloads = true` and an
explicit `IModelDownloader` registration through
`Rldc.Inference.Artifacts.AddRldcHuggingFaceModelDownloader()`. A cache hit
remains usable without network access. If a remote cache miss is not permitted
or the downloader is not registered, inference fails with an actionable
message explaining the required opt-in or local model setup.

Model pack requests also default to downloads disabled and require
`ModelPackRequest.AllowDownload = true` for remote sources. Local model files
can be packed without registering a downloader when the selected packer
supports local inputs; the built-in GGUF packer accepts a local artifact
directory.

## Laya GGUF decisions

`AddRldcLayaGgufDecisionInference()` registers a typed decision provider for
the separate ModernBERT GGUF backbone and Laya safetensors head. It sends
token IDs to an externally managed llama.cpp `/embedding` endpoint and runs
the two-layer decision head in the .NET process. It neither starts llama.cpp
nor serves chat completions; use `AddRldcOllama()` separately for Ollama chat.
The `RLDC_LAYA_GGUF_MODEL_PATH` environment variable identifies the packed
bundle directory; when unset, the default is
`%LOCALAPPDATA%\Rldc\models\laya-gguf`.

## Inference contracts

`OnnxDecisionInferenceProvider` dispatches by the contract declared in the
bundle manifest. Transformers sequence classification is an ONNX contract, not
a separate runtime: it shares the provider's session, BPE input preparation,
and answer mapping, while using the contract's single logits output. Keeping
that route in a private method separates contract-specific work without
duplicating service registration or native-session ownership.

Set `RLDC_MODEL_PATH` to an absolute model-data directory when resolving a
bundle by local name or caching downloads. Direct local `ModelBundleDirectory`
configuration does not need that variable. Hugging Face credentials are read
only from `HF_TOKEN`; downloaded bundles are cached beneath `RLDC_MODEL_PATH`.

## Runtime memory

`OnnxDecisionInferenceProvider` owns its ONNX session and artifact bundle and
loads only the tokenizer required by the bundle contract. Dispose the provider
when it is no longer needed. ONNX Runtime allocates native memory, so the
managed heap alone does not describe inference memory use; compare process
private bytes and working set with managed heap measurements.

## Implementing custom model support

Rldc's built-in ONNX provider is not a universal ONNX graph runner. ONNX
manifest schema version 1 accepts these contracts:

- `typed-heads`: BPE tokenizer, token IDs and attention mask (optional token
  type IDs), fixed sequence length, and separate choice, score, and noul logits.
- `transformers-sequence-classification-v1`: BPE tokenizer, token IDs and
  attention mask (optional token type IDs), fixed sequence length, label count,
  and one logits output. Rldc maps the declared labels to typed answers.
- `laya-v1`: token IDs, attention mask, marker positions/mask, question type,
  decision/action logits, sequence length, and maximum option count.

All ONNX manifests identify the model and architecture, artifact paths, input
and output shapes, tokenizer format, and files to validate. Each declared file
may include a byte length and SHA-256 checksum. The loader currently requires
the Hugging Face tokenizer JSON format with a BPE model and rejects unknown
schema versions, runtimes, or contract types.

The built-in answer mapping is part of these contracts: choice logits become
softmax probabilities; score logits become a probability distribution and an
expected ordinal score; scalar noul logits use a sigmoid, while Laya's
two-class noul logits use softmax. Laya bundles may provide temperature
calibration by question type or question type and option-count bucket. Rldc
does not infer these semantics from arbitrary graph outputs. The built-in
packers package/copy model artifacts and write manifests; they do not train or
convert arbitrary models.

The separate Laya GGUF bundle is also model-specific: it combines a GGUF
backbone, a Hugging Face tokenizer/config, and a float32 safetensors head. The
manifest declares backbone/head/tokenizer/config paths, encoder and head
sequence lengths, hidden width, head layer count, and optional calibration
temperatures. The .NET head implementation expects its defined tensor names
and shapes, three question-type embeddings, attention heads of width 64, and a
four-times-expanded feed-forward layer. These values and tensors are not a
generic GGUF extension contract.

For a model that fits one of the supported contracts, an author can implement
an `IModelPacker` and register it by format key with the Core packer registry.
For a different tokenizer, graph contract, preprocessing rule, or answer
mathematics, implement an `IDecisionInferenceProvider` and its own bundle
reader/validator as needed. Register custom services through the `AddRldc`
`configureServices` callback; set `RldcOptions.DefaultModel` to the model ID
your provider expects. Existing abstractions are extension points, not a
promise that the built-in manifest loader will accept arbitrary fields.

```csharp
services.AddRldc(
    options =>
    {
        options.DefaultModel = "vendor-model-v1";
        options.RouteUnspecifiedRequestsToDefaultModel = true;
    },
    configureServices: registrations =>
        registrations.AddSingleton<IDecisionInferenceProvider, VendorDecisionProvider>());

services.AddRldcModelPackers();
services.AddKeyedSingleton<IModelPacker, VendorModelPacker>("vendor-format-v1");
```

`ModelPackRequest` provides common source/output, model/tokenizer/config file,
external-data, sequence-length, option-count, revision, and download controls.
For additional author-specific settings, give the custom packer its own
options/configuration and use a model-owned builder to create that request and
the associated bundle.

An author may use a Builder pattern in their own package or tool to compose
source discovery, model-specific packing, calibration, manifest writing, and
provider registration. Rldc does not require a generic Builder: its current
extension seams are `IModelPacker`, `IDecisionInferenceProvider`, and
`IServiceCollection`. A custom packer can receive additional author-specific
options from DI rather than expanding the shared `ModelPackRequest` for
unrelated model families.

## License and model notices

The Rldc inference code is licensed under MIT, and the NuGet package includes
the Rldc license text. Model weights and tokenizers are separate assets with
their own terms; they are not relicensed by Rldc or included in this NuGet
package. The built-in packers copy root-level `LICENSE`, `LICENCE`, `NOTICE`,
`COPYING`, and `COPYRIGHT` files from a source repository when present
(including common extensions and suffixes). Check the upstream terms yourself
and supply any required notices that are not available as root-level files
before redistributing a bundle.

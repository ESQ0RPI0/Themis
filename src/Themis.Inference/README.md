# Themis.Inference

`Themis.Inference` is the default ONNX Runtime engine behind Themis: prepared-bundle loading and validation, typed decision inference, ONNX model packers, and the extension seams for custom ONNX contracts and execution providers.

Targets `net10.0`. Separate runtimes live in their own optional packages:

- **`Themis.Inference.Gguf`** — RLCD GGUF decision inference and packing (no ONNX Runtime dependency).
- **`Themis.Inference.Ollama`** — Ollama System One decision inference (no ONNX Runtime or tokenizer dependency).
- **`Themis.Inference.WinML`**, **`OpenVINO`**, **`Cuda`**, **`TensorRT`**, **`MIGraphX`**, **`WebGpu`**, **`QNN`**, **`CoreML`** — optional hardware/accelerator integrations.

## Built-in ONNX contracts

`OnnxDecisionInferenceProvider` is not a generic "run any ONNX file" wrapper — it dispatches by the contract declared in `manifest.json` (schema version 1):

- **`typed-heads`** — BPE tokenizer, token IDs / attention mask (optional token type IDs), fixed sequence length, and separate choice, score, and noul logits.
- **`transformers-sequence-classification-v1`** — BPE tokenizer, fixed sequence length, label count, and a single logits output mapped to typed answers.
- **`rlcd-v1`** — RLCD tokenizer, token IDs, attention mask, marker positions/mask, question type, decision/action logits, sequence length, max options, and opt-in multi-question batching (`supportsQuestionBatching`, defaults to `false`). The legacy `laya-v1` / `layaModelContract` format is no longer accepted; repack older bundles.

Dispose `OnnxDecisionInferenceProvider` when you're done with it. ONNX Runtime allocates native memory outside the managed heap, so watch process working set / private bytes rather than managed heap size alone.

## Downloads, packing, and trust policies

Remote Hugging Face downloads are **disabled by default**:

- Runtime downloads require both `ThemisOptions.AllowModelDownloads = true` and `services.AddThemisHuggingFaceModelDownloader()`. Cached bundles continue to work offline.
- Pack requests default to `AllowDownload = false`. Local directories can be packed without registering a downloader.
- Private Hugging Face credentials are read only from `HF_TOKEN`. When resolving bundles by name or caching downloads, set `THEMIS_MODEL_PATH` to an absolute directory (not needed when using `ModelBundleDirectory`).

Configure packer defaults via `RlcdOnnxPackerOptions` (non-empty `ModelPackRequest` values override configured defaults, and options are snapshotted when the singleton packer is first resolved):

```csharp
using Themis.Inference.Onnx;

services.Configure<RlcdOnnxPackerOptions>(
    configuration.GetSection("RlcdOnnxPacker"));
services.AddThemisOnnxModelPackers();
```

For production models hosted externally, lock down downloads with `ModelArtifactTrustPolicy` (40-character commit SHA plus independently verified manifest and file SHA-256 digests). Trust-scoped acquisitions never reuse a prior writable bundle and fail with `ThemisConfigurationException` on any mismatch:

```csharp
const string revision = "0123456789abcdef0123456789abcdef01234567";
options.Model = $"https://huggingface.co/my-org/my-model/tree/{revision}";
options.ModelArtifactTrustPolicy = new ModelArtifactTrustPolicy
{
    ExpectedRevision = revision,
    ExpectedManifestSha256 = "<64-hex-digest>",
    ExpectedFileSha256 = new Dictionary<string, string>
    {
        ["model/decision.onnx"] = "<64-hex-digest>"
    }
};
```

## Extending Themis

Pick the narrowest seam that fits what you're adding:

1. **Custom ONNX contract (same manifest schema v1)** — register an `IOnnxDecisionContractFactory` via `AddThemisOnnxDecisionContractFactory<TFactory>()`. You get validated artifacts, `manifest.CustomMetadata`, and the shared ONNX session runner (preserving execution-provider scheduling). Keep `CanHandle` deterministic and side-effect-free.
2. **Additional ONNX execution provider** — register an `IInferenceRuntimeInitializer` and an `IOnnxExecutionProviderPolicy` via `AddThemisOnnxExecutionProviderPolicy<TPolicy>()`. Use `PreferAccelerator`, `RequireAccelerator`, or `RequireGpu` to select a device explicitly, and `RequiredExecutionProviderName` when multiple providers exist and you want deterministic selection without silent CPU fallback:
   ```csharp
   services.AddThemisWinML(new InferenceRuntimeConfiguration
   {
       ExecutionPreference = InferenceExecutionPreference.RequireGpu,
       RequiredExecutionProviderName = "DmlExecutionProvider"
   });
   ```
3. **New runtime or non-ONNX backend** — implement `IDecisionInferenceProvider` and register it with `AddThemisDecisionRouter(...)` from `Themis.Core`. Add custom packers with `AddThemisModelPackers()` + `AddKeyedSingleton<IModelPacker, MyPacker>("my-format-v1")`.

## Answer mapping notes

- Choice logits → softmax probabilities; score logits → distribution + expected ordinal score; scalar noul logits → sigmoid; two-class RLCD noul logits → softmax.
- Calibration temperatures are read from `rl_agent_config.json` (and legacy `laya_config.json`).
- Provider-specific auxiliary metadata belongs in per-answer `DecisionAnswer.Extras` (for example, `extras.laya.actionProbability` when an RLCD graph exposes action logits).
- Neither ONNX nor RLCD GGUF performs conversational chat or tool generation. Use a dedicated chat library for text generation and `Themis.Maf` if you want to bridge it with Microsoft Agent Framework.

## License and model notices

Themis code is licensed under MIT (included in the NuGet package). Model weights and tokenizers keep their own licenses and are never included in Themis NuGet packages. Built-in packers copy root-level `LICENSE`, `LICENCE`, `NOTICE`, `COPYING`, and `COPYRIGHT` files from source repositories when present — still check upstream terms yourself before redistributing a bundle.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

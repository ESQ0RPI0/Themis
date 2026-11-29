# Themis.Inference

`Themis.Inference` provides the default ONNX Runtime path, prepared-model
validation, typed inference, and ONNX packers. GGUF decision inference and
packing live in the separate `Themis.Inference.Gguf` package.
`Themis.Inference.Ollama` provides optional System One decision inference
without depending on ONNX Runtime or tokenizers.

The package targets `net10.0` and provides the default ONNX Runtime path.
Windows applications can add the optional `Themis.Inference.WinML` package and
call `AddThemisWinML()` from `Themis.Inference.Extensions` to enable Windows ML
execution-provider discovery.
For Qualcomm NPU inference, add the optional
[`Themis.Inference.QNN`](../Themis.Inference.QNN/README.md) package and call
`AddThemisQNN()`; it selects the QNN NPU rather than the QNN GPU device.

`Themis.Inference` does not depend on `Themis.Inference.Gguf`. Applications using GGUF decision inference or packing should add that optional
package directly and use `Themis.Inference.Gguf.Runtime`. The GGUF package does
not depend on ONNX Runtime.

## Hugging Face downloads

All Hugging Face artifact downloads are disabled by default. Runtime
acquisition requires both `ThemisOptions.AllowModelDownloads = true` and an
explicit `IModelDownloader` registration through
`Themis.Inference.Artifacts.AddThemisHuggingFaceModelDownloader()`. A cache hit
remains usable without network access. If a remote cache miss is not permitted
or the downloader is not registered, inference fails with an actionable
message explaining the required opt-in or local model setup.

Model pack requests also default to downloads disabled and require
`ModelPackRequest.AllowDownload = true` for remote sources. Local model files
can be packed without registering a downloader when the selected packer
supports local inputs; the built-in GGUF packer accepts a local artifact
directory.

RLCD ONNX packing supports app-configured defaults through
`RlcdOnnxPackerOptions`. Bind a section or set the defaults in the registration
callback:

```csharp
using Themis.Inference.Onnx;

services.Configure<RlcdOnnxPackerOptions>(
    configuration.GetSection("RlcdOnnxPacker"));
services.AddThemisOnnxModelPackers();
```

```json
{
  "RlcdOnnxPacker": {
    "defaultRepository": "owner/model",
    "defaultRevision": "release-1",
    "defaultModelFile": "model.onnx",
    "defaultTokenizerFile": "tokenizer.json",
    "defaultConfigFile": "model-config.json",
    "defaultSequenceLength": 512,
    "defaultMaxOptions": 32,
    "externalDataFiles": ["weights/model.bin"],
    "includeExtensions": [".onnx", ".json", ".bin"],
    "excludeFileNames": ["README.md"]
  }
}
```

Non-empty `ModelPackRequest` values override configured string/list/numeric
defaults; a Hugging Face revision embedded in a `/tree/` or `/resolve/` source
URL remains authoritative. Explicit request filters replace the configured
filter of the same category.
The ONNX graph's external-data references take precedence over configured
external-data files; those files are used when the graph does not declare any.
Sequence length and option width can be configured as defaults but remain
per-request overrides and are still validated against the model graph and
written into the manifest. Options are captured when the singleton packer is
first resolved; updating the options monitor does not alter an already-created
packer.

Hugging Face acquisition flattens selected repository files into the bundle
root. `ThemisOptions.HuggingFaceIncludeFileNames`,
`HuggingFaceExcludeFileNames`, `HuggingFaceIncludeExtensions`, and
`HuggingFaceExcludeExtensions` filter by basename or exact repository-relative
path and extension; exclusions take precedence. Required manifest artifacts
cannot be excluded, and selected files with colliding basenames are rejected.
The downloaded manifest paths and hashes are updated, including ONNX external
data locations. ONNX role overrides are configured under the `onnx` provider
key (`tokenizerFile` and `onnxModelFile`) and must refer to manifest-declared
files. These configuration values are read when services/providers are
created; changing options does not reload existing sessions.

The legacy acquisition contract accepts branch names. For externally controlled
production models, configure `ThemisOptions.ModelArtifactTrustPolicy`. Strict
policy mode requires a full 40-character commit revision and can additionally
pin an expected manifest SHA-256 and per-file repository-path SHA-256 values:

```csharp
const string revision =
    "0123456789abcdef0123456789abcdef01234567";
options.Model =
    $"https://huggingface.co/my-org/my-model/tree/{revision}";
options.ModelArtifactTrustPolicy = new ModelArtifactTrustPolicy
{
    ExpectedRevision = revision,
    ExpectedManifestSha256 = "<externally-obtained-64-hex-digest>",
    ExpectedFileSha256 = new Dictionary<string, string>
    {
        ["model/decision.onnx"] = "<externally-obtained-64-hex-digest>"
    }
};
```

The trust values must come from an independent trusted release record, not the
same remote repository. Trust-policy identity is included in the cache key.
Strict acquisitions never reuse a prior writable bundle: each resolution uses a
fresh trust-scoped directory and revalidates source digests. Revision or digest
mismatches fail with `ThemisConfigurationException`; no weaker fallback is
attempted.

The GGUF packer's repository, revision, role filenames, optional supporting
files, model-file allowlist, and file filters are configurable through
`RlcdGgufPackerOptions`. Register configuration from an application section
before resolving the packer:

```csharp
services.Configure<RlcdGgufPackerOptions>(
    configuration.GetSection("RlcdGgufPacker"));
services.AddThemisRlcdGgufModelPacker();
```

Only format and model-contract requirements remain intrinsic: the selected
GGUF backbone, safetensors head, tokenizer, and configuration must be present
and pass validation. The packer does not impose a repository, revision,
filename allowlist, or Laya file defaults when these options and the
`ModelPackRequest` do not supply them.

## RLCD GGUF decisions

Use `Themis.Inference.Gguf` and `Themis.Inference.Gguf.Runtime` for new GGUF
code. `AddThemisRlcdGgufDecisionInference()` registers the typed decision
provider for the model-specific GGUF backbone and RLCD safetensors head. It
sends token IDs to an externally managed llama.cpp `/embedding` endpoint and
runs the two-layer decision head in the .NET process. The application manages
the external server lifecycle.

For an Ollama-served System One model, register
`AddThemisOllamaSystemOneDecisionInference()`.
The `THEMIS_RLCD_GGUF_MODEL_PATH` environment variable identifies the packed
bundle directory. When unset, the default is
`%LOCALAPPDATA%\Themis\models\laya-gguf`.

## Ollama System One decisions

`AddThemisOllamaSystemOneDecisionInference()` adapts Ollama's `/v1/systemone`
endpoint to `IDecisionInferenceProvider`. It is distinct from the
llama.cpp-backed RLCD GGUF provider. Ollama must
be version 0.35.0 or later, and the selected local model must be trained for
System One. Ollama-compatible GGUF support does not imply that an arbitrary
GGUF model implements System One.

The provider maps choice, score, and noul results to Themis' typed answers. It
uses the shared decision request's state, questions, and namespaced extras.
Themis-owned model context is placed under `extras.themis`, including the central
question and any attribute-driven `currentResults`; application extras remain
in their own namespaces. The Ollama adapter sends this context in a versioned
System One `state` envelope. `Task` and `Language` are routing hints rather
than model inputs. System One does not support tools, streaming, or generation
controls.

`[IncludePreviousResults]` enriches `DecisionRequest.Extras` while keeping the
original `State` unchanged. ONNX and RLCD GGUF providers project those extras
into their existing model-input shape; requests without extras retain their
existing input.

## Decision inference and host-owned chat

The built-in ONNX contracts produce typed decision logits, and the RLCD GGUF
provider requests embeddings before applying its typed decision head. Neither
path performs autoregressive text generation or produces assistant tool calls.
Themis is focused on typed RLCD decisions. Applications that need chat or tool
generation should use a dedicated provider package and can connect that host
client to typed decisions through `Themis.Maf`'s decision proxy or function
registration.

## Inference contracts

`OnnxDecisionInferenceProvider` dispatches by the contract declared in the
bundle manifest. Transformers sequence classification is an ONNX contract, not
a separate runtime: it shares the provider's session, BPE input preparation,
and answer mapping, while using the contract's single logits output. The
provider owns bundle/session lifecycle and delegates preprocessing, tensor
construction, output interpretation, and answer mapping to a per-bundle
contract handler.

Set `THEMIS_MODEL_PATH` to an absolute model-data directory when resolving a
bundle by local name or caching downloads. Direct local `ModelBundleDirectory`
configuration does not need that variable. Hugging Face credentials are read
only from `HF_TOKEN`; downloaded bundles are cached beneath `THEMIS_MODEL_PATH`.

## Runtime memory

`OnnxDecisionInferenceProvider` owns its ONNX session and artifact bundle and
loads only the tokenizer required by the bundle contract. Dispose the provider
when it is no longer needed. ONNX Runtime allocates native memory, so the
managed heap alone does not describe inference memory use; compare process
private bytes and working set with managed heap measurements.

## Implementing custom model support

Themis' built-in ONNX provider is not a universal ONNX graph runner. ONNX
manifest schema version 1 accepts these contracts:

- `typed-heads`: BPE tokenizer, token IDs and attention mask (optional token
  type IDs), fixed sequence length, and separate choice, score, and noul logits.
- `transformers-sequence-classification-v1`: BPE tokenizer, token IDs and
  attention mask (optional token type IDs), fixed sequence length, label count,
  and one logits output. Themis maps the declared labels to typed answers.
- `rlcd-v1`: token IDs, attention mask, marker positions/mask, question type,
  decision/action logits, sequence length, maximum option count, and an
  optional opt-in capability for multi-question batching.

RLCD bundles declare `rlcdContractType: "rlcd-v1"` and
`rlcdModelContract`. The loader rejects the removed `laya-v1` contract and
`layaModelContract` manifest property; repack or migrate those manifests before
upgrading.

All ONNX manifests identify the model, architecture, ONNX model path, and files
to validate. Each declared file may include a byte length and SHA-256 checksum.
Built-in contracts additionally require their input/output shapes, weights and
tokenizer paths, and the Hugging Face BPE tokenizer format. Schema version 1 and
the ONNX runtime remain shared compatibility boundaries.

Custom ONNX contracts can be registered with
`AddThemisOnnxDecisionContractFactory<TFactory>()`. A factory receives the
validated manifest, an artifact-path map, the resolved ONNX model path, and an
optional tokenizer path. Custom manifests may omit the otherwise built-in-only
weights/tokenizer roles and tensor-shape fields. Unknown manifest properties
are available as `manifest.CustomMetadata`; factories can validate them with
`ValidateManifest`, which runs after shared schema, declared-file, and
checksum checks. Handlers receive the shared ONNX session runner so custom
contracts preserve the selected execution-provider's run and scheduling
policies. The built-in factories and handlers remain internal.
`CanHandle` should be deterministic and side-effect-free because acquisition
and provider initialization both consult it. A new manifest schema or runtime
still requires a custom loader/provider boundary; a custom tokenizer format
must be implemented and validated by the custom factory/handler.

The built-in answer mapping is part of these contracts: choice logits become
softmax probabilities; score logits become a probability distribution and an
expected ordinal score; scalar noul logits use a sigmoid, while RLCD's
two-class noul logits use softmax. RLCD bundles may provide temperature
calibration by question type or question type and option-count bucket. Themis
does not infer these semantics from arbitrary graph outputs. When an RLCD ONNX
graph declares a separate action-logits output, Themis also exposes the first
class's softmax probability under each answer's optional
`extras.laya.actionProbability` field. The answer-level `extras` value can hold
arbitrary JSON for provider-specific metadata without adding fields to every
typed answer.
The built-in packer reads `rl_agent_config.json` as well as the legacy
`laya_config.json` for calibration. Multi-question batching is declared by
`rlcdModelContract.supportsQuestionBatching` in the bundle manifest, defaults
to `false`, and must be enabled only after validating the graph with a batch
larger than one. ONNX dynamic dimensions alone are not evidence of safe
batching. The DirectML batch-size-one compatibility override applies only
when this capability is disabled. The built-in packers package/copy model
artifacts and write manifests; they do not train or convert arbitrary models.

The separate RLCD GGUF bundle is also model-specific: it combines a GGUF
backbone, a Hugging Face tokenizer/config, and a float32 safetensors head. The
manifest declares backbone/head/tokenizer/config paths, encoder and head
sequence lengths, hidden width, head layer count, and optional calibration
temperatures. The .NET head implementation expects its defined tensor names
and shapes, three question-type embeddings, attention heads of width 64, and a
four-times-expanded feed-forward layer. These values and tensors are not a
generic GGUF extension contract.

The GGUF package exposes `IRlcdGgufDecisionContractFactory`,
`IRlcdGgufDecisionContract`, and `IGgufEmbeddingClient` for custom RLCD GGUF
contracts and embedding runtimes. Register factories with
`AddThemisRlcdGgufDecisionContractFactory<TFactory>()` and a custom embedding
client with `AddThemisGgufEmbeddingClient<TClient>()`. The default RLCD
contract and llama.cpp HTTP client remain internal; custom providers can also
consume the public interfaces directly.

For a custom ONNX contract that uses a manifest accepted by the built-in
loader, register an `IOnnxDecisionContractFactory` rather than replacing
session or accelerator management. For a new manifest format, runtime,
request/response semantics, or bundle validation scheme, implement an
`IDecisionInferenceProvider` and its own loader/validator as needed. Register
custom services through the `AddThemis` `configureServices` callback; set
`ThemisOptions.DefaultModel` to the model ID your provider expects. The
contract interfaces are reusable extension points, not a promise that the
built-in manifest loader accepts arbitrary fields.

For an ONNX model using an additional ONNX Runtime execution provider, register
an `IInferenceRuntimeInitializer` that makes that provider available and an
`IOnnxExecutionProviderPolicy` for its selection priority, provider options,
session settings, and any worker-thread or serialized-run requirements. Add
the policy through `AddThemisOnnxExecutionProviderPolicy<TPolicy>()`; the
composition root passes registered policies to local and remote ONNX providers.
Use `PreferAccelerator`, `RequireAccelerator`, or `RequireGpu` when the policy
must explicitly select a discovered device; `RuntimeDefault` deliberately
leaves selection and session creation to ONNX Runtime.
When Windows ML or another runtime registers several execution providers, set
`RequiredExecutionProviderName` to the exact ONNX Runtime provider name to
select one deterministically. The named provider is mandatory: if it is not
registered, inference fails rather than falling back to CPU. The execution
preference still enforces the selected device type.

```csharp
services.AddThemisWinML(new InferenceRuntimeConfiguration
{
    ExecutionPreference = InferenceExecutionPreference.RequireGpu,
    RequiredExecutionProviderName = "DmlExecutionProvider"
});
```

The built-in DirectML policy preserves DirectML's current session and
serialized-run requirements. Unrecognized execution providers use the generic
ONNX session defaults; they are not automatically validated or supported by
Themis.

For Intel GPU/NPU execution, add the optional `Themis.Inference.OpenVINO`
package and call `AddThemisOpenVINO()`. It registers the Intel OpenVINO plugin
and applies its session policy while reusing the existing ONNX bundle and
answer contracts. The default configuration requires an accelerator; use
`PreferAccelerator` only when CPU fallback is acceptable. The upstream plugin
package provides Windows x64 and Linux x64 native assets. Validate model
compatibility and actual device execution on the target hardware; package
assets or provider registration alone are not evidence of accelerator support.

For AMD GPU execution on Linux, add the optional
`Themis.Inference.MIGraphX` package and pass the absolute path to an ONNX
Runtime-compatible MIGraphX plugin library to
`AddThemisMIGraphX(pluginPath)`. The plugin must match the managed ONNX
Runtime version used by Themis; ROCm and MIGraphX native dependencies are
supplied by the deployment, not this package. The integration requires a GPU
by default and does not fall back to CPU unless configured with
`PreferAccelerator`. The AMD hardware path has not been validated in this
repository.

For the native ONNX Runtime WebGPU plugin prototype on Linux x64, add
[`Themis.Inference.WebGpu`](../Themis.Inference.WebGpu/README.md) and call
`AddThemisWebGpu()`. It is available through the NuGet preview lane, uses the
upstream WebGPU plugin package under a `-preview` version, and requires a
system Vulkan loader. The
integration has not been validated on target hardware and is not a
device/model support claim.

For Apple Silicon, add the optional
[`Themis.Inference.CoreML`](../Themis.Inference.CoreML/README.md) prototype and
call `AddThemisCoreML()`. The package is published with a `-preview` NuGet
version. The host must load a matching macOS arm64 ONNX
Runtime native library built with Core ML support (`--use_coreml`); the
prototype does not bundle or replace that library. It prefers an exposed
Neural Engine over GPU and matches `MLComputeUnits` to the selected device, but
does not guarantee accelerator placement for any model node. Apple-hosted
package, signing, and hardware-profile validation remain outstanding, and
preview publication is not a platform or model support claim.

This boundary allows optional provider packages for technologies such as
NVIDIA CUDA/TensorRT or Qualcomm QNN without putting their native dependencies
in the base package. A vendor package should own its runtime registration,
provider policy, platform/RID constraints, and hardware-specific tests. For a
non-ONNX runtime, implement `IDecisionInferenceProvider` instead of forcing it
through the ONNX policy interface.

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

services.AddThemisDecisionRouter(new DecisionRouterOptions("vendor-model-v1")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
services.AddSingleton<IDecisionInferenceProvider, VendorDecisionProvider>();

services.AddThemisModelPackers();
services.AddKeyedSingleton<IModelPacker, VendorModelPacker>("vendor-format-v1");
```

`ModelPackRequest` provides common source/output, model/tokenizer/config file,
external-data, sequence-length, option-count, revision, and download controls.
For additional author-specific settings, give the custom packer its own
options/configuration and use a model-owned builder to create that request and
the associated bundle.

An author may use a Builder pattern in their own package or tool to compose
source discovery, model-specific packing, calibration, manifest writing, and
provider registration. Themis does not require a generic Builder: its current
extension seams are `IModelPacker`, `IDecisionInferenceProvider`, and
`IServiceCollection`. A custom packer can receive additional author-specific
options from DI rather than expanding the shared `ModelPackRequest` for
unrelated model families.

## License and model notices

The Themis inference code is licensed under MIT, and the NuGet package includes
the Themis license text. Model weights and tokenizers are separate assets with
their own terms; they are not relicensed by Themis or included in this NuGet
package. The built-in packers copy root-level `LICENSE`, `LICENCE`, `NOTICE`,
`COPYING`, and `COPYRIGHT` files from a source repository when present
(including common extensions and suffixes). Check the upstream terms yourself
and supply any required notices that are not available as root-level files
before redistributing a bundle.

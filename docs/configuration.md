# Model configuration and providers

## Configure a model

For an already prepared local ONNX bundle, use its absolute directory. The
composition root validates the bundle and derives the default route from its
manifest model ID:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\mattepiu-laya-onnx";
    options.Rlcd.PromptAndOptionsTokenBudget = 160;
    options.Rlcd.MaximumTokensPerOption = 40;
});
```

The default ONNX provider uses `ThemisOptions.Rlcd` to configure text
preprocessing. The defaults are a combined 192-token prompt/options budget and
at most 48 tokens per option. The budget must be at least 16, the per-option
limit must be between 4 and the combined budget, and the combined budget must
leave four positions within the bundle's declared sequence length.

Requests without an explicit model use that single bundle, regardless of
language or task routing. An optional `DefaultModel` or an explicit request
model must match the bundle's manifest `modelId`; it is not the bundle
directory name. For example, the RLCD ONNX packer derives
`modelId: "laya-onnx"` from `Mattepiu/laya-onnx`. This direct-bundle setup does
not require `THEMIS_MODEL_PATH`.

To resolve a local bundle by name or a Hugging Face model source by URL,
continue to use `ThemisOptions.Model`. Local names require `THEMIS_MODEL_PATH` to
be set to an absolute model-data directory; it is also the root for downloaded
bundle caches. Provider resolution fails explicitly when it is missing or
relative; there is no machine-local or application-base fallback. If
`ThemisOptions.ModelStorageDirectory` is set, it must match this environment
value. Runtime downloads remain opt-in. Direct `ModelBundleDirectory`
configuration does not need `THEMIS_MODEL_PATH`.

For a local ONNX directory that may or may not already be a valid bundle, set
`ModelBundleDirectory` and explicitly opt in to packing:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\my-decision-model";
    options.PackOnMissingManifest = true;
});
```

The directory may contain a valid bundle, source artifacts, or extra files.
With packing enabled, Themis uses a valid existing manifest; if it is missing or
invalid, it attempts to create a fresh `manifest.json` from compatible ONNX and
tokenizer artifacts. Packing is disabled by default, so existing
`ModelBundleDirectory` and `Model` setups continue to require a valid prepared
bundle unless `PackOnMissingManifest` is set. These two source settings are
mutually exclusive.

Bundle artifact paths and provider overrides must remain inside the configured
bundle. Themis rejects path traversal and filesystem links that resolve to an
external file for ONNX and GGUF artifacts. Keep model directories in
administrator-controlled storage and verify upstream model licenses and
provenance; manifest hashes detect bundle corruption but are not a substitute
for trusted source or signed artifact verification.

`AddThemis` registers the built-in RLCD ONNX packer with conventional defaults
(`model.onnx`, `tokenizer.json`, sequence length 512, and 32 maximum options).
This removes the need to construct a `ModelPackRequest` for the common local
layout. Nonstandard artifact names or model limits can be set once through
`RlcdOnnxPackerOptions`; the packer still validates that the graph follows the
Themis RLCD ONNX tensor semantics. This is not a generic packer for arbitrary
ONNX graphs.

An upstream repository may provide a complete `manifest.json`; Themis validates
and uses it as-is. When Themis generates a manifest, an optional manifest
template can override only supported metadata and tensor names. It cannot
replace packer-derived file hashes, shapes, or the contract type, nor add input
preprocessing the provider does not implement. The template is included in the
generated bundle for traceability.

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
```

The name resolves to `C:\models\laya-production`. It must contain a prepared
Themis-compatible bundle unless `PackOnMissingManifest` is enabled, in which
case the built-in packer prepares compatible local ONNX artifacts in place.

To download a prepared bundle from Hugging Face:

```csharp
using Themis.Inference.Artifacts;

services.AddThemisHuggingFaceModelDownloader();
services.AddThemis(options =>
{
    options.Model =
        "https://huggingface.co/my-org/laya-receptron/tree/<commit-sha>";
    options.HuggingFaceCacheDirectory = "cache";
    options.AllowModelDownloads = true;
    options.ModelArtifactTrustPolicy = new ModelArtifactTrustPolicy
    {
        ExpectedRevision = "<same-40-character-commit-sha>"
    };
});
```

Model downloads are disabled by default. Both downloader registration and
`AllowModelDownloads = true` are required to fetch remote artifacts. When
`PackOnMissingManifest` is also enabled, a remote repository without
`manifest.json` is packed into the local cache; otherwise it must already
contain a prepared bundle. The optional cache path must stay beneath
`THEMIS_MODEL_PATH`. Private Hugging
Face credentials are read only from `HF_TOKEN`; supply the secret through the
host environment or a secret manager, not source code.

`AllowModelDownloads` permits fetching missing remote artifacts; it does not
force a download or refresh. A valid cached bundle remains usable without
network access, and a direct local path is local-only. Model packing uses the
same explicit download opt-in. Supplying `ModelArtifactTrustPolicy` adds strict
external pinning: the configured URL revision must be a full commit SHA and
optional manifest/file SHA-256 values must match. Requests without the policy
retain the existing branch-based compatibility behavior. A strict request uses
a fresh trust-scoped cache directory on each resolution and does not reuse
writable bundle receipts as a security boundary.

If model setup, bundle preparation, or provider configuration fails, follow
the [support-report checklist](support-reporting.md). Package-specific
requirements and status remain in the [package selector](packages.md).

## Shared provider and artifact settings

The default ONNX provider uses manifest paths by default. Applications can
override the tokenizer or ONNX model role through the provider configuration,
but each override must name a file already declared by the bundle manifest;
manifest checksums and contract validation remain authoritative. Configure
these settings through the same options section used by `AddThemis`:

```json
{
  "Themis": {
    "providers": {
      "onnx": {
        "properties": {
          "tokenizerFile": "tokenizer.json",
          "onnxModelFile": "model.onnx"
        }
      }
    },
    "huggingFaceIncludeExtensions": [".onnx", ".json", ".bin"],
    "huggingFaceExcludeFileNames": ["README.md"]
  }
}
```

```csharp
services.AddThemis();
services.Configure<ThemisOptions>(configuration.GetSection("Themis"));
```

Provider entries are indexed by registration key. The unkeyed default ONNX
provider uses the `onnx` key; provider-specific property values are read as
strings and can also contain JSON values for typed `GetProperty<T>` reads.
`extras` is available for application/provider-specific values that do not
belong to a common setting. Hugging Face filename filters match either a
basename or an exact repository-relative path; extension filters match the
extension. Include filters are optional, exclusions win, and required manifest
artifacts cannot be filtered out. Downloaded files are flattened to one
directory level; duplicate basenames are rejected. Existing ONNX external-data
references are rewritten to the flattened names.

The root `ThemisOptions` values are captured when their singleton services are
created, and provider path choices are captured when the provider is resolved.
Changing options later does not reload an already-created provider, session, or
artifact source.

The built-in RLCD ONNX packer has a separate options section for source and
artifact defaults. It is intentionally distinct from inference-provider
settings:

```json
{
  "RlcdOnnxPacker": {
    "defaultRepository": "owner/model",
    "defaultRevision": "release-1",
    "defaultModelFile": "model.onnx",
    "defaultTokenizerFile": "tokenizer.json",
    "defaultConfigFile": "model-config.json",
    "defaultManifestTemplateFile": "manifest-template.json",
    "defaultSequenceLength": 512,
    "defaultMaxOptions": 32,
    "externalDataFiles": ["weights/model.bin"],
    "includeExtensions": [".onnx", ".json", ".bin"],
    "excludeFileNames": ["README.md"]
  },
  "RlcdOnnxContract": {
    "defaultTokenIdsInput": "input_ids",
    "defaultAttentionMaskInput": "attention_mask",
    "defaultMarkerPositionsInput": "marker_pos",
    "defaultMarkerMaskInput": "marker_mask",
    "defaultQuestionTypeInput": "qtype",
    "defaultDecisionLogitsOutput": "logits",
    "defaultActionLogitsOutput": "act_logits"
  }
}
```

The optional template contains only overrides. For example:

```json
{
  "modelId": "my-decision-model",
  "architecture": "custom-rlcd-export",
  "rlcdModelContract": {
    "tokenIdsInput": "input_ids",
    "attentionMaskInput": "attention_mask",
    "markerPositionsInput": "marker_pos",
    "markerMaskInput": "marker_mask",
    "questionTypeInput": "qtype",
    "decisionLogitsOutput": "logits",
    "actionLogitsOutput": "act_logits",
    "temperature": [1.0, 1.1, 1.2],
    "temperatureByOptions": {"choice:2": 1.05}
  }
}
```

Only `modelId`, `architecture`, RLCD input/output names, and positive
temperature values are overridable. Unknown fields are rejected. The selected
input/output names must exist in the ONNX graph; the graph must still implement
the RLCD input and output semantics. `ManifestTemplateFile` on
`ModelPackRequest` overrides `defaultManifestTemplateFile`.

```csharp
using Themis.Inference.Extensions;
using Themis.Inference.Onnx;

services.Configure<RlcdOnnxPackerOptions>(
    configuration.GetSection("RlcdOnnxPacker"));
services.Configure<RlcdOnnxContractOptions>(
    configuration.GetSection("RlcdOnnxContract"));
services.AddThemisOnnxModelPackers();
```

The seven `default...Input` and `default...Output` values let an application
set tensor-name defaults for RLCD ONNX exports that use nonstandard names. The
properties belong to the separate `RlcdOnnxContractOptions` type, preserving
the existing packer-options contract. Bind the `RlcdOnnxContract` section with
`services.Configure<RlcdOnnxContractOptions>(...)`, or configure them
programmatically:

```csharp
using Themis.Inference.Extensions;
using Themis.Inference.Onnx;

services.ConfigureThemisRlcdOnnxContractDefaults(options =>
{
    options.DefaultTokenIdsInput = "tokens";
    options.DefaultAttentionMaskInput = "mask";
    options.DefaultMarkerPositionsInput = "positions";
    options.DefaultMarkerMaskInput = "positions_mask";
    options.DefaultQuestionTypeInput = "question_type";
    options.DefaultDecisionLogitsOutput = "scores";
    options.DefaultActionLogitsOutput = "actions";
});
```

For each tensor name, a per-model manifest template value takes precedence over
the configured default; otherwise the packer uses its current convention or
graph-based output-name selection. The chosen input/output names must exist in
the ONNX graph and are written into the generated manifest, which remains the
provider's authoritative contract. Configuration changes tensor-name mapping
only; the graph must still implement Themis' RLCD tokenization, preprocessing,
tensor shapes, and output semantics. Invalid names fail packing rather than
producing a bundle that fails later during inference.
The decision output must have the RLCD decision-logit semantics, and a
separate action output must contain action logits. If an export exposes action
probabilities instead, do not map that output as logits; omit the auxiliary
head by mapping it to the decision output only when that matches the model's
intended behavior, or implement an adapter for its actual semantics.

This makes the default packer configurable for models whose RLCD contract is
the same but whose exported tensor names differ; it does not make arbitrary
decision models RLCD-compatible. Different tokenization/preprocessing,
tensor layouts, or output meanings still need model-specific behavior. The
pinned Receptron comparison described in `docs/testing.md` is evidence for that
one export only, not a general compatibility claim for a model family.

These are pack-time artifact/contract settings, so they belong to
`RlcdOnnxContractOptions`, not `ThemisConfiguration.providers.onnx`; provider
configuration is used at inference time and cannot make an incompatible graph
follow the RLCD contract. `ThemisConfiguration` and provider extension methods
remain appropriate for shared or provider-runtime behavior, not as a second
source of model-manifest truth.

`AddThemisOnnxModelPackers` registers the logging services needed by its
structured packer logs. Themis does not choose a logging sink; configure
providers such as console, file, or telemetry logging in the host.

Explicit non-empty `ModelPackRequest` values take precedence over these
defaults; request filters replace the configured filter in the same category.
A revision embedded in a Hugging Face `/tree/` or `/resolve/` source URL remains
authoritative. Graph-declared ONNX external-data references take precedence
over configured external-data files. Sequence length and maximum options can
be configured as defaults, but explicit request values override them and the
resolved values are validated against the graph and written into the manifest.
The packer snapshots these settings when first resolved, so later monitor
changes do not alter it.

The repository must contain `manifest.json`, or, when packing is enabled, the
source ONNX file, tokenizer, and any external ONNX data files. The SDK downloads
and validates those files on a cache miss only when downloads are enabled and an
`IModelDownloader` is registered. If the downloader is missing, acquisition
fails with actionable registration/local-bundle guidance.

For a non-ONNX provider, register an implementation of
`IDecisionInferenceProvider` explicitly. Themis does not register a
deterministic provider in production. Provider packages expose keyed overloads;
custom providers can use `AddThemisKeyedDecisionInferenceProvider`. Existing
unkeyed registration remains available and can be used alongside keyed
registrations as the default route.

For typed decisions from a non-ONNX provider, applications can reference
`Themis.Core` and the selected provider package without registering the default
ONNX runtime or model-artifact services. Register the shared decision router
alongside the provider:

```csharp
using Microsoft.Extensions.DependencyInjection;
using Themis.Common.Requests;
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

This uses the same `ThemisDecisionRouter` path as the default ONNX registration.
`AddThemis` remains the convenience entry point for applications that want the
default ONNX services.

Applications can keep the unkeyed provider as their default and register one or
more independently configured keyed providers. Keys are application-selected
registration names, not implementation type names, so the same provider
implementation can be registered more than once with separate endpoints:

```csharp
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Ollama.Extensions;

var services = new ServiceCollection();
services.AddThemisDecisionRouter(new DecisionRouterOptions("qwen3", MaxLoaded: 2)
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
services.AddThemisOllamaSystemOneDecisionInference(
    options => options.Endpoint = new Uri("http://localhost:11434/"));
services.AddThemisOllamaSystemOneDecisionInference(
    "secondary",
    options => options.Endpoint = new Uri("http://localhost:11435/"));

using var serviceProvider = services.BuildServiceProvider();
var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();
var decisionRequest = new DecisionRequest(
    JsonSerializer.SerializeToElement(new { customer = "Mina", issue = "duplicate invoice" }),
    "How should the support team resolve this issue?",
    new Dictionary<string, QuestionDefinition>
    {
        ["action"] = new(QuestionType.Noul, "Should the support team take action?")
    },
    model: "qwen3");
var response = await router.PredictRoutedAsync(
    new RouteRequest(decisionRequest, "secondary"),
    CancellationToken.None);
```

`RouteRequest.ProviderKey` selects the provider registration; the nested
`DecisionRequest.Model` continues to select a model within that provider.
Use `PredictRoutedAsync` and `PredictRoutedBatchAsync` for routed envelopes;
existing `PredictAsync(DecisionRequest)` calls use the unkeyed provider.
Keyed provider registrations isolate their options and provider-owned clients.
The router's model-selection options remain shared; set `DecisionRequest.Model`
when providers use different model identifiers.

For any provider implementing System One, reference
`Themis.Inference.Remote.SystemOne`; it supplies the standard request/response
mapping over the shared HTTP transport and lets the host customize mapped
requests and responses. The package makes no vendor assumptions about endpoint
or authentication. For Jev/TypeSafe AI's endpoint and API-key defaults,
reference `Themis.Inference.Remote.Jev`; its registration delegates to the
System One adapter. For other HTTP decision APIs, use
`Themis.Inference.Remote.Http` and provide an `IRemoteDecisionHttpProtocol`
implementation. All options use the shared `IDecisionInferenceProvider`
contract, while applications remain free to implement that provider directly
for any transport. See the
[`System One`](../src/Themis.Inference.Remote.SystemOne/README.md),
[`HTTP transport`](../src/Themis.Inference.Remote.Http/README.md), and
[`Jev`](../src/Themis.Inference.Remote.Jev/README.md) package guides.

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Remote.Jev;

services.AddThemisJevDefaultDecisionInference();
services.AddThemisDecisionRouter(new DecisionRouterOptions("jev-latest")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
```

For a gRPC decision service using Themis' default protobuf contract, reference
`Themis.Inference.Remote.Grpc`. It provides a configurable client protocol and a
server service backed by `ThemisDecisionRouter`; authentication, deadlines,
interceptors, and transport settings remain host-configured. For another RPC
framework or wire contract, reference `Themis.Inference.Remote.Rpc` and
implement `IRemoteDecisionRpcProtocol` using the host's client. See the
[`gRPC`](../src/Themis.Inference.Remote.Grpc/README.md) and
[`transport-neutral RPC`](../src/Themis.Inference.Remote.Rpc/README.md)
package guides.

Windows-targeted applications can opt into Windows ML's execution-provider
catalog while continuing to use the same ONNX model bundles and inference
contracts:

```csharp
services.AddThemis(options => options.Model = "laya-production");
services.AddThemisWinML();
```

`AddThemisWinML` is available when targeting
`net10.0-windows10.0.18362.0` or later. Windows ML can download compatible,
certified GPU or NPU execution providers during the first inference; dynamic
hardware-specific providers require Windows 11 version 24H2 or later. The
regular `net10.0` target remains a cross-platform CPU ONNX Runtime path.
If execution-provider initialization fails, the inference call reports the
failure instead of silently falling back to CPU.

The optional `Themis.Inference.OpenVINO` package registers the Intel OpenVINO
plugin for the same ONNX bundles and contracts:

```csharp
services.AddThemis(options => options.Model = "laya-production");
services.AddThemisOpenVINO();
```

By default, `AddThemisOpenVINO()` requires a GPU or NPU and reports an error
instead of silently falling back to CPU. Pass
`new InferenceRuntimeConfiguration { ExecutionPreference = InferenceExecutionPreference.PreferAccelerator }`
to allow ONNX Runtime's default path when no accelerator is available. The
upstream plugin package supplies native assets for Windows x64 and Linux x64;
validate the exact model, device, driver, and runtime on each deployment
target. The integration has not been validated on Intel accelerator hardware
in this repository, so provider registration alone is not a support claim.

ModelTools provides an interactive quick-test flow with no arguments, or
accepts explicit `quick-test` options. The cross-platform tool exercises
typed ONNX decisions; the neighboring Windows-targeted tool adds WinML GPU
execution and confirms that a GPU provider actually ran model nodes:

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools -- quick-test `
  --bundle laya-production --scenario decision --device cpu

dotnet run --project .\examples\Themis.ModelTools.WinML -- quick-test `
  --bundle laya-production --scenario decision --device gpu
```

Use `--device both` to run decision checks on CPU and GPU; a missing GPU is
reported as skipped, never as a CPU-backed GPU success.

Use the optional service callback to select custom implementations of
`IDecisionInferenceProvider`, `IModelArtifactSource`,
`IInferenceRuntimeInitializer`, or other Themis services.
Custom registrations made in this callback take precedence over Themis defaults:

```csharp
services.AddThemis(
    options => options.Model = "my-model",
    configureServices: registrations =>
    {
        registrations.AddSingleton<IDecisionInferenceProvider, MyDecisionProvider>();
        registrations.AddSingleton<IModelArtifactSource, MyArtifactSource>();
    });
```

The callback uses standard `IServiceCollection` registration methods, so
applications can choose their own implementation types, factories, instances,
and lifetimes.

Model-packer registration is explicit and keyed. Register the built-in ONNX
packer with `AddThemisOnnxModelPackers()`, the RLCD GGUF packer from
`Themis.Inference.Gguf` with `AddThemisRlcdGgufModelPacker()`, or register a
custom `IModelPacker` under its format key; requesting an unregistered key
fails with a `KeyNotFoundException` rather than selecting an implicit default.

## Prepare an existing ONNX repository

The upstream `receptron/laya-onnx` and `Mattepiu/laya-onnx` repositories are
valid ONNX distributions but are not Themis bundles because they do not contain
`manifest.json`. Consumer applications can prepare compatible artifacts with
the public `AddThemisOnnxModelPackers` registration and
`IModelPackerRegistry`; the
[local ONNX quickstart](local-onnx-quickstart.md#2-obtain-or-prepare-a-compatible-bundle)
shows the complete API shape.

The following repository-maintenance command is evidence for the maintained
Mattepiu fixture. `Themis.ModelTools` is not distributed as a consumer CLI and
this command is not a supported product workflow:

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --source https://huggingface.co/Mattepiu/laya-onnx/tree/a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44 `
  --model-file laya.onnx `
  --tokenizer-file tokenizer.json `
  --output "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx" `
  --sequence-length 512 `
  --max-options 32 `
  --allow-download true `
  --format rlcd-onnx
```

Hugging Face downloads are opt-in for both model tools and runtime
acquisition. The `rlcd-gguf` packer validates and packages the selected
backbone, safetensors head, tokenizer, and config; it does not select a
repository or model-specific filenames unless configured. See
`examples/Themis.ModelTools/README.md` for a Laya example, offline packing, and
llama.cpp setup. GGUF artifacts use `THEMIS_RLCD_GGUF_MODEL_PATH` or
`%LOCALAPPDATA%\Themis\models\laya-gguf`, separate from `THEMIS_MODEL_PATH` and
Ollama storage.

The command copies the existing ONNX graph, external data, tokenizer, and
optional calibration configuration, discovers the graph's input/output names,
calculates hashes, and writes `manifest.json`. It does not convert the model.
Publish the resulting directory to a versioned Hugging Face repository or
place it below `ModelStorageDirectory`.

For a fused Laya export named `model.onnx`, pass `--model-file model.onnx
--config-file rl_agent_config.json`. The packer recognizes the named `logits`
and `act_logits` outputs and includes the matching `model.onnx.data` sidecar
when present. Batching is an artifact contract, not a Laya config setting:
`rlcdModelContract.supportsQuestionBatching` defaults to `false`; set it to
`true` in the packed manifest only after validating batches larger than one
against the graph and each claimed execution provider. If the capability is
disabled, the DirectML path keeps its batch-size-one compatibility override.
If an action-logits output is present, each answer includes its model-specific
signal under `extras.laya.actionProbability`; without that output, the Laya
namespace is omitted. Answer-level `extras` is an arbitrary JSON extension
point for provider-specific metadata.

Repository maintenance can validate the prepared fixture with:

```powershell
dotnet run --project .\examples\Themis.ModelTools -- validate `
  --bundle "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx"
```

The C# tool replaces the previous Python importer and validation scripts.
There is no Python dependency in the runtime or preparation workflow.

The integration-test fixture uses the same public Mattepiu repository at the
pinned revision above. It downloads the default and INT8 variants on demand,
then reuses the cached bundles from `THEMIS_MODEL_PATH` or
`%LOCALAPPDATA%\Themis\test-models`.

## Bundle contract

Every bundle uses `manifest.json` schema version `1` and declares:

- `runtime: "onnx"`;
- `contractType`, such as `typed-heads` or `rlcd-v1`;
- the canonical `rlcdContractType: "rlcd-v1"` discriminator for RLCD bundles;
- ONNX model and tokenizer paths;
- contract-specific tensor names and dimensions;
- declared files with optional SHA-256 and byte-length checks.

The RLCD contract uses `input_ids`, `attention_mask`, `marker_pos`,
`marker_mask`, and `qtype`, with decision and action outputs. Bundles use
`rlcdModelContract`; the removed `layaModelContract` and
`contractType: "laya-v1"` forms must be migrated to `rlcd-v1`. Themis performs
RLCD inference and maps the marker logits into typed choice, score, and noul
answers. The optional `supportsQuestionBatching` capability defaults
to false; enable it only for a batch-validated graph. The optional action head
is exposed under `extras.laya.actionProbability` on each answer when the ONNX
graph provides that output. RLCD training is outside Themis.

Raw ONNX, SafeTensors, arbitrary custom Transformers checkpoints, missing
tokenizers, unsupported contracts, invalid paths, and missing manifests are
rejected rather than guessed.

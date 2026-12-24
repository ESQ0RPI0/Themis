# Local ONNX quickstart

Use this path when your application must run inference in-process and you
already control a prepared model bundle. The sample is bundle-first: it does
not select a remote model, download artifacts, pack source files, or fall back
to another provider.

## 1. Install the .NET package

Themis currently supports .NET 10. Install the package in your application:

```powershell
dotnet add package Themis
```

The `Themis` package registers the default ONNX runtime, typed decision router,
bundle validation, and dependency-injection extensions.

## 2. Obtain or prepare a compatible bundle

The bundle directory must already contain:

- a `manifest.json` using Themis bundle schema version 1;
- an ONNX graph implementing a Themis decision contract, such as `rlcd-v1` or
  `typed-heads`;
- the tokenizer and any external ONNX data sidecars declared by the manifest;
- file hashes and byte lengths for declared artifacts where provided.

A raw or arbitrary ONNX checkpoint is not necessarily compatible. The graph's
tensor contract, tokenizer, and question/answer mapping must satisfy one of
Themis's supported ONNX contracts. Inspect
[bundle requirements](configuration.md#bundle-contract) before publishing or
moving a bundle.

For organization-controlled storage, prepare compatible source artifacts once
through the public packer registration:

```csharp
using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Packing;
using Themis.Inference.Extensions;

var services = new ServiceCollection();
services.AddThemisOnnxModelPackers();
await using var provider = services.BuildServiceProvider();
var registry = provider.GetRequiredService<IModelPackerRegistry>();

await registry.Get("rlcd-onnx").PackAsync(new ModelPackRequest
{
    Source = @"C:\source\compatible-rlcd-export",
    OutputDirectory = @"C:\models\support-decision",
    ModelRootDirectory = @"C:\models",
    ModelFile = "model.onnx",
    TokenizerFile = "tokenizer.json",
    SequenceLength = 512,
    MaxOptions = 32,
    AllowDownload = false
});
```

Replace the placeholders with the artifact names and limits established for
your graph. Packing creates a Themis manifest; it does not convert an arbitrary
ONNX model or make an incompatible contract usable. See
[Prepare an existing ONNX repository](configuration.md#prepare-an-existing-onnx-repository)
for the contract and trust requirements. Repository-only ModelTools is not the
consumer preparation CLI.

If you intentionally acquire a Hugging Face bundle instead, opt in explicitly
and pin the source revision with a full commit SHA. Follow the
[pinned acquisition configuration](configuration.md#configure-a-model);
also set a strict expected revision through `ModelArtifactTrustPolicy`. The
local sample below deliberately does not perform this acquisition.

## 3. Review trust, license, and storage

Treat model, tokenizer, manifest, and external-data files as executable
dependency inputs. Before use:

- verify the model's and tokenizer's licenses allow your intended use;
- review the publisher, revision, graph contract, and provenance;
- verify supplied SHA-256 values and preserve the publisher's signed checksums
  if available;
- store the bundle in application-controlled, non-user-writable production
  storage;
- account for the full model size, sidecars, temporary runtime files, and
  process memory.

The manifest detects declared-file changes; it is not a substitute for trusted
provenance or cryptographic signature verification.

## 4. Register Themis with an absolute bundle path

The bundle-first registration is:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\support-decision";
    options.AllowModelDownloads = false;
    options.PackOnMissingManifest = false;
});
```

`ModelBundleDirectory` must be absolute. This mode does not require
`THEMIS_MODEL_PATH`. Downloads and runtime packing remain disabled explicitly
so a missing or invalid manifest fails rather than causing a hidden network or
filesystem operation.

The local ONNX provider derives its route from `manifest.json`'s `modelId`.
Requests normally leave the model unspecified; if `DefaultModel` or a per-call
model is supplied, it must match that manifest value, not the directory name.

## 5. Run the sample

Pass the bundle either as the only positional argument or after `--bundle`:

```powershell
dotnet run --project .\examples\Themis.LocalOnnx -- "C:\models\support-decision"
dotnet run --project .\examples\Themis.LocalOnnx -- --bundle "C:\models\support-decision"
dotnet run --project .\examples\Themis.LocalOnnx -- --help
```

The sample sends one synthetic support scenario and requests three typed
answers: `Choice` for the response channel, `Score` for priority, and `Noul`
for callback. It maps them into an application-owned
`LocalOnnxDecisionSchema.Result`; values are not parsed from model text.

Output has a stable field order, wording, and invariant three-decimal
formatting. Exact labels, indexes, booleans, and probabilities depend on the
selected compatible bundle:

```text
Choice: email (confidence 0.842)
Score: urgent (index 2, confidence 0.731)
Noul: true (probability 0.812, confidence 0.812)
```

This is a format example, not a promised model result.

## Troubleshooting

- **The bundle path must be absolute**: pass the full directory path. Relative
  paths are rejected intentionally.
- **Missing `manifest.json`**: use a prepared bundle or run the explicit
  preparation workflow first. Do not enable packing in this sample as a
  fallback unless that filesystem mutation is an approved deployment action.
- **Model ID mismatch**: remove an explicit request/default model or make it
  equal the manifest's `modelId`.
- **Unsupported model contract or tensors**: confirm that the manifest,
  tokenizer, graph inputs, and graph outputs match a supported Themis contract.
  A syntactically valid ONNX file alone is insufficient.
- **File hash or length mismatch**: restore the immutable bundle from its
  trusted source; do not bypass manifest validation.
- **Missing native runtime asset**: restore and publish the application for the
  target OS/architecture, then verify the ONNX Runtime native files are in the
  application output.
- **Unexpected download attempt**: the direct bundle sample sets
  `AllowModelDownloads` to `false`. Check that your hosting application has not
  registered a different provider or enabled remote model configuration.

For remote-provider onboarding, pair this local sample with the
[support-triage remote example](../examples/Themis.SupportTriage/README.md).
For a restore, bundle, runtime, or provider failure, follow the
[support-report checklist](support-reporting.md).

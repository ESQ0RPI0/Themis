---
name: implement-model-packer
description: "Design and implement a custom Themis IModelPacker when asked to add a model format, source adapter, or bundle preparation flow."
user-invocable: true
---

# Implement a custom `IModelPacker`

## Purpose

Implement a complete model-packing flow that fits the target repository's
`IModelPacker` contract. Keep format-specific acquisition, validation, and
bundle creation out of the generic registry and avoid changing existing
packers unless the user requests it.

## Input contract

Start from the user's desired outcome and inspect the workspace for source
files, an existing bundle, model metadata, and related packers. The user does
not need to know the `IModelPacker` API or manifest format. Identify or confirm
the following before choosing implementation details:

- The model/source format and how source files are obtained.
- The model files and metadata required by the target runtime.
- The output artifact layout and manifest/runtime contract.
- A stable format key and whether the packer must be exposed through a CLI.
- Any authentication, cancellation, offline, or reproducibility requirements.

Use repository evidence and the artifacts themselves for defaults. Ask only
when a missing path or decision cannot be discovered and would materially
change behavior. Explain the question in ordinary terms; do not ask the user to
invent a model format, file list, or manifest contract.

Example request: “Prepare the model files in `C:\models\support-agent` so this
project can use them; put the result in `C:\models\prepared`.” If either path
is missing or ambiguous in the workspace, ask for just that path.

## Required investigation

Before editing:

1. Locate and read `IModelPacker`, its request type, registry, and registration
   extensions. In this repository, `IModelPacker` and
   `IModelPackerRegistry` are under `src\Themis.Core\Packing\`; the request is
   `ModelPackRequest.cs`.
2. Read the closest existing packer and its service registration. In this
   repository, compare `src\Themis.Inference\Onnx\RlcdOnnxModelPacker.cs` and
   `src\Themis.Inference.Gguf\RlcdGgufModelPacker.cs`; use the implementation
   whose source, runtime, and artifact lifecycle most closely match the
   request. Also read
   `src\Themis.Inference\Extensions\ModelPackerServiceCollectionExtensions.cs`.
   Treat these as examples, not format templates.
3. Inspect the model-tools CLI dispatch, existing packer tests, bundle loader,
   and relevant documentation.
4. Verify which project owns the implementation, registration, and any CLI
   integration. Keep references flowing in the repository's established
   dependency direction.

If paths differ in the target repository, find the corresponding symbols
rather than creating parallel contracts.

## Implementation task

Implement a sealed packer that:

- Implements `IModelPacker.FormatKey` with a unique, stable key.
- Implements `PackAsync(ModelPackRequest, CancellationToken)` and passes the
  cancellation token to every cancellable asynchronous operation.
- Validates required request data before performing expensive work.
- Uses the target format's real source and output contract; do not assume
  Hugging Face, ONNX, or the built-in RLCD manifest unless the request and
  repository require them.
- Writes only under a validated output root and rejects rooted or traversal
  paths before combining source-relative paths with that root.
- Produces all files and metadata required by the target runtime, validates
  the result through existing validators where available, and reports
  actionable errors rather than silently falling back.
- Handles streams and disposable native/network resources with deterministic
  disposal. Never log or persist credentials; use the repository's existing
  secret/configuration mechanism.

Register the packer by a keyed registration using the established composition
root and lifetime. Add CLI format selection only when requested or required by
the existing command architecture. Do not modify the generic registry to
special-case the new packer.

## Configuration and defaults

- Separate request values from packer defaults and document explicit
  precedence. Persist resolved contract values in the manifest and validate
  them against source artifacts.
- Respect immutable source revisions. Do not replace a pinned revision with a
  configured branch default or hard-code one model family's files and
  quantization into a generic packer.
- Snapshot or reload options deliberately; test and document that lifecycle.
- Before adding a packer, check whether a built-in one supports the model.
  The RLCD ONNX manifest template only overrides an allowlist of existing
  metadata, tensor names, and calibration. It does not replace the manifest or
  adapt preprocessing, tensor layout, or output semantics.
- Keep artifact paths, hashes, graph-derived shapes, and contract validation
  owned by the packer. Name overrides must resolve to graph tensors with the
  expected semantics; use model-specific input/output code when semantics
  differ.

## Tests and documentation

- Add focused tests for request validation, successful bundle creation, path
  safety, cancellation, and relevant failure propagation.
- For model-family support, pin a real artifact and add an integration test
  for its actual contract. Validate output semantics independently; do not
  assume different checkpoints must produce identical predictions.
- Follow the repository's current test framework and fixtures. Stub network
  or file dependencies where the project provides those seams; do not make
  ordinary unit tests depend on live remote services.
- Update the packer/CLI documentation with the format key, required inputs,
  produced files, configuration, and a realistic invocation.
- Do not add packages or unrelated abstractions without a demonstrated need.

## Output contract

Deliver the implementation, registration, targeted tests, and related
documentation. Explain the result without requiring packer terminology:
report where the bundle was written, what it contains, how the application
uses it, and the exact validation performed. State explicitly if an external
source or integration check was not run.

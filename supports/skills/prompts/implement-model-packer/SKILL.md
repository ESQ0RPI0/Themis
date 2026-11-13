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

- Separate per-operation values in `ModelPackRequest` from packer defaults.
  Add an options type in the packer's owning project when repository, revision,
  artifact paths, or filters should be app-configurable.
- Register options in the packer's service-registration extension and support
  both standard options binding (for example
  `services.Configure<PackerOptions>(configuration.GetSection("Packer"))`)
  and a configure callback where that matches adjacent packers.
- Resolve each value with an explicit precedence: request value, configured
  default, then a documented format-neutral fallback or a clear configuration
  error. Keep model-derived contract values in the request or artifact metadata
  rather than silently imposing defaults from an example model. When the
  contract allows configurable defaults, persist the resolved values in the
  output manifest and validate them against source artifacts.
- Respect source references that already pin immutable revisions; do not
  silently replace an explicit repository URL revision with a configured
  branch/revision default.
- Make allowlists optional and configurable. Do not hard-code a model family's
  repository, revision, quantization names, or artifact filenames into a
  generic packer foundation.
- State whether the packer snapshots options at construction or observes later
  updates, and test that behavior. Document the appsettings section and request
  override rules.

## Tests and documentation

- Add focused tests for request validation, successful bundle creation, path
  safety, cancellation, and relevant failure propagation.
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

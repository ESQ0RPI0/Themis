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

Identify or confirm the following before choosing implementation details:

- The model/source format and how source files are obtained.
- The model files and metadata required by the target runtime.
- The output artifact layout and manifest/runtime contract.
- A stable format key and whether the packer must be exposed through a CLI.
- Any authentication, cancellation, offline, or reproducibility requirements.

Use repository evidence for defaults. Ask the user only when a missing decision
would materially change behavior; do not invent a model format or manifest
contract.

## Required investigation

Before editing:

1. Locate and read `IModelPacker`, its request type, registry, and registration
   extensions. In this repository, the contract is in
   `Themis.Core\ModelPacking.cs`.
2. Read the closest existing packer and its service registration. In this
   repository, use `Themis.Inference\Onnx\RLCDOnnxModelPacker.cs` as an example,
   not as a format template.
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
documentation. Report the format key, integration/CLI surface, files
generated, and validation performed. State explicitly if an external source
or integration check was not run.

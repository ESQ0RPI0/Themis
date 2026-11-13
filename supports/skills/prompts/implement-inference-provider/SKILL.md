---
name: implement-inference-provider
description: "Implement a custom Themis decision-inference provider or ONNX execution-provider integration, including contracts, DI, packaging, tests, and hardware validation."
user-invocable: true
---

# Implement a custom decision inference provider

## Purpose

Guide complete custom inference implementations for Themis, from selecting the
right extension boundary through packaging and consumer validation. Keep
model-contract code, runtime/device code, and vendor-specific native
dependencies independently testable and optional. Users can describe the
desired outcome in ordinary terms; do not require them to know Themis API,
model, or hardware vocabulary before starting.

## Input contract

Start from the user's goal and any error or model directory they provide.
Inspect the repository, bundle, model metadata, and existing provider examples
before asking for technical details. Determine the runtime, typed-answer
semantics, target OS/architecture, CPU/GPU/NPU requirements, native
dependencies, and supported target frameworks from available evidence where
possible. Ask only for a missing decision or path that cannot be discovered and
would materially change the result. Explain choices in plain language; do not
ask the user to identify interfaces, tensor shapes, packages, or device APIs.
Do not upload private models, credentials, or user data.

Example request: “Add support for the model files in `C:\models\support-agent`.
Use the GPU when available, but keep CPU fallback.” If the folder or model
contract cannot be determined from the workspace, ask only for the specific
missing detail and briefly explain why. Never infer a support commitment from
a successful build on one machine.

## Output contract

Deliver the provider implementation, registration boundary, focused tests,
package and consumer documentation, and compatibility evidence. State which
provider/device combinations were actually exercised, which tests were
inconclusive or excluded, and which remain unsupported or unvalidated.

## Required workflow

1. **Map the extension points.** Read `IDecisionInferenceProvider`,
   `IInferenceRuntimeInitializer`, `InferenceRuntimeConfiguration`, the ONNX
   manifest/model contracts, `IModelPacker`, composition-root registrations,
   relevant tests, and project/package support policy. Reuse existing
   contracts only when their tensor, answer, ownership, and runtime semantics
   match the requested model.
2. **Choose the correct boundary.**
   - For a model already fitting a built-in ONNX manifest contract, use its
     packer and provider; do not create a parallel inference stack.
   - For another ONNX Runtime execution provider, implement its runtime
     registration and an `IOnnxExecutionProviderPolicy`. Configure provider
     priority/options, session settings, and run scheduling only for that
     provider. Register the policy with
     `AddThemisOnnxExecutionProviderPolicy<TPolicy>()`; choose an explicit
     accelerator preference when the policy must select a discovered device.
   - For a different model contract or non-ONNX runtime, implement
     `IDecisionInferenceProvider` and its own validation/input/output path.
     Do not force vendor-specific runtime objects into Themis.Common or Core.
3. **Preserve the decision contract.** Define validation, tokenizer and tensor
   shapes, batching, option limits, output interpretation, confidence and
   calibration semantics, cancellation, error behavior, and resource
   ownership. Derive these from the model artifact and manifest. Keep
   preprocessing and answer mapping testable without requiring accelerator
   hardware.
4. **Keep optional native runtimes isolated.** Put vendor dependencies and
   runtime registration in an optional provider package/project. Inspect
   transitive NuGet assets, native DLL/SO assets, runtime identifiers,
   architecture, licensing, and target-framework requirements. Do not make
   CPU-only or unrelated provider consumers restore or load GPU vendor
   binaries. Keep model weights outside runtime packages unless explicitly
   requested and licensed.
5. **Implement provider behavior deliberately.** Select only discovered,
   eligible devices. Preserve `RuntimeDefault`, preferred-accelerator fallback,
   and required-accelerator failure semantics. Apply options, memory settings,
   thread constraints, stream handling, and serialization only to the chosen
   provider. Do not assume every accelerator is DirectML or that every provider
   can run every node.
6. **Validate CPU and accelerator paths independently.** Cover typed outputs,
   supported batch/sequence/option boundaries, provider initialization,
   concurrent calls, cancellation, exceptions, and disposal. Hardware tests
   must require the target GPU/NPU provider, profile the graph, and assert
   placement of required operations. Mark tests inconclusive only when the
   requested hardware/provider is genuinely unavailable; never turn CPU
   fallback into a GPU pass.
7. **Validate the consumer package.** Pack the optional provider, inspect its
   nuspec and native assets, then restore/build/test a small consumer on each
   claimed target. Run the repository support-policy and release checks when
   framework, dependency, or release metadata changes. Update package
   documentation with prerequisites, provider/driver requirements, setup,
   diagnostics, and the GitHub issue-reporting path.

## Shared configuration

- Reuse Themis' shared configuration root for provider-independent `extras`
  and provider-keyed settings; do not introduce a second dictionary or a
  model-specific root when the existing structure fits.
- Keep provider-specific values under the actual provider registration key.
  For the unkeyed built-in ONNX provider, the current key is `onnx`; verify the
  key before documenting or using it. Treat configuration property names as
  stable consumer-facing keys and validate values at the provider boundary.
- Keep provider path selection distinct from manifest contracts: a configured
  artifact path must refer to a declared bundle artifact so integrity and
  contract validation remain effective.
- Capture provider settings at the established provider/session creation
  boundary. Do not claim hot reload for an already-created provider unless its
  full lifecycle is explicitly designed and tested for reload.
- Packer defaults belong to packer-specific options, not the inference
  provider's settings dictionary. Document the options section, request
  precedence, and snapshot behavior; keep model-contract dimensions explicit
  when they vary by artifact.

## Typed answers and provider-specific extras

- Keep the shared `ChoiceAnswer`, `ScoreAnswer`, and `NoulAnswer` fields limited
  to semantics that are stable across models. Do not add a fixed typed-answer
  property merely because one model emits an auxiliary head.
- Put model/provider-specific answer metadata in the optional per-answer
  `DecisionAnswer.Extras` JSON value. It can carry arbitrary JSON; namespace
  values whose meaning is model-specific, for example
  `extras.laya.actionProbability`.
- Keep output tensor names and shapes in the artifact/model contract. An
  `ActionLogitsOutput` mapping tells the provider which tensor to read; it is
  distinct from the consumer-facing answer metadata produced from that tensor.
- Omit `extras` when the provider supplies no additional metadata. Test that
  arbitrary JSON values serialize correctly, model-specific keys are
  namespaced, and ordinary typed answers retain their existing fields.
- Treat moving a field into `extras` as a JSON shape change. Check whether the
  old shape has shipped and document or stage a compatibility transition when
  consumers may already depend on it.

## Batching contracts

- Distinguish multiple questions for one state from batches of independent
  states. They use different APIs and can have different output, usage, and
  failure boundaries. A router's bounded concurrency is not proof of one
  vectorized provider call.
- Batch within a request only when the model contract and runtime/transport
  support the exact shape. A dynamic batch dimension or a server endpoint that
  accepts arrays is not sufficient evidence by itself; default to per-item
  execution when support is unknown.
- When batching is supported, preserve input order and identity, variable
  sequence lengths, per-item output shapes, token/usage accounting,
  cancellation, and the existing error contract. Validate missing, duplicate,
  or out-of-range response indices rather than silently shifting results.
- Keep the capability model-neutral and artifact-scoped. Do not use one
  example model's configuration field or naming convention as a shared
  provider rule. Validate every claimed execution-provider or transport path
  independently.

## Vendor and provider guidance

The repository contains provider examples across ONNX Runtime accelerators,
GGUF, and remote HTTP integrations. Current optional ONNX provider packages
include Windows ML, OpenVINO, CUDA, TensorRT, QNN, CoreML, WebGPU, and MIGraphX.
Inspect each package's README, registration, tests, and declared platform
requirements before choosing a template. These implementations do not imply
that every provider/model/platform combination is supported.

ONNX Runtime providers have different discovery, dependency, session-option,
partitioning, and hardware requirements. Treat each as an independent
implementation and validation target. For other model runtimes or remote
transports, follow the corresponding Themis provider boundary rather than
forcing the integration into an ONNX execution-provider policy.

For GPU evidence, record the exact execution-provider name, ONNX Runtime and
vendor package versions, operating system, architecture, device and driver,
model revision, request shape, and profile. Verify the specific operations
under investigation ran on the intended provider. Permit CPU partitioning when
the graph requires it, but do not let a profile with no required GPU work pass.

## Rules

- Do not broaden the shared model manifest or runtime-neutral Core API for
  fields used by one vendor or model family.
- Do not add a provider package, native dependency, target framework, or
  support claim without compatibility evidence and an explicit user request.
- Do not silently substitute CPU execution for required GPU/NPU execution.
- Keep provider-specific session policy out of model tokenization and typed
  answer mapping.
- Preserve existing packages, target frameworks, fallback semantics, and
  consumer contracts unless a reviewed change explicitly approves otherwise.
- Prefer one focused abstraction at a demonstrated selection/configuration
  boundary over vendor checks scattered through inference code.

## Themis implementation references

- `src\Themis.Core\Interfaces\IDecisionInferenceProvider.cs`
- `src\Themis.Core\Interfaces\IInferenceRuntimeInitializer.cs`
- `src\Themis.Core\Interfaces\InferenceRuntimeConfiguration.cs`
- `src\Themis.Inference\Providers\OnnxDecisionInferenceProvider.cs`
- `src\Themis.Inference\Providers\IOnnxExecutionProviderPolicy.cs`
- `src\Themis.Inference\Providers\OnnxInferenceSessionExecutor.cs`
- `src\Themis.Inference\Extensions\OnnxExecutionProviderServiceCollectionExtensions.cs`
- `src\Themis.Inference\README.md`
- `src\Themis.Inference.Gguf\RlcdGgufDecisionInferenceProvider.cs`
- `src\Themis.Inference.Remote.Http\README.md`
- `src\Themis.Inference.OpenVINO\OpenVinoServiceCollectionExtensions.cs`
- `.ci\support-policy.json`

Verify paths and behavior against the current branch before using these as
implementation facts.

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

Accept an optional `modelCostPreference` input: `low` (default), `balanced`,
or `quality-first`. When recommending inference models, prefer the least
expensive option that meets the validated quality, latency, license, and
support requirements. This is a prompt preference, not a way to change the
active Copilot model.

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
     `IDecisionInferenceProvider` only when its request and output semantics
     fit `DecisionRequest` and `DecisionResponse`. If the model returns
     independent per-entity scores, rankings, spans, or another result shape
     not represented by the shared typed answers, do not disguise it as a
     `ChoiceAnswer` or hide the primary result in `Extras`. Define a
     task-specific typed contract and provider boundary; do not broaden shared
     decision types until the new semantics and consumer need are explicit.
     Do not force vendor-specific runtime objects into Themis.Common or Core.
   - When modularizing a shared ONNX provider, isolate contract-specific
     artifact validation, tokenization/preprocessing, input construction, and
     output mapping behind handlers selected by the declared model contract.
     Reuse the session executor, keep execution-provider policy separate, and
     avoid a public plug-in registry for a single proof of concept.
3. **Prove model-contract compatibility before expanding a provider.**
   - Treat a valid bundle, successful packing, and successful inference as
     separate claims. A graph accepted by a packer is not automatically
     compatible with the provider's tokenizer, preprocessing, tensor, or
     answer semantics.
   - For the built-in RLCD ONNX path, verify all five semantic inputs
     (token IDs, attention mask, marker positions, marker mask, question type),
     output meanings, tokenizer behavior, dimensions, and calibration against
     the graph and model documentation. Names alone do not prove compatibility.
   - Use `ModelPackRequest.ManifestTemplateFile` or
     `RlcdOnnxPackerOptions.DefaultManifestTemplateFile` only for supported
     partial overrides: model ID, architecture label, existing RLCD tensor
     names, and calibration. The packer retains ownership of contract type,
     artifact paths/hashes, and graph-derived shapes. A template cannot add
     preprocessing or make a different tensor layout compatible.
   - RLCD tensor-name defaults are also available through typed
     `RlcdOnnxContractOptions`. A per-model template takes precedence;
     the selected names are graph-validated and written into the generated
     manifest. Keep these pack-time contract settings separate from runtime
     `ThemisConfiguration.providers` values.
   - Do not interpret probability outputs as logits. If an optional auxiliary
     head has different semantics and is not needed, the current RLCD contract
     can map its action output to the decision output to omit that head's
     extras; otherwise implement and validate the needed output mapping.
   - For a model-family extension, pin the Hugging Face revision and compare a
     baseline and adapted bundle on the same typed request. Validate answer
     kinds and probability distributions, and log both predictions for
     review; distinct model weights are not expected to produce identical
     answers.
   - For a nonstandard model-contract proof of concept, keep the adapter and
     supplemental preprocessing in a test project. Pin the model revision,
     use representative inputs, and test preprocessing and output semantics,
     not just session creation. A passing test-only adapter is evidence for
     that case, not a production support claim or permission to register or
     ship the adapter.
4. **Preserve the decision contract.** Define validation, tokenizer and tensor
   shapes, batching, option limits, output interpretation, confidence and
   calibration semantics, cancellation, error behavior, and resource
   ownership. Derive these from the model artifact and manifest. Keep
   preprocessing and answer mapping testable without requiring accelerator
   hardware.
5. **Keep optional native runtimes isolated.** Put vendor dependencies and
   runtime registration in an optional provider package/project. Inspect
   transitive NuGet assets, native DLL/SO assets, runtime identifiers,
   architecture, licensing, and target-framework requirements. Do not make
   CPU-only or unrelated provider consumers restore or load GPU vendor
   binaries. Keep model weights outside runtime packages unless explicitly
   requested and licensed.
6. **Implement provider behavior deliberately.** Select only discovered,
   eligible devices. Preserve `RuntimeDefault`, preferred-accelerator fallback,
   and required-accelerator failure semantics. Apply options, memory settings,
   thread constraints, stream handling, and serialization only to the chosen
   provider. Do not assume every accelerator is DirectML or that every provider
   can run every node.
7. **Validate CPU and accelerator paths independently.** Cover typed outputs,
   supported batch/sequence/option boundaries, provider initialization,
   concurrent calls, cancellation, exceptions, and disposal. Hardware tests
   must require the target GPU/NPU provider, profile the graph, and assert
   placement of required operations. Mark tests inconclusive only when the
   requested hardware/provider is genuinely unavailable; never turn CPU
   fallback into a GPU pass.
8. **Validate the consumer package.** Pack the optional provider, inspect its
   nuspec and native assets, then restore/build/test a small consumer on each
   claimed target. Run the repository support-policy and release checks when
   framework, dependency, or release metadata changes. Update package
   documentation with prerequisites, provider/driver requirements, setup,
   diagnostics, and the GitHub issue-reporting path.

## Shared configuration

- Reuse Themis' shared configuration root and actual provider key. Keep
  packer defaults, model contracts, artifact selection, and runtime settings
  separate; configured artifacts must still be declared by the bundle.
- Treat configuration keys and precedence as consumer contracts. Capture
  values at the established provider/session boundary; do not claim hot reload
  unless it is implemented and tested.

## Typed answers and provider-specific extras

- Keep the shared `ChoiceAnswer`, `ScoreAnswer`, and `NoulAnswer` fields limited
  to semantics that are stable across models. Do not add a fixed typed-answer
  property merely because one model emits an auxiliary head.
- Decide whether the model's primary output actually fits one of those answer
  types. Independent probabilities for multiple entities, for example, are
  not a categorical distribution and must not be normalized or relabeled as
  `ChoiceAnswer`. `Extras` supplements a valid primary answer; it does not
  replace a missing task-specific response contract.
- Put model/provider-specific answer metadata in the optional per-answer
  `DecisionAnswer.Extras` JSON value. It can carry arbitrary JSON; namespace
  values whose meaning is model-specific. Keep tensor mapping separate from
  consumer-facing answer metadata.
- Omit `extras` when there is no auxiliary metadata. Treat changes to its JSON
  shape as consumer-contract changes and test serialization.

## Batching contracts

- Distinguish multiple questions for one state from batches of independent
  states; router concurrency does not prove vectorized inference.
- Batch only when the artifact and runtime support the exact shape. Preserve
  ordering, per-item results, usage, cancellation, and error semantics.
- Keep batching capability artifact-scoped and validate each claimed runtime
  or transport independently.

## Vendor and provider guidance

- Treat ONNX execution providers as separate integrations: verify runtime and
  native package compatibility, device selection, session options, graph
  partitioning, and concurrency for each provider.
- Keep optional vendor dependencies out of CPU/base packages. For GPU claims,
  record the environment and model revision, profile the run, and verify that
  required operations executed on the intended provider.
- Use the corresponding Themis provider boundary for GGUF and remote
  transports; do not force them through ONNX-specific policies.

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
- `src\Themis.Inference\Providers\OnnxDecisionInferenceProvider.cs`
- `src\Themis.Inference\Providers\IOnnxExecutionProviderPolicy.cs`
- `src\Themis.Inference\Providers\OnnxInferenceSessionExecutor.cs`
- `src\Themis.Inference\Onnx\RlcdOnnxModelPacker.cs`
- `src\Themis.Inference\Onnx\RlcdOnnxManifestTemplate.cs`
- `src\Themis.Inference\README.md`
- `.ci\support-policy.json`

Verify paths and behavior against the current branch before using these as
implementation facts.

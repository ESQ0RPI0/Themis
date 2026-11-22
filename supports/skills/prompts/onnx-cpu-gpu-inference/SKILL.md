---
name: onnx-cpu-gpu-inference
description: "Diagnose, implement, and validate .NET ONNX inference across CPU and GPU execution providers, including provider-specific configuration and vendor integrations."
user-invocable: true
---

# ONNX CPU/GPU inference

## Purpose

Trace an ONNX inference request end to end, make the smallest evidence-backed
change, and validate CPU and accelerator execution independently. Preserve the
model's input/output, cancellation, ownership, and disposal contracts. Explain
technical terms in plain language; users can describe the symptom or desired
behavior without knowing ONNX, tensor, or execution-provider terminology.

## Input contract

Start from the user's goal, observed behavior, or error message. Inspect the
workspace and available model bundle, manifest, provider registration, tests,
and logs before asking for details. Determine runtime versions, device and
driver, model revision, and request shape from the project or machine where
possible. If no unambiguous model bundle can be found, ask for its local path;
ask for the target device only when it affects the diagnosis or requested
support claim. Do not expect users to provide tensor names, shapes, or provider
options. Keep model files, credentials, and proprietary data local.

Accept an optional `modelCostPreference` input: `low` (default), `balanced`,
or `quality-first`. When recommending inference models, prefer the least
expensive option that meets the validated quality, latency, license, and
support requirements. This is a prompt preference, not a way to change the
active Copilot model.

Example request: “This model works on CPU but fails when I enable my GPU.
Please diagnose it and tell me what actually ran on the GPU.”

## Output contract

For an implementation task, deliver a focused fix, tests for the affected provider path, and directly related documentation. Report the diagnosed cause, CPU and GPU behavior, exact validation, and remaining environment or model limitations. Distinguish observed evidence from hypotheses; do not claim GPU success unless the target provider ran the required model nodes.

## Workflow

1. Trace request validation, tokenization/input construction, session initialization and provider choice, execution, output reading, answer mapping, and disposal. Record actual input/output names, types, ranks, dimensions, batching rules, and output semantics.
2. Establish CPU and target-GPU baselines using the same bundle and request. Confirm provider registration and selection, capture the complete first failure, and compare the actual input shapes. A CPU pass does not establish GPU compatibility.
3. Inspect graph metadata and the first failing operation together with its shape-producing inputs, consumers, initializers, and declared output dimensions. Treat a failure that merely moves to a later node as diagnostic evidence, not as a fix.
4. Test one hypothesis at a time. Check the installed runtime's supported provider options before applying them. Avoid global fallback changes or graph rewrites without graph evidence and regression tests.
5. Separate session lifecycle/provider policy from request construction and output mapping where the existing ownership boundary supports it. Do not introduce abstractions that do not isolate real behavior or ownership.
6. Keep CPU execution correct while changing GPU behavior. Preserve default CPU availability, batching where supported, cancellation checks, answer contracts, and disposal coordination.
7. Validate the exact change with focused unit/packing tests, a CPU smoke test, and provider-specific GPU integration tests. For model-specific adapters, pin the model revision and test representative inputs, preprocessing, and output interpretation; session creation alone is not compatibility evidence. Use an ONNX Runtime profile to prove that target operations ran on the expected provider.

## Batching contract

Treat same-state question batching separately from router batching across
independent states. For an ONNX graph, enable multi-question input only through
an explicit artifact-contract capability after validating the actual graph
with a batch larger than one; dynamic input metadata does not prove internal
shape subgraphs are batch-safe. Preserve answer ordering, token accounting,
cancellation, and typed outputs. Apply a provider-specific batch-size override
only when the artifact contract requires it, and validate batching separately
on CPU and each claimed execution provider.

## Typed answers and model-specific outputs

- Keep shared typed-answer fields model-neutral. Represent an auxiliary output
  that is specific to one model/provider in the optional per-answer
  `DecisionAnswer.Extras` JSON value, not as a new property on every answer
  subtype.
- `Extras` can contain arbitrary JSON. Use a model/provider namespace when the
  metadata's meaning is not universal, and omit it when the graph does not
  provide that output. Test the serialized answer shape as well as the numeric
  mapping.
- Keep ONNX tensor names, ranks, and shapes in the artifact contract; answer
  `extras` is consumer-facing metadata and does not replace that tensor
  mapping. Treat moving a field into `extras` as a consumer JSON-shape change.
- Check that the model's primary output semantics fit the request/response
  contract before adapting tensors. Independent per-entity probabilities,
  multi-label scores, rankings, or structured spans are not categorical
  `ChoiceAnswer` probabilities. `Extras` can supplement a valid typed answer,
  but cannot stand in for a missing task-specific response type.
- For a one-model proof of concept with a different preprocessing or output
  contract, keep the adapter and helper services in tests. Use pinned model
  artifacts and assert the behavior the adapter is meant to prove. Do not
  package or register it as production support based only on a CPU pass; GPU
  support requires independent provider-specific evidence.

## Themis implementation reference

The paths and behavior below describe the current Themis implementation. Use them to locate relevant code in Themis; for other repositories, discover the equivalent contracts and verify every detail before applying it.

- `Themis.Inference\Providers\OnnxDecisionInferenceProvider.cs` owns the validated artifact bundle, loads the tokenizer selected by the manifest contract, dispatches RLCD, Transformers sequence-classification, and typed-head contracts, maps outputs, and coordinates active inference with disposal.
- `Themis.Inference\Providers\OnnxInferenceSessionExecutor.cs` lazily creates the ONNX session, selects eligible execution-provider devices from runtime preferences, applies registered policies, runs the session, and owns `RunOptions` and synchronization gates.
- `Themis.Inference\Providers\IOnnxExecutionProviderPolicy.cs` is the provider-specific extension point for selection priority, provider options, session settings, worker-thread execution, and serialized runs. `AddThemisOnnxExecutionProviderPolicy<TPolicy>()` registers policies consumed by Themis' local and remote ONNX providers.
- Current contract-specific input paths are distinct: Transformers sequence classification uses BPE token IDs, attention masks, optional token-type IDs, and one logits output; typed-head ONNX uses named tensor inputs and maps choice, score, and noul logits; RLCD uses its RLCD tokenizer, token/attention tensors, marker positions/masks, question-type IDs, and decision logits. Re-read each contract before reusing its tensor layout.

## Themis ONNX artifact and packer settings

- For the default ONNX inference provider, manifest artifact paths are the
  source of truth. The current unkeyed provider key is `onnx`; configured
  `tokenizerFile` or `onnxModelFile` overrides must identify files declared in
  the bundle manifest. Do not bypass manifest integrity checks to make an
  override work.
- The RLCD ONNX packer can merge an optional `ManifestTemplateFile` from the
  model source, with `RlcdOnnxPackerOptions.DefaultManifestTemplateFile` as the
  configured default. A request value overrides that default. The template is
  a partial, allowlisted override for model ID, architecture, existing RLCD
  tensor names, and calibration; it cannot change contract type, graph-derived
  shapes, artifact integrity, tokenization, or input preprocessing. The
  configured tensor names must exist in the graph and retain the expected
  semantics.
- Keep output values' meanings as well as their names straight. For example,
  do not route an already-normalized probability tensor through logic that
  expects logits. If an optional action head is not needed and has incompatible
  output semantics, the current RLCD contract can map its action output to the
  decision output to omit action extras. Otherwise, add and test an explicit
  output-semantics mapping rather than disguising probabilities as logits.
- When validating a new Hugging Face RLCD export, pin its revision and compare
  it with the known integration bundle on the same typed request. Assert each
  response's answer kinds and valid probability distributions; record both
  predictions for inspection without asserting identical values across
  different model weights.
- If another compatible task needs a different input layout, add a
  contract-specific builder and output mapper selected by an explicit artifact
  contract. Reuse session execution, keep preprocessing out of execution-
  provider policies, and do not mistake arbitrary tensor names for an adapter.

## Extending ONNX execution providers

- Treat ONNX Runtime execution providers as separate integrations. Windows ML/DirectML, NVIDIA CUDA or TensorRT, Qualcomm QNN, and other providers can differ in native package assets, registration APIs, runtime options, graph partitioning, device selection, and run concurrency. Mention these as candidates only; do not imply they ship with Themis unless the repository has a tested package for them.
- For Themis ONNX contracts, keep model/tokenizer/tensor and typed-answer behavior in the inference contract. A provider package should register its runtime initializer and implement `IOnnxExecutionProviderPolicy`; do not add vendor checks to input construction or answer mapping.
- Give each optional provider package ownership of its native dependencies, supported OS/architecture/RIDs, provider options, session configuration, selection priority, and concurrency rules. Avoid adding CUDA/QNN/TensorRT libraries to the CPU/base package.
- Check the provider's current ONNX Runtime compatibility and installation docs. Compare the managed/native runtime versions actually selected in the consumer output, and inspect packed nuspec runtime/native asset exclusions or inclusions.
- When several accelerators are registered, verify which device the selection policy chooses. Provider priorities must be explicit and deterministic; preserve `RuntimeDefault`, `PreferAccelerator`, `RequireAccelerator`, and `RequireGpu` semantics.
- Test the shared model contract on CPU and each claimed provider separately. Profile required graph nodes, assert their actual `provider` assignment, and retain legitimate CPU partitioning for unsupported nodes. Do not claim CUDA, TensorRT, QNN, or any other vendor works from API shape or compilation alone.
- For a non-ONNX runtime, use a custom `IDecisionInferenceProvider` rather than the ONNX execution-provider policy. Keep vendor-native runtimes behind optional packages and preserve the same typed decision contract.

## CPU and GPU test design

- Keep CPU correctness tests independent of accelerator availability. Validate
  input construction, answer semantics, supported batching, cancellation,
  failure behavior, and disposal.
- GPU tests must require the intended provider, profile execution, and assert
  placement for the operations under investigation. A missing provider is
  inconclusive, never a pass via CPU fallback.
- Test the same pinned model contract on CPU and each claimed accelerator.
  Keep timing diagnostic unless benchmarks run in a controlled environment.
- Scope and clean up model copies, profiles, and other test artifacts.

## Rules

- Derive provider settings, tensor shapes, and graph rewrites from the current model, manifest, and runtime documentation. Do not copy model names, tensor names, dimensions, sequence limits, or fixes from this reference into unrelated models.
- Do not disable CPU execution-provider fallback globally unless the entire graph is proven to support GPU execution. Assert GPU placement for the required operations instead.
- Do not conceal a GPU error with CPU fallback, skip it as a pass, or make an accelerator-required test succeed on CPU.
- Preserve unrelated bundle data and user cache files during probing. Test transformations against isolated copies and verify hashes/manifest metadata when artifacts change.
- Keep performance instrumentation out of ordinary CPU correctness tests. Prefer one CPU smoke path and provider-specific GPU performance coverage.
- Follow the target repository's coding and test conventions, and update this skill when verified provider behavior changes.

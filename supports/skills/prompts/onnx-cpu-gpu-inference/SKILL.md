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
7. Validate the exact change with focused unit/packing tests, a CPU smoke test, and provider-specific GPU integration tests. Use an ONNX Runtime profile to prove that target operations ran on the expected provider.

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

## Themis implementation reference

The paths and behavior below describe the current Themis implementation. Use them to locate relevant code in Themis; for other repositories, discover the equivalent contracts and verify every detail before applying it.

- `Themis.Inference\Providers\OnnxDecisionInferenceProvider.cs` owns the validated artifact bundle, loads the tokenizer selected by the manifest contract, dispatches RLCD, Transformers sequence-classification, and typed-head contracts, maps outputs, and coordinates active inference with disposal.
- `Themis.Inference\Providers\OnnxInferenceSessionExecutor.cs` lazily creates the ONNX session, selects eligible execution-provider devices from runtime preferences, applies registered policies, runs the session, and owns `RunOptions` and synchronization gates.
- `Themis.Inference\Providers\IOnnxExecutionProviderPolicy.cs` is the provider-specific extension point for selection priority, provider options, session settings, worker-thread execution, and serialized runs. `AddThemisOnnxExecutionProviderPolicy<TPolicy>()` registers policies consumed by Themis' local and remote ONNX providers.
- `Themis.Inference\Providers\OnnxInferenceRuntimeInitializer.cs` leaves the standard ONNX Runtime setup in place. `Themis.Inference.WinML\WinMlInferenceRuntimeInitializer.cs` registers certified Windows ML execution providers. `AddThemisWinML()` defaults to requiring an accelerator.
- `InferenceRuntimeConfiguration` is runtime-neutral. `RuntimeDefault` leaves provider selection to ONNX Runtime. `PreferAccelerator` considers GPU/NPU devices and permits the default runtime when none is found. `RequireAccelerator` requires GPU/NPU; `RequireGpu` requires a GPU. DirectML has a built-in selection priority; another provider package can register a policy with a higher or lower priority. Confirm the repository's current enum and selection code before repeating these semantics.
- The session executor applies `ProfileFilePrefix` by enabling ONNX Runtime profiling on session options. For an explicit device preference, it enumerates ONNX Runtime execution-provider devices and appends the selected device. A missing device falls back only for `PreferAccelerator`; required accelerator/GPU preferences fail explicitly.
- `DirectMlOnnxExecutionProviderPolicy` applies basic graph optimization, sequential execution, disabled memory patterns, supplied free-dimension overrides, and serialized worker-thread execution. RLCD passes a `batch_size = 1` override only when its artifact has not declared validated question batching; do not apply it to another contract without model evidence. Other providers use their registered policy or generic session defaults.
- CPU `RunAndCollectAsync` invokes synchronous `session.Run` directly. Preallocated-`OrtValue` execution runs synchronous `session.Run` through a worker task. Provider policies can request worker-thread or serialized execution. Cancellation can stop setup or waiting/scheduling, but cannot interrupt a synchronous ONNX call already in progress.
- The provider's active-inference tracking ensures disposal waits for running calls before disposing the session, run options, and owned bundle. Preserve ownership and provider lifecycle if extracting or changing runtime components.
- The pinned RLCD ONNX graph defaults to per-question inference because its internal shapes assume batch size one. This is a model-specific safeguard, not a general ONNX batching rule; other RLCD artifacts may opt into batching through the generic contract only after graph validation.
- Current contract-specific input paths are distinct: Transformers sequence classification uses BPE token IDs, attention masks, optional token-type IDs, and one logits output; typed-head ONNX uses named tensor inputs and maps choice, score, and noul logits; RLCD uses its RLCD tokenizer, token/attention tensors, marker positions/masks, question-type IDs, and decision logits. Re-read each contract before reusing its tensor layout.

## Themis ONNX artifact and packer settings

- For the default ONNX inference provider, manifest artifact paths are the
  source of truth. The current unkeyed provider key is `onnx`; configured
  `tokenizerFile` or `onnxModelFile` overrides must identify files declared in
  the bundle manifest. Do not bypass manifest integrity checks to make an
  override work.
- Keep inference-provider path settings separate from packer defaults. The
  RLCD ONNX packer uses `RlcdOnnxPackerOptions`, registered with
  `AddThemisOnnxModelPackers` and bindable from an application configuration
  section. Per-operation `ModelPackRequest` values override configured string
  and numeric defaults; request filters replace the configured filter in the
  same category, and graph external-data references take precedence over
  configured external-data file lists.
- Sequence length and option width describe the packed model contract. If a
  packer option supplies a default, persist the resolved value in the manifest
  and validate it against the model graph. Do not treat the pinned Laya values
  as universal model requirements.
- These packer options are captured when the singleton packer is resolved;
  they do not hot-reload an existing packer. Verify snapshot behavior and
  document the selected precedence when adding or changing settings.

## Extending ONNX execution providers

- Treat ONNX Runtime execution providers as separate integrations. Windows ML/DirectML, NVIDIA CUDA or TensorRT, Qualcomm QNN, and other providers can differ in native package assets, registration APIs, runtime options, graph partitioning, device selection, and run concurrency. Mention these as candidates only; do not imply they ship with Themis unless the repository has a tested package for them.
- For Themis ONNX contracts, keep model/tokenizer/tensor and typed-answer behavior in the inference contract. A provider package should register its runtime initializer and implement `IOnnxExecutionProviderPolicy`; do not add vendor checks to input construction or answer mapping.
- Give each optional provider package ownership of its native dependencies, supported OS/architecture/RIDs, provider options, session configuration, selection priority, and concurrency rules. Avoid adding CUDA/QNN/TensorRT libraries to the CPU/base package.
- Check the provider's current ONNX Runtime compatibility and installation docs. Compare the managed/native runtime versions actually selected in the consumer output, and inspect packed nuspec runtime/native asset exclusions or inclusions.
- When several accelerators are registered, verify which device the selection policy chooses. Provider priorities must be explicit and deterministic; preserve `RuntimeDefault`, `PreferAccelerator`, `RequireAccelerator`, and `RequireGpu` semantics.
- Test the shared model contract on CPU and each claimed provider separately. Profile required graph nodes, assert their actual `provider` assignment, and retain legitimate CPU partitioning for unsupported nodes. Do not claim CUDA, TensorRT, QNN, or any other vendor works from API shape or compilation alone.
- For a non-ONNX runtime, use a custom `IDecisionInferenceProvider` rather than the ONNX execution-provider policy. Keep vendor-native runtimes behind optional packages and preserve the same typed decision contract.

## Current RLCD math and model-bound defaults

The following facts are verified against the current Themis sources and pinned
test bundles. They describe these specific contracts, not arbitrary models:

- CPU and GPU integration coverage uses the full-precision ONNX bundle from
  `Mattepiu/laya-onnx` revision
  `a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44`; the packer pins
  `fr0stbit3/laya-gguf` revision
  `ce2afdc0a8766af56a29a22dcf4a781e1f5c7d3c` when its revision is left at
  `main`. Confirm the current source and manifest before relying on either
  revision. The test bundle patches the full-precision graph for batch-one
  assumptions; do not infer that the separate INT8 bundle receives that
  graph patch.
- The ONNX input builder budgets 192 tokens across prompt and options; it caps
  option text at 48 tokens, reserves at least 16 prompt-budget tokens when
  trimming options, retains at least four tokens per option including its
  marker, keeps at least eight prompt tokens, and reserves one separator
  before state text. The tokenizer and manifest provide sequence length,
  padding ID, and model paths. Question-type IDs are choice `0`, score `1`,
  noul `2`; attended-token mask values are `1`. Tensor shapes are
  `[questionCount, sequenceLength]` for token IDs and attention, and
  `[questionCount, maxOptions]` for marker positions and masks.
- The GGUF head derives hidden size and layer count from the packed model
  configuration, uses head width `64`, three question-type embedding rows,
  three concatenated Q/K/V projections, and a four-times-hidden feed-forward
  layer. At hidden size `1024`, that gives 16 attention heads. Attention uses
  `dot(Q, K) / sqrt(headWidth)` and stable softmax after subtracting the
  maximum score. Layer normalization uses population variance and
  `(x - mean) / sqrt(variance + 1e-5) * scale + bias`.
- The GGUF head's GELU is `0.5*x*(1+erf(x/sqrt(2)))`, with an Abramowitz-Stegun
  erf approximation using `sqrt(2)=1.41421356237`, `P=0.3275911`,
  `A1=0.254829592`, `A2=-0.284496736`, `A3=1.421413741`,
  `A4=-1.453152027`, and `A5=1.061405429`. Keep those coefficients tied to
  this implementation rather than treating them as universal GELU constants.
- Typed answer mapping stabilizes softmax by subtracting the maximum logit.
  RLCD temperature calibration prefers a positive per-type/option-count
  value, then a positive per-type value, then `1`. Choice selects the highest
  probability; score returns the selected ordinal and the
  probability-weighted expected ordinal. Scalar noul logits use the logistic
  sigmoid; RLCD's false/true pair uses softmax.
- The Laya ONNX act/escalate head is model-specific metadata, not a universal
  RLCD answer type or the confidence in a choice/score/noul answer. Themis
  exposes the act class's softmax probability as
  `extras.laya.actionProbability` on each answer when that output is present.
  The application decides whether and how to use that signal; inference does
  not itself execute or escalate an action. Preserve the model's output
  mapping in its artifact contract while keeping this value in answer extras.
- Router names such as `english`, `multilingual`, and `themis` are
  aliases, not claims that a bundle supports those model families. A local
  `OnnxDecisionInferenceProvider` rejects a requested model ID that differs
  from the bundle manifest's `modelId`. The bundle's declared contract,
  tokenizer, shapes, and outputs determine compatibility; custom model
  selection must preserve that binding.
- The CPU integration test checks choice, score, noul, and disposal behavior.
  WinML/DirectML integration requires an available GPU provider, profiles
  execution, checks GPU placement for `LayerNormalization`, and records one
  first inference plus 20 warm samples (mean and P95). A missing provider is
  inconclusive, not a pass. Historical machine results are not proof for a
  new device or runtime.
- These commands are starting points, not proof of a current pass. Results
  recorded on 2026-10-05 are historical. Re-run on the current checkout and
  target hardware; the CPU test class currently lives in
  `tests\Themis.Tests\Inference\LayaOnnxIntegrationTests.cs`.
  ```powershell
  dotnet test .\tests\Themis.Tests\Themis.Tests.csproj --artifacts-path .\.artifacts\cpu --filter "FullyQualifiedName~ModelPackingTests|FullyQualifiedName~RlcdOnnxIntegrationTests"
  dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj --artifacts-path .\.artifacts\gpu --filter "TestCategory=WinMLIntegration|TestCategory=DirectMLIntegration"
  ```
  Use isolated artifacts paths; GPU validation requires the target hardware and
  driver.

## CPU and GPU test design

- `tests\Themis.Tests\Inference\LayaOnnxIntegrationTests.cs` contains
  `RlcdOnnxIntegrationTests`, the CPU ONNX smoke path. It checks typed answers
  and verifies that provider disposal waits for an active run; ordinary unit
  tests remain CPU-capable.
- `Themis.Tests.WinML\Integration\WinMlGpuIntegrationTests.cs` registers certified Windows ML providers and has separate Windows ML and DirectML profile/integration cases. `Themis.BenchmarkTests.WinML\EmailStateOnnxGpuPerformanceTests.cs` runs the randomized choice-order benchmark through a `RequireGpu` runtime.
- Mark a missing required provider inconclusive. Never let a CPU fallback satisfy a GPU-required test.
- The current RLCD GPU tests require at least one model node on the selected GPU provider and check that every profiled `LayerNormalization` node ran on a GPU provider. `LayerNormalization` is a model-specific assertion; target the actual operation under investigation in other models.
- Treat first-run and repeated warm-run timings as diagnostics. The current provider-profile tests report a first-call duration and 20 warm samples. The dedicated GPU performance tests use 10 warmups and separate 100- and 1,000-request randomized choice-order cases, also reporting latency and process/managed-memory diagnostics. These counts are examples, not universal defaults. Do not use fixed machine-dependent latency limits without a controlled benchmark environment.
- Check answer type/cardinality on both CPU smoke and GPU inference. Keep GPU test output/profile artifacts scoped and clean them up after the test.

## Rules

- Derive provider settings, tensor shapes, and graph rewrites from the current model, manifest, and runtime documentation. Do not copy model names, tensor names, dimensions, sequence limits, or fixes from this reference into unrelated models.
- Do not disable CPU execution-provider fallback globally unless the entire graph is proven to support GPU execution. Assert GPU placement for the required operations instead.
- Do not conceal a GPU error with CPU fallback, skip it as a pass, or make an accelerator-required test succeed on CPU.
- Preserve unrelated bundle data and user cache files during probing. Test transformations against isolated copies and verify hashes/manifest metadata when artifacts change.
- Keep performance instrumentation out of ordinary CPU correctness tests. Prefer one CPU smoke path and provider-specific GPU performance coverage.
- Follow the target repository's coding and test conventions, and update this skill when verified provider behavior changes.

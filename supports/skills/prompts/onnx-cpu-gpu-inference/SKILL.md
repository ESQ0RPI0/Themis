---
name: onnx-cpu-gpu-inference
description: "Diagnose, implement, and validate .NET ONNX inference across CPU and GPU execution providers, including Windows ML and DirectML."
---

# ONNX CPU/GPU inference

## Purpose

Trace an ONNX inference request end to end, make the smallest evidence-backed change, and validate CPU and accelerator execution independently. Preserve the model's tensor, output, cancellation, ownership, and disposal contracts.

## Input contract

Use the actual model bundle and manifest, request builder, provider/session implementation, runtime package versions, provider registration, tests, and logs. Record the target OS, GPU/device, driver, ONNX Runtime package, model revision, and request shape when they are available. Keep model files, credentials, and proprietary data local.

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

## Rldc implementation reference

The paths and behavior below describe the current Rldc implementation. Use them to locate relevant code in Rldc; for other repositories, discover the equivalent contracts and verify every detail before applying it.

- `Rldc.Inference\Providers\OnnxDecisionInferenceProvider.cs` owns the validated artifact bundle, loads the tokenizer selected by the manifest contract, dispatches Laya, Transformers sequence-classification, and typed-head contracts, maps outputs, and coordinates active inference with disposal.
- `Rldc.Inference\Providers\OnnxInferenceSessionExecutor.cs` lazily creates the ONNX session, selects eligible execution providers from runtime preferences, runs the session, and owns `RunOptions` and synchronization gates.
- `Rldc.Inference\Providers\OnnxInferenceRuntimeInitializer.cs` leaves the standard ONNX Runtime setup in place. `Rldc.Inference.WinML\WinMlInferenceRuntimeInitializer.cs` registers certified Windows ML execution providers. `AddRldcWinML()` defaults to requiring an accelerator.
- `InferenceRuntimeConfiguration` is runtime-neutral. `RuntimeDefault` leaves provider selection to ONNX Runtime. `PreferAccelerator` considers GPU/NPU devices and permits the default runtime when none is found. `RequireAccelerator` requires GPU/NPU; `RequireGpu` requires a GPU. When explicitly selecting a device, Rldc prefers DirectML among eligible devices. Confirm the repository's current enum and selection code before repeating these semantics.
- The session executor applies `ProfileFilePrefix` by enabling ONNX Runtime profiling on session options. For an explicit device preference, it enumerates ONNX Runtime execution-provider devices and appends the selected device. A missing device falls back only for `PreferAccelerator`; required accelerator/GPU preferences fail explicitly.
- DirectML-only session options in the current executor are basic graph optimization, sequential execution, disabled memory patterns, and any supplied free-dimension overrides. Laya passes a `batch_size = 1` override; do not apply it to another contract without model evidence.
- CPU `RunAndCollectAsync` invokes synchronous `session.Run` directly. CPU preallocated-`OrtValue` execution runs synchronous `session.Run` through a worker task. DirectML execution uses synchronous runs on worker tasks serialized by a semaphore. Cancellation can stop setup or waiting/scheduling, but cannot interrupt a synchronous ONNX call already in progress.
- The provider's active-inference tracking ensures disposal waits for running calls before disposing the session, run options, and owned bundle. Preserve ownership and provider lifecycle if extracting or changing runtime components.
- Laya inference processes multiple questions one at a time because the current exported graph has batch-one internal assumptions. That is a model-specific workaround, not a general ONNX batching rule.
- Current contract-specific input paths are distinct: Transformers sequence classification uses BPE token IDs, attention masks, optional token-type IDs, and one logits output; typed-head ONNX uses named tensor inputs and maps choice, score, and noul logits; Laya uses its Laya tokenizer, token/attention tensors, marker positions/masks, question-type IDs, and decision logits. Re-read each contract before reusing its tensor layout.

## CPU and GPU test design

- `Rldc.Tests\Inference\LayaOnnxIntegrationTests.cs` is the single CPU ONNX smoke path. It checks all three typed-answer kinds and verifies that provider disposal waits for an active run; ordinary unit tests remain CPU-capable.
- `Rldc.Tests.WinML\Integration\WinMlGpuIntegrationTests.cs` registers certified Windows ML providers and has separate Windows ML and DirectML profile/integration cases. `Rldc.Tests.WinML\Integration\EmailStateOnnxGpuPerformanceTests.cs` runs the randomized choice-order benchmark through a `RequireGpu` runtime.
- Mark a missing required provider inconclusive. Never let a CPU fallback satisfy a GPU-required test.
- The current Laya GPU tests require at least one model node on the selected GPU provider and check that every profiled `LayerNormalization` node ran on a GPU provider. `LayerNormalization` is a model-specific assertion; target the actual operation under investigation in other models.
- Treat first-run and repeated warm-run timings as diagnostics. The current provider-profile tests report a first-call duration and 20 warm samples. The dedicated GPU performance tests use 10 warmups and separate 100- and 1,000-request randomized choice-order cases, also reporting latency and process/managed-memory diagnostics. These counts are examples, not universal defaults. Do not use fixed machine-dependent latency limits without a controlled benchmark environment.
- Check answer type/cardinality on both CPU smoke and GPU inference. Keep GPU test output/profile artifacts scoped and clean them up after the test.

## Rules

- Derive provider settings, tensor shapes, and graph rewrites from the current model, manifest, and runtime documentation. Do not copy model names, tensor names, dimensions, sequence limits, or fixes from this reference into unrelated models.
- Do not disable CPU execution-provider fallback globally unless the entire graph is proven to support GPU execution. Assert GPU placement for the required operations instead.
- Do not conceal a GPU error with CPU fallback, skip it as a pass, or make an accelerator-required test succeed on CPU.
- Preserve unrelated bundle data and user cache files during probing. Test transformations against isolated copies and verify hashes/manifest metadata when artifacts change.
- Keep performance instrumentation out of ordinary CPU correctness tests. Prefer one CPU smoke path and provider-specific GPU performance coverage.
- Follow the target repository's coding and test conventions, and update this skill when verified provider behavior changes.

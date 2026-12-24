# Testing

From the repository root, run the model-independent test suite. This stores
generated build files under the ignored `artifacts` directory:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory!=ModelIntegration&TestCategory!=OllamaIntegration&TestCategory!=RlcdGgufIntegration&TestCategory!=OpenVINOIntegration&TestCategory!=MIGraphXIntegration"
```

When reproducing a package problem, record which applicable command or
hardware integration ran and include the result with the
[support-report checklist](support-reporting.md). Missing hardware makes a
hardware test inconclusive; it is not passing evidence.

To collect local line and branch coverage in Cobertura format, install the
test project's restored dependencies and add the VSTest collector options:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --results-directory .\coverage-results `
  --collect:"XPlat Code Coverage" `
  --filter "TestCategory!=ModelIntegration&TestCategory!=OllamaIntegration&TestCategory!=RlcdGgufIntegration&TestCategory!=OpenVINOIntegration&TestCategory!=MIGraphXIntegration"
```

CI uploads coverage reports to Codecov. The public README badge reports
measured coverage, not a fixed target; generated synthetic scenarios and
excluded integration categories do not establish production-model quality.
The Codecov configuration excludes generated build output and test-support
sources so the measured percentage reflects code exercised by the tests rather
than the test harness itself.
The repository must be enabled in Codecov, with `CODECOV_TOKEN` configured or
public tokenless uploads allowed by the Codecov account. Upload errors are
visible in the CI log but do not fail the test workflow.

Before a model-dependent evaluation, run the offline dataset preflight:

```powershell
themis-verdict evaluate preflight --dataset .\examples\Themis.ModelTools\evaluation.synthetic.jsonl
```

It validates JSONL cases and reports privacy-safe aggregate counts without
loading a model. Its result checks dataset shape and balance, not model quality.

`Themis.TestSupport.DecisionProviderConformance` provides offline reusable
assertions for provider answer correspondence and kinds, probability ranges
and sums, usage/routing metadata, cancellation, and exception preservation.
Provider authors can invoke `InferAndValidateAsync` with synthetic requests;
the helper does not require network access, model files, or accelerator
hardware.

Run model integrations separately when network access and the model storage
space are available. They download pinned full-precision and INT8 bundles on
first use:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=ModelIntegration"
```

The ONNX integrations cache under `THEMIS_MODEL_PATH` when it is set, or under
`%LOCALAPPDATA%\Themis\test-models` otherwise. The full-precision default bundle
is large. The INT8 test uses a separate smaller bundle and is not described as
FP8 because no compatible public FP8 RLCD export was available when these
tests were added.

The RLCD model-comparison integration also downloads the pinned
`receptron/laya-onnx` export (about 1.7 GB) and packs it with a manifest
template. This model exposes `act_probs` as probabilities, so the template
deliberately omits that auxiliary head instead of treating it as logits. The
test runs the same choice/score/noul request against this bundle and the
existing `Mattepiu/laya-onnx` baseline, validates both typed responses, and
prints both answer sets for comparison. Different checkpoints are not expected
to produce identical predictions. Run just this test when network access and
the additional cache space are available:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "FullyQualifiedName~InferAsync_WhenHuggingFaceModelUsesManifestTemplate_ComparesTypedOutputsWithBaseline"
```

The typed-contract-defaults integration compares the default
[`Mattepiu/laya-onnx`](https://huggingface.co/Mattepiu/laya-onnx) bundle with
the fp16
[`onnx-community/laya-ONNX`](https://huggingface.co/onnx-community/laya-ONNX)
export. The latter uses a non-default model path and gets tensor names from
`ConfigureThemisRlcdOnnxContractDefaults`; its contract declares `act_logits`,
while the baseline graph exposes `linear_123`. A small manifest template
provides only the community model label and calibration values. Both inference
results must pass typed-answer checks; matching probabilities are not
expected. Its external weights are about 0.85 GB; the helper retains both
source files and flattened bundle artifacts, so allow about 1.7 GB of
additional cache space. Run this comparison when network access, CPU resources,
and cache space are available. This covers Themis packing and inference, not
RLCD training; see the [RLCD paper](https://arxiv.org/abs/2609.29429) for the
training method:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "FullyQualifiedName~InferAsync_WhenTwoHuggingFaceLayaExportsUseTypedContractDefaults_ReturnsTypedAnswers"
```

The candidate CPU integrations also exercise the pinned English export from
[`gueyenono/laya-onnx`](https://huggingface.co/gueyenono/laya-onnx) and one
three-option routing case from
[`vrajnotviraj/laya-intent-router-400m-onnx`](https://huggingface.co/vrajnotviraj/laya-intent-router-400m-onnx).
They verify packing and inference for those specific revisions; the router
case does not validate its larger-menu shortlist or abstention threshold.
The two bundles need about 2.3 GB of additional model storage. Run these
checks when network access and model storage are available:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "FullyQualifiedName~RlcdCandidateScreeningTests"
```

The candidate test class also packs the pinned `ti3x-m/laya-onnx` export. Its
graph uses a different producer for a tensor name that appears in Themis'
known DirectML shape rewrite, so the packer now leaves that unrelated graph
unchanged. The test maps the auxiliary output to `logits` to avoid treating
`act_probs` as logits, then verifies a typed CPU inference.

The Von and Vela integrations deliberately use test-only keyed providers in
`tests\Themis.Tests\Inference\Providers`. They demonstrate that model-specific
input builders can run real ONNX exports without expanding Themis' production
provider or answer contracts. Von exercises its option-marker tensors and
calibration; Vela exercises the `render31` option-marker inputs and typed
choice/noul answers. The Von test cache is about 1.6 GB and the Vela quantized
model is about 0.2 GB. Both download pinned files on first use. These checks are
CPU-only; they do not establish GPU compatibility.

Run the ti3x, Von, and Vela checks together with the other candidate tests:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "FullyQualifiedName~RlcdCandidateScreeningTests|FullyQualifiedName~VelaOnnxDecisionInferenceProviderTests|FullyQualifiedName~VonOnnxDecisionInferenceProviderTests"
```

SpellSpeak Audience is not adapted to `DecisionAnswer`: its per-person scores
and independent `unclear`/`to_group` signals are not a mutually exclusive
choice distribution. A usable provider needs a model-specific request schema
and a serializable answer type; mapping it to `ChoiceAnswer` would lose
semantics. `DecisionRequest` can carry the input data in state, criteria, or
extras, but the current answer contract is the blocker.

The existing CPU/GPU fixture integrations share one artifact bundle and ONNX
provider for the test process. The fixture initializes them on first setup,
serializes inference calls, and disposes the provider at assembly cleanup.
The model-comparison tests use separate providers sequentially so only one
large model session is active at a time. This limits peak test memory without
changing individual inference results.
The randomized-choice benchmark reports shared-provider startup, warmup,
sampled managed/process memory, and latency distribution summaries; memory is
diagnostic output, not a fixed pass/fail threshold. To run one benchmark row:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "Name~100 iterations"
```

The Windows ML tests have a single Windows target framework. Select GPU tests
by category; no environment-variable switch is required. The WinML test
confirms model execution on an available GPU provider, and the DirectML test
specifically checks DirectML when it is registered. Tests are inconclusive
when their required provider is unavailable:

```powershell
dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=WinMLIntegration"

dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=DirectMLIntegration"

dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=QNNIntegration"
```

The QNN integration test requires a registered QNN NPU, runs the pinned typed
decision model, and checks the ONNX Runtime profile for QNN-assigned nodes. It
is inconclusive when the Windows ML catalog or compatible NPU is unavailable;
it does not turn a missing provider into a passing inference test.

The CPU RLCD integration test and this Windows ML test use the same pinned
bundle and typed request. The GPU test confirms GPU execution and verifies
that `LayerNormalization` nodes ran on a GPU provider. This prevents CPU
fallback from masking DirectML failures. Compare their outputs without
machine-specific timing thresholds. GPU performance measurement is kept in
the benchmark tests solution. The RLCD ONNX packer corrects the pinned export's stale
dynamic reshape metadata using the bundle's sequence length and a batch size of
one; cached integration bundles receive the same correction. Windows ML
may install a provider during initialization; DirectML is preferred when
exposed by the system, which is the relevant GPU path for Radeon RX 6000-series
hardware.
DirectML inference calls are serialized and use synchronous ONNX Runtime runs
on background workers instead of `RunAsync`, which can hang with this provider.

The optional OpenVINO integration test registers the plugin, requires an
OpenVINO GPU or NPU, runs the pinned RLCD decision model, and checks the ONNX
profiling trace for OpenVINO-assigned nodes. It is inconclusive when the
OpenVINO GPU/NPU is unavailable; registration, inference, or device-execution
failures remain test failures when a device is present:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=OpenVINOIntegration"
```

The optional MIGraphX integration test requires Linux and an ONNX Runtime
compatible MIGraphX plugin library. Set `THEMIS_MIGRAPHX_EP_LIBRARY` to its
absolute path before running the test. The test requires a MIGraphX GPU,
checks typed answers, and verifies MIGraphX-assigned nodes in the ONNX Runtime
profile; it is inconclusive when the plugin or GPU is unavailable:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=MIGraphXIntegration"
```

The optional WebGPU integration test targets Linux x64 with a system Vulkan
loader. It requires a WebGPU GPU, checks typed answers, and verifies
WebGPU-assigned nodes in the ONNX Runtime profile; it is inconclusive when the
Vulkan loader or WebGPU GPU is unavailable:

```powershell
dotnet test .\tests\Themis.Tests.WebGpu\Themis.Tests.WebGpu.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=WebGpuIntegration"
```

Run the optional Ollama System One integration by itself with a local server
running. It uses `laya:latest` by default and verifies that the model returns a
typed decision; set `THEMIS_OLLAMA_SYSTEM_ONE_MODEL` to use another local
model. If Ollama or the selected model is unavailable, the test is
inconclusive. A model that is installed but not compatible with System One
fails the test. The integration category also verifies a 50-question,
single-request batch.

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=OllamaSystemOneIntegration"
```

Run the optional Ollama System One performance test separately. It performs
one warm-up and 50 sequential measured inferences, reporting latency
percentiles and throughput without imposing a hardware-dependent threshold:

```powershell
$env:THEMIS_OLLAMA_SYSTEM_ONE_MODEL = "laya:latest"
dotnet test .\benchmarks\Themis.BenchmarkTests\Themis.BenchmarkTests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=OllamaSystemOnePerformance" `
  --logger "console;verbosity=detailed"
```

The benchmark tests are grouped in `benchmarks\Themis.Benchmarks.slnx`.
The Windows GPU benchmark project is opt-in and requires compatible Windows ML
GPU hardware and the pinned model bundle:

```powershell
dotnet test .\benchmarks\Themis.BenchmarkTests.WinML\Themis.BenchmarkTests.WinML.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=GpuPerformance" `
  --logger "console;verbosity=detailed"
```

The optional RLCD GGUF integration uses a pre-packed bundle and a compatible
external llama.cpp embeddings server. Set `THEMIS_RLCD_GGUF_MODEL_PATH` to the
bundle directory and optionally override the endpoint with
`THEMIS_RLCD_GGUF_ENDPOINT`:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory=RlcdGgufIntegration"
```

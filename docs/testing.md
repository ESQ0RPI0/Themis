# Testing

From the repository root, run the model-independent test suite. This stores
generated build files under the ignored `artifacts` directory:

```powershell
dotnet test .\tests\Themis.Tests\Themis.Tests.csproj `
  --artifacts-path .\artifacts `
  --filter "TestCategory!=ModelIntegration&TestCategory!=OllamaIntegration&TestCategory!=RlcdGgufIntegration&TestCategory!=OpenVINOIntegration&TestCategory!=MIGraphXIntegration"
```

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
`%LOCALAPPDATA%\Rldc\test-models` otherwise. The full-precision default bundle
is large. The INT8 test uses a separate smaller bundle and is not described as
FP8 because no compatible public FP8 RLCD export was available when these
tests were added.

The real-model ONNX integration tests share one artifact bundle and ONNX
provider for the test process. The fixture initializes them on first setup,
serializes inference calls, and disposes the provider at assembly cleanup.
This limits peak test memory without changing individual inference results.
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

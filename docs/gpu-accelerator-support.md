# GPU and accelerator support

Themis does not make every package accelerator-aware. GPU/NPU execution is
an optional inference-runtime capability; common contracts, routing, and CPU
inference remain vendor-neutral. A registered provider or successful
inference call does not establish GPU/NPU support. For each claimed
combination, validate the provider's native assets and prerequisites, run a
representative model, and inspect the runtime profile to confirm that model
nodes executed on the requested device.

## Current Themis integration status

| Platform and provider | Themis status | Evidence and limits |
| --- | --- | --- |
| Windows ML / DirectML | Implemented in `Themis.Inference.WinML`; DirectML has a provider policy and an explicit integration-test category. | Tests require a GPU provider and verify GPU profile placement; the DirectML test requires `DmlExecutionProvider`. The repository documents this path for Radeon RX 6000-series hardware. This is not a blanket certification of AMD, NVIDIA, or Intel devices. |
| Intel OpenVINO | Implemented as the preview `Themis.Inference.OpenVINO` package with Windows x64 and Linux x64 upstream assets; its NuGet versions carry the `-preview` suffix. | Integration tests verify OpenVINO profile placement when a compatible GPU/NPU is present. Intel accelerator hardware has not been validated in this repository; preview publication is not a support claim. |
| NVIDIA CUDA | Implemented as the preview `Themis.Inference.Cuda` package for Linux x64; CUDA provider selection has a dedicated integration-test category and NuGet versions carry the `-preview` suffix. | The package uses ONNX Runtime 1.31.0 Linux GPU assets and selects the CUDA EP. No Linux CUDA hardware combination has been validated by Themis; package restore, session creation, or inference alone is not a support claim. |
| AMD MIGraphX | Implemented as the preview `Themis.Inference.MIGraphX` Linux plugin integration, with registration, GPU selection, and an integration-test category; NuGet versions carry the `-preview` suffix. | The consumer must supply a MIGraphX plugin built against Themis' ONNX Runtime 1.31.0 managed runtime and install matching ROCm/MIGraphX dependencies. No AMD Linux hardware combination has been validated by Themis; provider registration or inference alone is not a support claim. This is separate from Windows ML's MIGraphX distribution and does not imply Windows or GenAI support. Do not substitute the legacy ROCm execution provider, removed from ONNX Runtime in 1.23. |
| NVIDIA TensorRT | Implemented as the experimental preview `Themis.Inference.TensorRT` package for Linux x64; selects classic TensorRT before CUDA fallback and uses the `-preview` suffix. | Uses the ONNX Runtime 1.31.0 Linux GPU package, whose TensorRT provider library links CUDA 13, cuDNN 9, and TensorRT 10 library ABIs. Matching native runtimes must be installed by the host. Engine/timing caches are disabled by default. No TensorRT hardware, model, cache, native deployment, or performance combination has been validated; preview publication is not a support claim. Windows ML's TensorRT RTX provider is separate. |
| Apple Core ML | Implemented as the preview `Themis.Inference.CoreML` prototype for macOS 12+ arm64 with the `-preview` suffix. | The host must supply a matching ONNX Runtime native library built with Core ML support; the package bundles no Apple native assets. The policy prefers Neural Engine (macOS 13+) and otherwise GPU. No Apple-hosted package, model, signing, or hardware-profile validation has been completed, so this is not a support claim. MLX remains a separate runtime and is not an ONNX execution-provider policy. |
| Unity Sentis / ML-Agents | No Themis provider; out of scope for the current .NET application. | Sentis executes inside a Unity application, while ML-Agents is a Unity agent/training toolkit. The referenced Hugging Face filter's two model repositories expose model-card metadata only, with no weights; neither is a general Themis inference runtime. |
| Qualcomm QNN | Implemented as the preview [`Themis.Inference.QNN`](../src/Themis.Inference.QNN/README.md) Windows ML integration with the `-preview` suffix; selects QNN NPU devices. | Requires a compatible Windows 11 24H2+ Snapdragon X Elite/X Plus device and driver. No QNN model/device combination has been hardware-validated by Themis; registration, package restore, and profile presence alone are not a support claim. |
| AMD Vitis AI | No standalone Themis integration. | Vitis AI is an NPU path, not GPU coverage. Windows ML may expose it on compatible devices, but Themis has no Vitis AI-specific selection package or hardware validation. |
| Native ONNX Runtime WebGPU | Implemented as the preview `Themis.Inference.WebGpu` Linux x64 prototype with `-preview` package versions. | Uses `Microsoft.ML.OnnxRuntime.EP.WebGpu` 0.4.0, whose package README declares ONNX Runtime 1.24.4 as the minimum compatible core runtime; Themis uses 1.31.0. Requires the system Vulkan loader. No WebGPU hardware/model combination has been validated, so this is not a support claim. Windows ML WebGPU remains a separate experimental provider. |

When an accelerator path fails, the
[support-report checklist](support-reporting.md) identifies the provider,
runtime, device, driver, and model evidence needed to distinguish a Themis
integration issue from an external native-runtime or hardware condition.

DirectML remains available and broadly targets DirectX 12-capable GPUs, but
ONNX Runtime describes it as being in sustained engineering and points new
Windows execution-provider work toward Windows ML. Windows ML's dynamic
provider catalog requires compatible Windows 11 24H2+ devices and drivers.
Dynamic availability varies by provider and hardware; it is not proof that a
particular model can run on that provider.

## Selecting a registered ONNX Runtime provider

`InferenceRuntimeConfiguration.ExecutionPreference` expresses whether a GPU
or accelerator is preferred or required. If several execution providers are
registered and a consumer needs a specific one, set
`RequiredExecutionProviderName` to its ONNX Runtime `EpName`:

```csharp
services.AddThemisWinML(new InferenceRuntimeConfiguration
{
    ExecutionPreference = InferenceExecutionPreference.RequireGpu,
    RequiredExecutionProviderName = "DmlExecutionProvider"
});
```

Provider names are case-insensitive. When set, the named provider is required;
an unavailable provider or a device that conflicts with
`ExecutionPreference` causes an explicit failure rather than CPU fallback.
When unset, Themis retains its existing preference and provider-policy
selection behavior. Provider-specific session/run constraints still require a
matching `IOnnxExecutionProviderPolicy`; selecting an execution provider name
does not configure or certify that provider.

## Validation required for support claims

- Record the target OS, RID/architecture, TFM, managed and native runtime
  versions, provider, GPU/NPU model, driver, model revision, and supported
  input shapes.
- Run the same model and typed request on CPU and the target accelerator.
  Verify answer semantics, batching/shape limits, cancellation, and disposal.
- Require the intended provider in hardware integration tests. Inspect ONNX
  Runtime profiles for device-assigned nodes and for any operation whose
  placement is required; legitimate graph partitioning may still use CPU.
- Treat missing hardware as inconclusive, not a pass. Report startup and warm
  latency as diagnostics unless a stable, workload-specific threshold has
  been approved.
- Validate clean restore/build/package-consumer behavior for each claimed
  TFM/RID. Keep vendor dependencies in optional packages and preserve the
  approved framework support policy.

## References

- [ONNX Runtime execution providers](https://onnxruntime.ai/docs/execution-providers/)
- [CUDA execution provider](https://onnxruntime.ai/docs/execution-providers/CUDA-ExecutionProvider.html)
- [ROCm and MIGraphX execution providers](https://onnxruntime.ai/docs/execution-providers/ROCm-ExecutionProvider.html)
- [AMD ONNX Runtime plugin execution providers](https://github.com/onnxruntime/onnxruntime-ep-amdgpu)
- [DirectML execution provider](https://onnxruntime.ai/docs/execution-providers/DirectML-ExecutionProvider.html)
- [Windows ML execution-provider catalog](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/supported-execution-providers)
- [ONNX Runtime QNN execution provider](https://onnxruntime.ai/docs/execution-providers/QNN-ExecutionProvider.html)

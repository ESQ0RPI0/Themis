# Package catalog and runtime support

## Choose a package

Most applications can start with `Themis`; its dependencies are resolved
transitively. Add another package only when you need that integration:

## Scenario and provider selector

| Deployment goal | Platform / runtime | Prerequisites | Stable / preview | Guide |
| --- | --- | --- | --- | --- |
| Default local typed-decision inference | .NET 10; local ONNX on supported host platforms | Prepared compatible ONNX bundle; tokenizer/artifact requirements in the guide | Stable package | [`Themis`](../src/Themis/README.md) / [local ONNX quickstart](local-onnx-quickstart.md) |
| Local GGUF decision inference without ONNX Runtime | .NET 10; host-managed `llama.cpp` embeddings server | Prepared GGUF bundle and compatible external embeddings endpoint | Stable package | [`Themis.Inference.Gguf`](../src/Themis.Inference.Gguf/README.md) |
| Local Ollama System One inference | .NET 10; Ollama server | Ollama 0.35.0+ and a model trained for `/v1/systemone` | Stable package | [`Themis.Inference.Ollama`](../src/Themis.Inference.Ollama/README.md) |
| A host-defined HTTP decision protocol | .NET 10; remote HTTP service | Host-provided protocol mapper, endpoint, and transport configuration | Stable package | [`Themis.Inference.Remote.Http`](../src/Themis.Inference.Remote.Http/README.md) |
| The built-in gRPC decision protocol | .NET 10; gRPC client/server | Matching gRPC host and generated contract | Stable package | [`Themis.Inference.Remote.Grpc`](../src/Themis.Inference.Remote.Grpc/README.md) |
| A System One-compatible HTTP endpoint | .NET 10; remote HTTP service | Compatible endpoint and host-managed auth/transport configuration | Stable package | [`Themis.Inference.Remote.SystemOne`](../src/Themis.Inference.Remote.SystemOne/README.md) |
| TypeSafe AI Jev endpoint | .NET 10; remote TypeSafe AI | Jev endpoint, deployment/model, and `TYPESAFE_API_KEY` | Stable package | [`Themis.Inference.Remote.Jev`](../src/Themis.Inference.Remote.Jev/README.md) |
| Host-supplied RPC client | .NET 10; custom RPC transport | Host protocol and typed request/response adapter | Stable package | [`Themis.Inference.Remote.Rpc`](../src/Themis.Inference.Remote.Rpc/README.md) |
| Microsoft Agent Framework integration | .NET 10; MAF / Microsoft.Extensions.AI host | A registered decision provider or compatible structured-output chat client | Stable package | [`Themis.Maf`](../modules/Themis.Maf/README.md) |
| Foundry structured-output inference | .NET 10; remote Foundry Responses API | Foundry project endpoint and a deployment supporting strict JSON Schema output | Stable package | [`Themis.Inference.Foundry`](../src/Themis.Inference.Foundry/README.md) |
| Windows GPU/NPU discovery for ONNX | `net10.0-windows10.0.18362.0` and Windows ML | Windows 11 24H2+ for dynamic hardware providers; compatible device/provider; see guide for evidence limits | Stable package | [`Themis.Inference.WinML`](../src/Themis.Inference.WinML/README.md) |
| Intel OpenVINO GPU/NPU for ONNX | .NET 10; `win-x64` or `linux-x64` | Matching RID, Intel device/driver, and model/operator coverage | `-preview` only; Intel accelerator hardware not repository-validated | [`Themis.Inference.OpenVINO`](../src/Themis.Inference.OpenVINO/README.md) |
| Qualcomm QNN NPU for ONNX | `net10.0-windows10.0.18362.0`; `win-arm64`; Windows 11 24H2+ | Supported Snapdragon X NPU and compatible driver; Windows ML provider catalog | `-preview` only; QNN hardware not validated | [`Themis.Inference.QNN`](../src/Themis.Inference.QNN/README.md) |
| NVIDIA CUDA for ONNX | .NET 10; `linux-x64` | Compatible NVIDIA driver, CUDA 13.x, and cuDNN 9.x | `-preview` only; Linux CUDA hardware not validated | [`Themis.Inference.Cuda`](../src/Themis.Inference.Cuda/README.md) |
| NVIDIA TensorRT for ONNX | .NET 10; `linux-x64` | Compatible NVIDIA driver, CUDA 13, cuDNN 9, and TensorRT 10 libraries | Experimental `-preview` only; no target deployment validated | [`Themis.Inference.TensorRT`](../src/Themis.Inference.TensorRT/README.md) |
| AMD MIGraphX for ONNX | .NET 10; `linux-x64` | Externally supplied plugin matching ONNX Runtime 1.31.0 plus ROCm/MIGraphX libraries | `-preview` only; AMD hardware not validated | [`Themis.Inference.MIGraphX`](../src/Themis.Inference.MIGraphX/README.md) |
| Native WebGPU for ONNX | .NET 10; `linux-x64` | System Vulkan loader and compatible GPU | `-preview` only; hardware and licensing validation outstanding | [`Themis.Inference.WebGpu`](../src/Themis.Inference.WebGpu/README.md) |
| Apple Core ML for ONNX | .NET 10; macOS 12+ `osx-arm64` | Host-supplied Core ML-enabled ONNX Runtime native library; macOS 13+ for Neural Engine | `-preview` only; Apple package/runtime/hardware validation outstanding | [`Themis.Inference.CoreML`](../src/Themis.Inference.CoreML/README.md) |
| Offline evaluation or package diagnostics | .NET 10 | JSONL cases and, for Verdict local diagnostics, a prepared ONNX bundle | Stable packages | [`Themis.Evaluation`](../src/Themis.Evaluation/README.md) / [`Themis.Verdict.Tool`](../tools/Themis.Verdict.Tool/README.md) |

The table is a selector, not a compatibility expansion. Use the linked guide
and the [GPU and accelerator evidence matrix](gpu-accelerator-support.md) for
the full model, native-runtime, and validation limits.

## Package catalog

| Package | Add it when you need |
| --- | --- |
| [`Themis`](../src/Themis/README.md) | The usual starting point: dependency-injection registration and default runtime configuration. |
| [`Themis.Maf`](../modules/Themis.Maf/README.md) | Typed decision inference through Microsoft.Extensions.AI and Microsoft Agent Framework integrations. |
| [`Themis.Inference.Ollama`](../src/Themis.Inference.Ollama/README.md) | Typed decisions through Ollama's System One API, without ONNX Runtime or tokenizer dependencies. |
| [`Themis.Inference.Remote.Http`](../src/Themis.Inference.Remote.Http/README.md) | Configurable HTTP transport for a host-provided decision protocol mapper. |
| [`Themis.Inference.Remote.Grpc`](../src/Themis.Inference.Remote.Grpc/README.md) | Default gRPC decision protocol, client integration, and router-backed server service. |
| [`Themis.Inference.Remote.SystemOne`](../src/Themis.Inference.Remote.SystemOne/README.md) | Provider-neutral System One decision mapping and customization over the shared HTTP transport. |
| [`Themis.Inference.Remote.Jev`](../src/Themis.Inference.Remote.Jev/README.md) | Jev/TypeSafe AI endpoint and API-key defaults for the shared System One adapter. |
| [`Themis.Inference.Remote.Rpc`](../src/Themis.Inference.Remote.Rpc/README.md) | Transport-neutral decision provider wrapper for host-supplied RPC clients and protocol adapters. |
| [`Themis.Inference.Gguf`](../src/Themis.Inference.Gguf/README.md) | RLCD GGUF decision inference and GGUF packing without ONNX Runtime. |
| [`Themis.Inference.Foundry`](../src/Themis.Inference.Foundry/README.md) | Typed decisions from a remote Foundry model that supports strict structured JSON output. |
| [`Themis.Inference.WinML`](../src/Themis.Inference.WinML/README.md) | Optional Windows ML execution-provider discovery in a Windows-targeted app. |
| [`Themis.Inference.QNN`](../src/Themis.Inference.QNN/README.md) | Preview Qualcomm QNN NPU selection through Windows ML in a Windows-targeted app. |
| [`Themis.Inference.OpenVINO`](../src/Themis.Inference.OpenVINO/README.md) | Preview OpenVINO execution-provider integration for Intel GPU/NPU inference. |
| [`Themis.Inference.Cuda`](../src/Themis.Inference.Cuda/README.md) | Preview NVIDIA CUDA execution-provider integration for ONNX inference on Linux x64. |
| [`Themis.Inference.TensorRT`](../src/Themis.Inference.TensorRT/README.md) | Experimental preview NVIDIA TensorRT provider for ONNX inference on Linux x64. |
| [`Themis.Inference.MIGraphX`](../src/Themis.Inference.MIGraphX/README.md) | Preview AMD MIGraphX plugin integration for ONNX inference on Linux. |
| [`Themis.Inference.WebGpu`](../src/Themis.Inference.WebGpu/README.md) | Preview native WebGPU plugin integration for ONNX inference on Linux x64. |
| [`Themis.Inference.CoreML`](../src/Themis.Inference.CoreML/README.md) | Preview Core ML execution-provider integration for Apple Silicon. |
| [`Themis.Inference`](../src/Themis.Inference/README.md) | Direct access to typed decision providers, artifact handling, and model packers. |
| [`Themis.Inference.Shared`](../src/Themis.Inference.Shared/README.md) | Shared implementation utilities, published as a transitive dependency of inference packages. |
| [`Themis.Core`](../src/Themis.Core/README.md) | Lower-level typed-decision routing, provider abstractions, and model-packing contracts. |
| [`Themis.Evaluation`](../src/Themis.Evaluation/README.md) | Offline replay of versioned JSONL cases with accuracy, confidence, coverage, latency, usage, and failure reports. |
| [`Themis.Verdict.Tool`](../tools/Themis.Verdict.Tool/README.md) | Installable .NET CLI for decision evaluation and diagnostics of local ONNX bundles. |
| [`Themis.Common`](../src/Themis.Common/README.md) | Shared typed-decision request, response, and answer contracts. |
| [`Themis.Ai.Skills`](../supports/skills/Themis.Ai.Skills/README.md) | Optional, content-only agent skills for Copilot CLI, Claude Code, and compatible tools; not a runtime dependency. |

## Package naming

The `Themis.Inference.*` prefix groups optional inference integrations; the
suffix names the integration boundary, not one uniform hardware or software
category. `OpenVINO`, `QNN`, and `Cuda` identify execution-provider or compute
platform integrations (`Cuda` is the NVIDIA software platform used for GPU
execution). `Ollama` identifies a System One server integration, while `Gguf`
identifies a model format and the related packing and inference providers in
that package.

## Package support

CoreML, CUDA, MIGraphX, OpenVINO, QNN, TensorRT, and WebGPU are published
with a `-preview` suffix alongside stable package releases, for example
`2.2.2-preview`. Their stable package versions remain excluded until promotion.
Consumers must explicitly request or enable a prerelease version; the suffix
communicates validation status and is not a hardware or model support claim.
NuGet versions are immutable, so another preview build requires a normal
package-version bump.
The default NuGet listing may continue to show an older stable version (such
as `2.0.1`) even when a newer prerelease (such as `4.0.0-preview`) is available;
enable prerelease versions to see and install it.

If a Themis NuGet package has a restore, build, or runtime problem, use the
[support-report checklist](support-reporting.md) before filing the
[bug-report form](https://github.com/ESQ0RPI0/Themis/issues/new?template=bug_report.yml).
The maintainer's
[GitHub profile](https://github.com/ESQ0RPI0) is linked from every NuGet
package's project metadata.

See [CONTRIBUTING.md](../CONTRIBUTING.md) for build and test guidance. Report
security concerns using the private process in the
[repository security policy](https://github.com/ESQ0RPI0/Themis/blob/master/SECURITY.md), not in a public issue.

Runtime packages target .NET 10; `Themis.Inference.WinML` and
`Themis.Inference.QNN` target Windows.

- **QNN:** Dynamically uses Microsoft's Windows ML execution-provider catalog
  and requires Windows 11 24H2+, a supported Snapdragon X Elite/X Plus NPU, and
  its driver. QNN provider selection and the package have not been validated on
  Qualcomm hardware. For details, see the
  [QNN package guide](../src/Themis.Inference.QNN/README.md).
- **OpenVINO:** Targets `net10.0`; its upstream plugin provides Windows x64 and
  Linux x64 native assets. Intel GPU/NPU execution has not been validated on
  every supported device/driver combination. Publish with the matching runtime
  identifier to include native assets, and verify execution on target hardware.
  See the [OpenVINO package guide](../src/Themis.Inference.OpenVINO/README.md).
- **CUDA:** An optional `net10.0` package with Linux x64 native assets. It uses
  ONNX Runtime's CUDA provider and requires a compatible NVIDIA driver, CUDA,
  and cuDNN installation. Linux GPU execution has not been validated on target
  hardware. See the [CUDA package guide](../src/Themis.Inference.Cuda/README.md).
- **TensorRT:** An experimental `net10.0` Linux x64 prototype. It selects
  classic ONNX Runtime TensorRT first, then CUDA for unsupported graph
  partitions. The ONNX Runtime 1.31.0 Linux GPU package links CUDA 13, cuDNN 9,
  and TensorRT 10 shared-library ABIs; the host must provide compatible native
  runtimes and a driver. Engine and timing caches are disabled by default. This
  NuGet prerelease has no validated TensorRT hardware, model, native deployment,
  or performance combination. See the
  [TensorRT guide](../src/Themis.Inference.TensorRT/README.md).
- **MIGraphX:** Registers an externally supplied ONNX Runtime plugin built for
  Themis' managed runtime version. It targets Linux; ROCm/MIGraphX binaries and
  dependencies are not bundled. The AMD hardware path has not been validated
  in this repository, and the plugin remains loaded for the process lifetime.
  See the [MIGraphX guide](../src/Themis.Inference.MIGraphX/README.md).
- **WebGPU:** An optional Linux x64 prototype using
  `Microsoft.ML.OnnxRuntime.EP.WebGpu` 0.4.0. That package declares ONNX Runtime
  1.24.4 as its minimum compatible core version; Themis uses 1.31.0. The target
  system must provide a Vulkan loader. The NuGet prerelease still needs hardware
  and licensing validation. See the
  [WebGPU guide](../src/Themis.Inference.WebGpu/README.md).
- **Core ML:** An optional `net10.0` prototype for macOS 12+ arm64; Neural Engine
  selection requires macOS 13+. The host must provide a matching ONNX Runtime
  native library built with Core ML support; this package does not bundle native
  assets. Apple-hosted, signing, package, and hardware validation remain
  outstanding for this NuGet prerelease. See the
  [Core ML guide](../src/Themis.Inference.CoreML/README.md).

Preview publication does not establish hardware support. See the
[GPU and accelerator support matrix](gpu-accelerator-support.md) for
provider coverage, unvalidated candidates, and hardware evidence.

`Themis.Inference.Shared` satisfies provider-package dependencies and contains
shared implementation utilities; it is not intended as a directly referenced
application API.

`Themis.Ai.Skills` contains portable instructions only, with no runtime
assemblies or dependencies. The repository also contains
[`Themis.ModelTools`](../examples/Themis.ModelTools/README.md), a CLI example
for model packing and local diagnostics; it is not published as a NuGet
package. Use the `Themis.Verdict.Tool` package for consumer-facing ONNX
evaluation and bundle diagnostics, or use Themis APIs directly with another
provider.
Application-input mapping and parameterless tool experiments are maintained
separately and are not part of Themis.

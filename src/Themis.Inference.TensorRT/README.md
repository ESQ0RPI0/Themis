# Themis.Inference.TensorRT

> **Hardware validation note**: No target GPU, operator coverage, native deployment, concurrency/cancellation behavior, or performance gain has been validated yet. Inspect ONNX Runtime profiles to verify TensorRT node assignment before relying on this package.

`Themis.Inference.TensorRT` is an optional ONNX Runtime integration for classic `TensorrtExecutionProvider` on **Linux x64** (`net10.0`). (Windows ML's `NvTensorRtRtxExecutionProvider` is separate and not covered here.)

## Quick start

```csharp
services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisTensorRT();
```

To opt into persistent TensorRT engine/timing caches or FP16 precision:

```csharp
services.AddThemisTensorRT(
    providerOptions: new TensorRTProviderOptions
    {
        EnableEngineCache = true,
        EngineCachePath = "/var/cache/themis/trt-engines",
        EnableTimingCache = true,
        EnableFp16 = true
    });
```

## How it behaves

- **Fallback chain**: requires a TensorRT GPU by default and appends `TensorrtExecutionProvider` ahead of `CUDAExecutionProvider` (with ONNX Runtime's CPU EP still available for unclaimed nodes).
- **Strict GPU matching**: CUDA fallback must match a single GPU with the same vendor and device IDs as the selected TensorRT device; ambiguous multi-GPU setups are rejected rather than splitting across GPUs.
- **Persistent caches disabled by default**: engine and timing caches default to disabled to avoid cross-model/runtime/GPU cache corruption. Pass `TensorRTProviderOptions` with an explicit absolute cache directory path to opt in.

## Host runtime requirements (unvalidated baseline)

Built on `Microsoft.ML.OnnxRuntime.Gpu.Linux` 1.31.0 (`linux-x64`), whose TensorRT provider links `libcudart.so.13`, `libcublas.so.13`, `libcudnn.so.9`, `libnvinfer.so.10`, and `libnvonnxparser.so.10`. The NuGet package ships the ONNX Runtime provider libraries, **not** the system NVIDIA driver, CUDA, cuDNN, or TensorRT libraries — install and expose compatible host runtimes to the Linux loader. Initial target assumption: Ubuntu 22.04 x64 with a single NVIDIA GPU.

## References

- [ONNX Runtime TensorRT requirements and provider options](https://onnxruntime.ai/docs/execution-providers/TensorRT-ExecutionProvider.html)
- [ONNX Runtime CUDA requirements](https://onnxruntime.ai/docs/execution-providers/CUDA-ExecutionProvider.html)
- [ONNX Runtime Linux installation requirements](https://onnxruntime.ai/docs/install/)

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

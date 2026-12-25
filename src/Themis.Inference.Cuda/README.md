# Themis.Inference.Cuda

> **Hardware validation note**: This package has **not** been validated on Linux GPU hardware yet. Verify CUDA node placement in ONNX Runtime profiles before relying on GPU execution.

`Themis.Inference.Cuda` wires ONNX Runtime's `CUDAExecutionProvider` into Themis on **Linux x64**.

## Quick start

```csharp
services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisCuda();
```

- **Default behavior**: requires `CUDAExecutionProvider` and fails instead of silently falling back to CPU.
- **CPU fallback**: pass `InferenceRuntimeConfiguration` with `PreferAccelerator` and leave `RequiredExecutionProviderName` unset. If multiple accelerators are registered, set `RequiredExecutionProviderName` explicitly.

## Requirements & validation status

- **Publish RID**: `linux-x64`. Swaps the Linux CPU native runtime for ONNX Runtime 1.31.0's `Microsoft.ML.OnnxRuntime.Gpu.Linux` (keeping CPU EP available). Other RIDs remain CPU-only.
- **Host stack**: install a mutually compatible NVIDIA driver (CUDA 13.0+ compatible), CUDA 13.x, and cuDNN 9.x matching `Microsoft.ML.OnnxRuntime.Gpu.Linux` 1.31.0. (TensorRT binaries may be present in the upstream package, but this package does not configure TensorRT.)
- **Planned validation baseline (unvalidated)**: Ubuntu 22.04 LTS x64, pinned `Mattepiu/laya-onnx` bundle (`a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44`) with choice, score, and noul questions in one request.

## References

- [ONNX Runtime CUDA requirements](https://onnxruntime.ai/docs/execution-providers/CUDA-ExecutionProvider.html)
- [ONNX Runtime Linux installation requirements](https://onnxruntime.ai/docs/install/)

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

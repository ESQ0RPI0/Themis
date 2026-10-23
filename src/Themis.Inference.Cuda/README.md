# Themis.Inference.Cuda

`Themis.Inference.Cuda` is an optional ONNX Runtime CUDA integration for
Themis on Linux x64. Register it alongside `AddThemis`:

```csharp
services.AddThemis(options => options.Model = "laya-production");
services.AddThemisCuda();
```

The default configuration requires the `CUDAExecutionProvider` and fails
instead of silently using CPU. To permit CPU fallback when CUDA is unavailable,
pass `InferenceRuntimeConfiguration` with `PreferAccelerator` and leave
`RequiredExecutionProviderName` unset. When several accelerator providers are
registered, set `RequiredExecutionProviderName` to the desired provider.

Publish the consumer with `linux-x64`. The package uses the ONNX Runtime
1.31.0 Linux GPU native runtime in place of the CPU native runtime for that
RID, while retaining ONNX Runtime's CPU execution provider. Other RIDs keep
the CPU runtime and do not gain CUDA support.

Install a compatible NVIDIA driver, CUDA, and cuDNN runtime on the target
system. The exact CUDA/cuDNN combination must match the selected
`Microsoft.ML.OnnxRuntime.Gpu.Linux` package. CUDA provider binaries are
included by that package; TensorRT provider binaries may also be present, but
Themis does not select or configure TensorRT through this integration.

This package has not been validated on Linux GPU hardware. Provider
registration or successful inference is not evidence that model nodes ran on
CUDA. Verify the intended provider in ONNX Runtime profiles before relying on
accelerated execution or making a device/model support claim.

References:

- [ONNX Runtime CUDA requirements](https://onnxruntime.ai/docs/execution-providers/CUDA-ExecutionProvider.html)
- [ONNX Runtime Linux installation requirements](https://onnxruntime.ai/docs/install/)

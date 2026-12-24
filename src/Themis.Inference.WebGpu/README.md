# Themis.Inference.WebGpu

> **Preview prototype (`-preview`)**: This package has **not** been validated on WebGPU hardware yet, and licensing validation remains outstanding. Verify WebGPU node placement in ONNX Runtime profiles before relying on it.

`Themis.Inference.WebGpu` wires the native ONNX Runtime WebGPU plugin (`Microsoft.ML.OnnxRuntime.EP.WebGpu` 0.4.0) into Themis on **Linux x64**. It does not add browser WebGPU support or change CPU-only packages.

## Quick start

```csharp
services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisWebGpu();
```

- **Default behavior**: requires `WebGpuExecutionProvider` on a GPU and fails rather than falling back to CPU. Pass `InferenceRuntimeConfiguration` with `PreferAccelerator` and no `RequiredExecutionProviderName` to allow CPU fallback when no accelerator is found.
- When no provider is explicitly named, its selection policy ranks WebGPU ahead of CUDA and MIGraphX.

## Requirements

- **Publish RID**: `linux-x64` (even though the upstream package includes other RID assets, this prototype enables Linux x64 only).
- **Host runtime**: system Vulkan loader (`libvulkan.so.1`) must be installed.
- Uses ONNX Runtime 1.31.0 (above the plugin's declared 1.24.4 minimum; compatibility is checked when the plugin registers).

## References

- [ONNX Runtime WebGPU execution provider](https://onnxruntime.ai/docs/execution-providers/WebGPU-ExecutionProvider.html)
- [WebGPU .NET plugin package](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime.EP.WebGpu)

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

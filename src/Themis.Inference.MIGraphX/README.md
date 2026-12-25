# Themis.Inference.MIGraphX

> **Hardware validation note**: This package has **not** been validated on AMD GPU hardware yet. A registered provider or successful call alone does not prove nodes ran on the GPU.

`Themis.Inference.MIGraphX` registers AMD's MIGraphX ONNX Runtime plugin execution provider for Themis ONNX bundles on **Linux x64**. It does **not** ship ROCm, MIGraphX, or native plugin binaries — you supply the path to a compatible plugin library built for ONNX Runtime 1.31.0.

## Quick start

```csharp
var pluginPath = Environment.GetEnvironmentVariable("THEMIS_MIGRAPHX_EP_LIBRARY")
    ?? throw new InvalidOperationException("Set THEMIS_MIGRAPHX_EP_LIBRARY to the MIGraphX plugin path.");

services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisMIGraphX(pluginPath);
```

- **Default behavior**: requires `MIGraphXExecutionProvider` on a GPU and fails rather than falling back to CPU. Pass `InferenceRuntimeConfiguration` with `PreferAccelerator` and no `RequiredExecutionProviderName` to allow CPU fallback.
- Registered ONNX Runtime plugin libraries stay loaded for the lifetime of the process.

## Requirements & caveats

- **Linux x64 only** (separate from Windows ML's MIGraphX distribution). Publish with `linux-x64`.
- The plugin library must implement ONNX Runtime's plugin EP ABI and match Themis' managed ONNX Runtime version (`1.31.0`), with its ROCm/MIGraphX shared libraries visible to the Linux loader.
- Note: `InferenceEngine.ROCm.Runtime.linux-x64` targets ONNX Runtime 1.24.1 and is **not** compatible with 1.31.0, so it is intentionally not referenced. Build or obtain a provenance-reviewed plugin matching 1.31.0.

## References

- [ONNX Runtime plugin execution-provider usage](https://onnxruntime.ai/docs/execution-providers/plugin-ep-libraries/usage.html)
- [AMD ONNX Runtime plugin execution providers](https://github.com/onnxruntime/onnxruntime-ep-amdgpu)
- [ONNX Runtime MIGraphX requirements](https://onnxruntime.ai/docs/execution-providers/MIGraphX-ExecutionProvider.html)

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

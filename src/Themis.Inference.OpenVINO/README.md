# Themis.Inference.OpenVINO

> **Hardware validation note**: Validate your exact OS, RID, Intel device, driver, and model before relying on accelerator placement. A successful call alone does not prove nodes executed on the GPU/NPU.

`Themis.Inference.OpenVINO` adds the Intel OpenVINO ONNX Runtime execution provider (`Intel.ML.OnnxRuntime.EP.OpenVINO`, MIT) for existing Themis ONNX bundles.

## Quick start

```csharp
services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisOpenVINO();
```

## Device selection & deployment

- **Default behavior**: requires an OpenVINO GPU or NPU and fails instead of silently falling back to CPU.
- **Optional fallback / GPU-only**: pass `InferenceRuntimeConfiguration` with `PreferAccelerator` to allow CPU fallback when unavailable, or `RequireGpu` to require a GPU rather than an NPU.
- **Publishing**: targets `net10.0` with upstream native assets for `win-x64` and `linux-x64`. Publish with the matching RID so the native plugin is included.
- The OpenVINO hardware integration test reports inconclusive when no compatible GPU/NPU is present.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

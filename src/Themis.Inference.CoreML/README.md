# Themis.Inference.CoreML

> **Preview prototype (`-preview`)**: CI validates build and packing only. No Apple-hosted consumer, signing/notarization, native Core ML runtime asset, model-shape, or hardware-profile validation has been performed yet.

`Themis.Inference.CoreML` selects ONNX Runtime's `CoreMLExecutionProvider` for local typed-decision inference on Apple Silicon (`net10.0`, target assumption: macOS 12+ `osx-arm64`; macOS 13+ for Neural Engine). This package contains managed selection logic only — no Apple frameworks or native Core ML runtime binaries are bundled.

## Quick start

```csharp
services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisCoreML();
```

## How it behaves

- Requires `CoreMLExecutionProvider` and an accelerator by default; prefers Neural Engine when exposed (`MLComputeUnits = CPUAndNeuralEngine`), otherwise falls back to GPU (`CPUAndGPU`). Unsupported nodes may still be partitioned to CPU by ONNX Runtime.
- Rejects non-macOS or non-arm64 hosts when Core ML is required, and fails clearly if the loaded ONNX Runtime native library does not expose Core ML.
- Your host must supply a compatible ONNX Runtime native library built with `--use_coreml` matching Themis' managed ONNX Runtime version.

## References

- [ONNX Runtime Core ML execution provider](https://onnxruntime.ai/docs/execution-providers/CoreML-ExecutionProvider.html)
- [ONNX Runtime macOS build guidance](https://onnxruntime.ai/docs/build/inferencing.html#macos)

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

# Themis.Inference.QNN

> **Hardware validation note**: This package has **not** been validated on Qualcomm NPU hardware yet. Package restore and provider registration are not a hardware support claim.

`Themis.Inference.QNN` adds Qualcomm QNN NPU selection on top of Windows ML for Themis ONNX inference. It contains only Themis registration and device-selection logic — no QNN native binaries or model weights.

## Quick start

```csharp
services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisQNN();
```

By default, this requires `QNNExecutionProvider` on an NPU and fails rather than falling back to CPU or selecting a QNN GPU device. If you pass a custom `InferenceRuntimeConfiguration` without `RequiredExecutionProviderName`, QNN stays required while your other settings are preserved.

## Requirements & validation status

- **Target**: `net10.0-windows10.0.18362.0` (or later), native `win-arm64`, Windows 11 24H2+ (build 26100+).
- **Expected hardware (unvalidated)**: Snapdragon X Elite (`X1E`) or X Plus (`X1P`) with Qualcomm Hexagon NPU driver `30.0.140.0+`. Windows ML (`Microsoft.Windows.AI.MachineLearning` 2.4.89, ONNX Runtime 1.31.0) dynamically installs and registers certified providers depending on OS, device, driver, and catalog availability.
- **Test baseline**: pinned `Mattepiu/laya-onnx` bundle (`a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44`) with choice, score, and noul questions in a single request — not yet validated on QNN hardware.
- **Licensing**: review [Windows ML third-party notices](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/third-party-notices) and QNN terms before deployment.

## References

- [Windows ML supported execution providers](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/supported-execution-providers)
- [Register Windows ML execution providers](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/register-execution-providers)
- [ONNX Runtime QNN execution provider](https://onnxruntime.ai/docs/execution-providers/QNN-ExecutionProvider.html)

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

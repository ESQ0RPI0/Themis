# Themis.Inference.QNN

`Themis.Inference.QNN` adds an optional Qualcomm QNN NPU selection policy for
Themis ONNX inference. It reuses the Windows ML execution-provider catalog and
the existing ONNX model and typed-answer contracts; it does not include QNN
native binaries or model weights.

Register the package with a Windows-targeted application:

```csharp
services.AddThemis(options => options.Model = "laya-production");
services.AddThemisQNN();
```

The default configuration requires `QNNExecutionProvider` on an NPU and fails
instead of falling back to CPU or selecting the QNN GPU device. Pass an
`InferenceRuntimeConfiguration` with a different required provider only when
that behavior is intentional. When a custom configuration omits
`RequiredExecutionProviderName`, the extension preserves its other settings
and still requires QNN.

The application must target `net10.0-windows10.0.18362.0` or later and run on
a compatible Windows 11 24H2+ device. Microsoft's current Windows ML
requirements list Snapdragon X Elite and X Plus devices with a Qualcomm
Hexagon NPU driver version 30.0.140.0 or later. Windows ML dynamically
installs and registers certified providers; actual availability depends on
the OS, device, driver, and provider catalog. Verify the current requirements
before deployment.

The package contains Themis registration and device-selection code only. QNN
provider licensing and model/operator compatibility remain separate
requirements. This repository has not validated QNN inference or NPU profile
placement on Qualcomm hardware; registration and package restore are not a
support claim. Review the current
[Windows ML third-party notices](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/third-party-notices)
and QNN license terms before deployment.

References:

- [Windows ML supported execution providers](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/supported-execution-providers)
- [Register Windows ML execution providers](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/register-execution-providers)
- [ONNX Runtime QNN execution provider](https://onnxruntime.ai/docs/execution-providers/QNN-ExecutionProvider.html)

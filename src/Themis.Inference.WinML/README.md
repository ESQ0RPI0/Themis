# Rldc.Inference.WinML

`Rldc.Inference.WinML` provides optional Windows ML execution-provider
discovery for Rldc ONNX inference. Target an app with
`net10.0-windows10.0.18362.0` or later, then call
`services.AddRldcWinML()` after or before `services.AddRldc(...)`.

Windows ML may download compatible certified GPU or NPU execution providers
on first inference. Dynamic hardware-specific providers require Windows 11
version 24H2 or later. Initialization errors are propagated; Rldc does not
silently switch to the CPU runtime.

## License

Rldc's adapter code is licensed under MIT, and the NuGet package includes the
Rldc license text. Its `Microsoft.Windows.AI.MachineLearning` dependency
retains Microsoft's separate terms; review them before redistributing that
dependency or its runtime components.

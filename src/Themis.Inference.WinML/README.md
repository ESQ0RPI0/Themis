# Themis.Inference.WinML

`Themis.Inference.WinML` provides optional Windows ML execution-provider
discovery for Themis ONNX inference. Target an app with
`net10.0-windows10.0.18362.0` or later, then call
`services.AddThemisWinML()` after or before `services.AddThemis(...)`.

Windows ML may download compatible certified GPU or NPU execution providers
on first inference. Dynamic hardware-specific providers require Windows 11
version 24H2 or later. Initialization errors are propagated; Themis does not
silently switch to the CPU runtime.

## License

Themis' adapter code is licensed under MIT, and the NuGet package includes the
Themis license text. Its `Microsoft.Windows.AI.MachineLearning` dependency
retains Microsoft's separate terms; review them before redistributing that
dependency or its runtime components.

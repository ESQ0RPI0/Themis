# Themis.Inference.WinML

`Themis.Inference.WinML` enables optional Windows ML execution-provider discovery for Themis ONNX inference on Windows.

## Quick start

Target `net10.0-windows10.0.18362.0` (or later) and register `AddThemisWinML()` alongside `AddThemis(...)`:

```csharp
services.AddThemis(options => options.Model = "your-model-id");
services.AddThemisWinML();
```

## Good to know

- Windows ML may download certified GPU or NPU execution providers on first inference.
- Dynamic hardware-specific providers require **Windows 11 24H2 or later**.
- Initialization errors propagate — Themis will not silently drop back to CPU.

## License

Themis adapter code is MIT-licensed (included in the NuGet package). `Microsoft.Windows.AI.MachineLearning` keeps Microsoft's own license terms; review them before redistributing its runtime components.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

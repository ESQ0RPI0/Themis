# Themis.LocalOnnx sample

This .NET 10 console sample runs one typed `Choice`, `Score`, and `Noul`
decision through the default Themis local ONNX provider. It requires an
already prepared, compatible bundle and never downloads, packs, or changes
model files.

Follow the complete [local ONNX quickstart](../../docs/local-onnx-quickstart.md)
for bundle compatibility, acquisition/preparation, licensing, trust, and
storage requirements.

```powershell
dotnet run --project .\examples\Themis.LocalOnnx -- "C:\models\support-decision"
dotnet run --project .\examples\Themis.LocalOnnx -- --bundle "C:\models\support-decision"
```

The result is an application-owned `LocalOnnxResult`, formatted with invariant
numbers:

```text
Choice: email (confidence 0.842)
Score: urgent (index 2, confidence 0.731)
Noul: true (probability 0.812, confidence 0.812)
```

Those values are examples, not expected model output. Pair this with the
remote Jev [support-triage sample](../Themis.SupportTriage/README.md) when
comparing local and hosted provider paths.

## Troubleshooting and support

Follow the [support-report checklist](../../docs/support-reporting.md) for
bundle, package, runtime, and accelerator failures.

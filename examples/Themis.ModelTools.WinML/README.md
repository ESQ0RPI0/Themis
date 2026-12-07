# Themis.ModelTools.WinML

`Themis.ModelTools.WinML` is the Windows-targeted companion to `Themis.ModelTools` (repository-only, not a NuGet package). It adds Windows ML GPU quick tests for typed ONNX decisions.

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools.WinML -- quick-test `
  --bundle my-onnx-bundle --scenario decision --device gpu
```

Pass `--device both` to compare CPU and GPU side by side. The GPU check inspects the ONNX Runtime profile to confirm nodes actually ran on a GPU — if no GPU is available, it reports skipped rather than counting CPU fallback as a pass.

See the [ModelTools guide](../Themis.ModelTools/README.md#model-licenses-and-notices) for details on model license/notice preservation.

# Themis.ModelTools.WinML

`Themis.ModelTools.WinML` is the Windows-targeted companion to the regular
ModelTools CLI. It shares the same command implementation and adds explicit
Windows ML GPU quick tests for typed ONNX decisions and Engine mappings.

Set `THEMIS_MODEL_PATH` to an absolute model-data root containing the prepared
bundle, then select the bundle directory under that root:

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools.WinML -- quick-test `
  --bundle laya-production --scenario decision,engine --device gpu
```

Use `--device both` to run the same decision and Engine checks on CPU and GPU.
The GPU path requires Windows ML to register a GPU provider and checks the
ONNX Runtime profile for actual GPU node execution. If no GPU is available,
the command reports the GPU run as skipped; it never counts CPU fallback as a
GPU pass.

MAF can be included with `--scenario all --chat-model <ollama-model>`.
Its accelerator is controlled by the configured Ollama server and is
reported as provider-managed rather than as a verified GPU run. The tool is
for local diagnostics and is not a NuGet package.

## Model licenses

This tool runs the model bundle you provide; it does not own or relicense
those model assets. Before sharing a bundle, check its upstream license and
notices. The [ModelTools guide](../Themis.ModelTools/README.md#model-licenses-and-notices)
explains which root-level notice files the packers preserve.

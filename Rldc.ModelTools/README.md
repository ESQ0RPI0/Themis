# Rldc.ModelTools

`Rldc.ModelTools` prepares already-exported ONNX repositories for Rldc. It
does not export SafeTensors or Transformers checkpoints. The CLI remains a
repository tool and is not a NuGet package.

## Package an ONNX repository

Set the absolute model-data root before running either command. The CLI
rejects output and bundle paths outside this directory.

```powershell
$env:RLDC_MODEL_PATH = 'E:\HuggingFaceModels'
dotnet run --project .\Rldc.ModelTools -- pack `
  --source https://huggingface.co/Mattepiu/laya-onnx/tree/a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44 `
  --model-file laya.onnx `
  --tokenizer-file tokenizer.json `
  --output "$env:RLDC_MODEL_PATH\mattepiu-laya-onnx" `
  --sequence-length 512 `
  --max-options 32
```

The command downloads the graph, tokenizer, external ONNX data, and optional
`laya_config.json`, validates the five Laya inputs, discovers graph outputs,
calculates artifact hashes, and writes an Rldc `manifest.json`.
The `--format laya-onnx` option selects the built-in keyed packer. Applications
can reference `Rldc.Core` for the packing contracts and `Rldc.Inference` for
the ONNX packers, then register another `IModelPacker` under a different
format key and invoke it through `IModelPackerRegistry`.

```csharp
services.AddRldcModelPackers();
services.AddKeyedSingleton<IModelPacker, MyReceptronPacker>("receptron-v1");
var packer = services.BuildServiceProvider()
    .GetRequiredService<IModelPackerRegistry>()
    .Get("receptron-v1");
```

## Validate a bundle

```powershell
dotnet run --project .\Rldc.ModelTools -- validate `
  --bundle "$env:RLDC_MODEL_PATH\mattepiu-laya-onnx"
```

The real-model integration tests automatically prepare pinned public bundles
from `Mattepiu/laya-onnx` at revision
`a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44`. They cache under
`RLDC_MODEL_PATH` when configured, or under
`%LOCALAPPDATA%\Rldc\test-models` otherwise. The default full-precision model
includes a large external-data file; the INT8 integration case uses the
smaller `int8/laya_int8.onnx` variant. These tests require network access on
first use. No compatible public FP8 Laya artifact was available when this
test coverage was added.

Validation loads the same manifest and ONNX runtime path used by the SDK and
runs choice, score, and noul fixtures. To execute the Windows ML GPU
comparison, select the integration category in the separate Windows-targeted
test project. No environment-variable switch is required:

```powershell
dotnet test .\Rldc.Tests.WinML\Rldc.Tests.WinML.csproj `
  --filter "TestCategory=WinMLIntegration"

dotnet test .\Rldc.Tests.WinML\Rldc.Tests.WinML.csproj `
  --filter "TestCategory=DirectMLIntegration"
```

The GPU test requires Windows ML to expose a GPU execution provider, verifies
actual GPU node execution from the ONNX Runtime profile, and reports provider
setup plus GPU first/warm latency measurements. Compare these with the CPU
first/warm measurements reported by `LayaOnnxIntegrationTests` in
`Rldc.Tests`; both use the same pinned model and typed request. The DirectML
test is inconclusive when DirectML is not available.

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
  --source https://huggingface.co/sevenreasons/laya-onnx-fp16 `
  --model-file model.onnx `
  --tokenizer-file tokenizer/tokenizer.json `
  --config-file rl_agent_config.json `
  --output "$env:RLDC_MODEL_PATH\sevenreasons-laya-onnx-fp16" `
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
  --bundle "$env:RLDC_MODEL_PATH\sevenreasons-laya-onnx-fp16"
```

The real-model integration test resolves its code-configured bundle directory
under the required `RLDC_MODEL_PATH`. Set `RLDC_LAYA_ONNX_SOURCE` to select a
different public source URL.

Validation loads the same manifest and ONNX runtime path used by the SDK and
runs choice, score, and noul fixtures.

# Rldc.ModelTools

`Rldc.ModelTools` prepares already-exported ONNX repositories for Rldc. It
does not export SafeTensors or Transformers checkpoints.

## Package an ONNX repository

```powershell
dotnet run --project .\Rldc.ModelTools -- pack `
  --source https://huggingface.co/sevenreasons/laya-onnx-fp16 `
  --model-file model.onnx `
  --tokenizer-file tokenizer/tokenizer.json `
  --config-file rl_agent_config.json `
  --output E:\HuggingFaceModels\sevenreasons-laya-onnx-fp16 `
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
  --bundle E:\HuggingFaceModels\sevenreasons-laya-onnx-fp16
```

The real-model integration test uses this bundle by default. Override the
defaults with `RLDC_MODEL_PATH`, `RLDC_LAYA_ONNX_BUNDLE`, or
`RLDC_LAYA_ONNX_SOURCE` when running against another prepared model.

Validation loads the same manifest and ONNX runtime path used by the SDK and
runs choice, score, and noul fixtures.

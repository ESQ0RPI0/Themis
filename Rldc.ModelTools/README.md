# Rldc.ModelTools

`Rldc.ModelTools` prepares already-exported ONNX repositories for Rldc. It
does not export SafeTensors or Transformers checkpoints.

## Package an ONNX repository

```powershell
dotnet run --project .\Rldc.ModelTools -- pack `
  --source https://huggingface.co/receptron/laya-onnx `
  --model-file laya.onnx `
  --tokenizer-file tokenizer/tokenizer.json `
  --output .\artifacts\receptron-laya `
  --sequence-length 512 `
  --max-options 32
```

The command downloads the graph, tokenizer, external ONNX data, and optional
`laya_config.json`, validates the five Laya inputs, discovers graph outputs,
calculates artifact hashes, and writes an Rldc `manifest.json`.

## Validate a bundle

```powershell
dotnet run --project .\Rldc.ModelTools -- validate `
  --bundle .\artifacts\receptron-laya
```

Validation loads the same manifest and ONNX runtime path used by the SDK and
runs choice, score, and noul fixtures.

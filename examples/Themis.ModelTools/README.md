# Themis.ModelTools

`Themis.ModelTools` is a **repository-only** developer CLI (not published as a NuGet package) for quick local CPU checks, bundle validation, and packing RLCD ONNX or GGUF distributions. It does not export arbitrary SafeTensors or Transformers checkpoints.

> Looking for the installable end-user evaluation and diagnostics CLI? Use [`Themis.Verdict.Tool`](../../tools/Themis.Verdict.Tool/README.md) (`themis-verdict`) instead.

## Quick checks & offline evaluation (repo examples)

Run with no arguments to launch the interactive quick-test wizard, or pass flags directly:

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools -- quick-test `
  --bundle my-onnx-bundle --scenario decision --device cpu
```

For CPU vs. Windows ML GPU parity (verifies real GPU node execution via ONNX Runtime profiling; reports skipped if no GPU is present), use the Windows companion:

```powershell
dotnet run --project .\examples\Themis.ModelTools.WinML -- quick-test `
  --bundle my-onnx-bundle --scenario decision --device both
```

To run the repository's example offline evaluation against the included
100-case synthetic fixture (replace it with your own reviewed JSONL for real
quality evaluation; synthetic results validate plumbing, not model quality):

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools -- evaluate `
  --bundle my-onnx-bundle `
  --dataset .\examples\Themis.ModelTools\evaluation.synthetic.jsonl `
  --threshold 0.75 `
  --report .\evaluation-report.json
```

## Packing an ONNX bundle

Remote downloads are **off by default**. Pass `--allow-download true` to opt in (and supply `HF_TOKEN` via environment or secret manager for private repos). All output/bundle paths must stay inside `THEMIS_MODEL_PATH`:

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --source https://huggingface.co/Mattepiu/laya-onnx/tree/a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44 `
  --model-file laya.onnx `
  --tokenizer-file tokenizer.json `
  --output "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx" `
  --allow-download true `
  --sequence-length 512 `
  --max-options 32
```

This validates the RLCD inputs, discovers outputs, hashes artifacts, and writes `manifest.json`. Validate any bundle later with:

```powershell
dotnet run --project .\examples\Themis.ModelTools -- validate `
  --bundle "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx"
```

You can also register custom `IModelPacker` implementations in your own app via `AddThemisModelPackers()` + keyed DI (`IModelPackerRegistry`).

## Packing an RLCD GGUF bundle

The `rlcd-gguf` packer is model-neutral — pass your model's filenames via `--model-file`, `--head-file`, `--tokenizer-file`, and `--config-file` (plus optional `--include-*`/`--exclude-*` filters):

```powershell
# From a remote Hugging Face repo (opt-in download)
$env:THEMIS_RLCD_GGUF_MODEL_PATH = 'C:\models\my-gguf-bundle'
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --format rlcd-gguf `
  --source 'https://huggingface.co/fr0stbit3/laya-gguf/tree/ce2afdc0a8766af56a29a22dcf4a781e1f5c7d3c' `
  --revision ce2afdc0a8766af56a29a22dcf4a781e1f5c7d3c `
  --model-file laya-Q8_0.gguf `
  --head-file laya-head.safetensors `
  --tokenizer-file tokenizer.json `
  --config-file rl_agent_config.json `
  --output . `
  --allow-download true

# Offline from a local directory
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --format rlcd-gguf `
  --source 'C:\model-sources\my-gguf' `
  --model-file laya-Q8_0.gguf `
  --head-file laya-head.safetensors `
  --tokenizer-file tokenizer.json `
  --config-file rl_agent_config.json `
  --output .

# Validate without running inference
dotnet run --project .\examples\Themis.ModelTools -- validate --format rlcd-gguf --bundle .
```

To run the packed GGUF bundle, start `llama-server` with embeddings enabled and pooling disabled, then register `AddThemisRlcdGgufDecisionInference(...)`:

```powershell
llama-server -m "$env:THEMIS_RLCD_GGUF_MODEL_PATH\laya-Q8_0.gguf" `
  --embeddings --pooling none -c 2048 -ub 2048 -b 2048 --port 8080
```

## Integration tests (repo contributors)

Real-model integration tests download and cache the pinned `Mattepiu/laya-onnx` bundle (`a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44`) under `THEMIS_MODEL_PATH` (or `%LOCALAPPDATA%\Themis\test-models`). For Windows ML / DirectML GPU checks:

```powershell
dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj --filter "TestCategory=WinMLIntegration"
dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj --filter "TestCategory=DirectMLIntegration"
```

## Model licenses and notices

The built-in packers preserve root-level `LICENSE`, `LICENCE`, `NOTICE`, `COPYING`, and `COPYRIGHT` files from the model source when present. That does **not** verify redistribution rights — always review the upstream licenses for every model, tokenizer, and asset before sharing a bundle.

# Themis.ModelTools

`Themis.ModelTools` is the guided, cross-platform CLI for quick CPU checks,
prepared-model validation, and packing the RLCD ONNX/GGUF distributions for
Themis. It does not export arbitrary SafeTensors or Transformers checkpoints.
The CLI remains a repository tool and is not a NuGet package.

Run it without arguments to start the quick-test wizard. For repeatable runs,
the `quick-test` command accepts a bundle and selected checks:

```powershell
$env:THEMIS_MODEL_PATH = 'C:\models'
dotnet run --project .\examples\Themis.ModelTools -- quick-test `
  --bundle laya-production --scenario decision,engine --device cpu
```

The default checks exercise typed decision inference and an Engine mapping
using the same ONNX bundle. To include MAF, select `--scenario all` and provide
a local Ollama model. Ollama controls its own CPU/GPU placement; ModelTools
reports MAF as provider-managed rather than asserting a device:

```powershell
dotnet run --project .\examples\Themis.ModelTools -- quick-test `
  --bundle laya-production --scenario all --device cpu `
  --chat-model qwen2.5:latest --ollama-endpoint http://localhost:11434/
```

For CPU and GPU decision/Engine parity, run `--device both` with the Windows
companion CLI. It requires a registered Windows ML GPU and verifies actual GPU
node execution; a missing GPU is reported as skipped, not as a CPU fallback:

```powershell
dotnet run --project .\examples\Themis.ModelTools.WinML -- quick-test `
  --bundle laya-production --scenario decision,engine --device both
```

Use `--scenario decision`, `--scenario engine`, or `--scenario maf` for an
individual check. Decision and Engine checks require an ONNX bundle; MAF uses
the configured Ollama endpoint and can run on its own without a decision model.
The Windows companion project is `examples/Themis.ModelTools.WinML`.

## Download permission

Downloads are disabled by default. Add `--allow-download true` to explicitly
permit the CLI to register its Hugging Face downloader and fetch remote files.
Without that option, remote packing is rejected; the built-in GGUF packer can
instead use a directory containing the required local artifacts. Set `HF_TOKEN`
only through the host environment or a secret manager for private repositories.

## Package an ONNX repository

Set the absolute model-data root before running either command. The CLI
rejects output and bundle paths outside this directory.

```powershell
$env:THEMIS_MODEL_PATH = 'E:\HuggingFaceModels'
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --source https://huggingface.co/Mattepiu/laya-onnx/tree/a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44 `
  --model-file laya.onnx `
  --tokenizer-file tokenizer.json `
  --output "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx" `
  --allow-download true `
  --sequence-length 512 `
  --max-options 32
```

The command downloads the graph, tokenizer, external ONNX data, and optional
`laya_config.json`, validates the five RLCD inputs, discovers graph outputs,
calculates artifact hashes, and writes a Themis `manifest.json`.
The `--format rlcd-onnx` option selects the built-in keyed packer. Applications
can reference `Themis.Core` for the packing contracts and `Themis.Inference` for
the ONNX packers, then register another `IModelPacker` under a different
format key and invoke it through `IModelPackerRegistry`.

## Package RLCD GGUF for themis

`fr0stbit3/laya-gguf` contains a ModernBERT GGUF embedding backbone plus a
separate `laya-head.safetensors` decision head, tokenizer, and
`rl_agent_config.json`. The built-in `rlcd-gguf` packer defaults to the
recommended Q8_0 backbone and pins the repository revision
`ce2afdc0a8766af56a29a22dcf4a781e1f5c7d3c`.
Use `--model-file laya-F16.gguf`, `laya-Q6_K.gguf`, or `laya-Q4_K_M.gguf` to
select another published quantization.

```powershell
$env:THEMIS_RLCD_GGUF_MODEL_PATH = 'E:\Models\laya-gguf'
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --format rlcd-gguf `
  --output . `
  --allow-download true
```

For offline packing, download/provision the five required source files
(`laya-Q8_0.gguf`, `laya-head.safetensors`, `tokenizer.json`,
`tokenizer_config.json`, and `rl_agent_config.json`) into one directory, then
pass that directory as `--source` and omit `--allow-download`:

```powershell
dotnet run --project .\examples\Themis.ModelTools -- pack `
  --format rlcd-gguf `
  --source 'E:\ModelFiles\laya-gguf' `
  --output .
```

The GGUF bundle is separate from `THEMIS_MODEL_PATH` and Ollama's private model
store. Its path is `THEMIS_RLCD_GGUF_MODEL_PATH` (the previous
`THEMIS_LAYA_GGUF_MODEL_PATH` is also accepted), or
`%LOCALAPPDATA%\Rldc\models\laya-gguf` when unset. Validate the bundle without
running inference:

```powershell
dotnet run --project .\examples\Themis.ModelTools -- validate `
  --format rlcd-gguf `
  --bundle .
```

The GGUF is not a chat model. Run an external llama.cpp server with embedding
output enabled and pooling disabled:

```powershell
llama-server -m "$env:THEMIS_RLCD_GGUF_MODEL_PATH\laya-Q8_0.gguf" `
  --embeddings --pooling none -c 2048 -ub 2048 -b 2048 --port 8080
```

Register the typed-decision provider through Themis' service callback; set the
router's default model to the bundle's `rl-agent` model identifier:

```csharp
using Themis.Inference.Gguf.Runtime;

services.AddThemis(
    options => options.DefaultModel = "rl-agent",
    configureServices: registrations =>
        registrations.AddThemisRlcdGgufDecisionInference(options =>
        {
            options.BundleDirectory = Environment.GetEnvironmentVariable("THEMIS_RLCD_GGUF_MODEL_PATH")
                ?? Environment.GetEnvironmentVariable("THEMIS_LAYA_GGUF_MODEL_PATH");
            options.EmbeddingsEndpoint = new Uri("http://localhost:8080/embedding");
        }));
```

Themis does not start or configure llama.cpp. The server must use the same GGUF
backbone as the packed bundle; `RLCDGgufDecisionInferenceProvider` sends token
IDs to its `/embedding` endpoint and runs the separate decision head locally.
This provider is independent of the Ollama chat provider.

```csharp
services.AddThemisModelPackers();
services.AddKeyedSingleton<IModelPacker, MyReceptronPacker>("receptron-v1");
var packer = services.BuildServiceProvider()
    .GetRequiredService<IModelPackerRegistry>()
    .Get("receptron-v1");
```

## Validate a bundle

```powershell
dotnet run --project .\examples\Themis.ModelTools -- validate `
  --bundle "$env:THEMIS_MODEL_PATH\mattepiu-laya-onnx"
```

The real-model integration tests automatically prepare pinned public bundles
from `Mattepiu/laya-onnx` at revision
`a7f385bd51d35f5cbeb88e8bc4f0c7e7c0f24c44`. They cache under
`THEMIS_MODEL_PATH` when configured, or under
`%LOCALAPPDATA%\Rldc\test-models` otherwise. The default full-precision model
includes a large external-data file; the INT8 integration case uses the
smaller `int8/laya_int8.onnx` variant. These tests require network access on
first use. No compatible public FP8 RLCD artifact was available when this
test coverage was added.

Validation loads the same manifest and ONNX runtime path used by the SDK and
runs choice, score, and noul fixtures. To execute the Windows ML GPU
comparison, select the integration category in the separate Windows-targeted
test project. No environment-variable switch is required:

```powershell
dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --filter "TestCategory=WinMLIntegration"

dotnet test .\tests\Themis.Tests.WinML\Themis.Tests.WinML.csproj `
  --filter "TestCategory=DirectMLIntegration"
```

The GPU test requires Windows ML to expose a GPU execution provider, verifies
actual GPU node execution from the ONNX Runtime profile, and reports provider
setup plus GPU first/warm latency measurements. Compare these with the CPU
first/warm measurements reported by `RLCDOnnxIntegrationTests` in
`Themis.Tests`; both use the same pinned model and typed request. The DirectML
test is inconclusive when DirectML is not available.

## Model licenses and notices

ModelTools is a Themis repository tool and is not a NuGet package. Its built-in
packers copy root-level `LICENSE`, `LICENCE`, `NOTICE`, `COPYING`, and
`COPYRIGHT` files from the model source when present (including common
extensions and suffixes) so they travel with the prepared bundle. This does
not verify that the model may be used or redistributed. Check the license
for every model, tokenizer, and other source artifact, then include any
required notices that are not provided in those files before sharing a bundle.

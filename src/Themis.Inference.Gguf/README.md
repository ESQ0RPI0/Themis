# Themis.Inference.Gguf

`Themis.Inference.Gguf` runs RLCD GGUF decision inference and GGUF model packing on .NET 10 — without ONNX Runtime dependencies. It pairs a GGUF backbone served by an external `llama.cpp` embeddings server with a local safetensors decision head running in-process.

> Themis does not bundle weights or start `llama-server` for you; your host manages the external embeddings server.

```powershell
dotnet add package Themis.Inference.Gguf
```

## Quick start

Register the router from `Themis.Core` and point this provider at your prepared GGUF bundle and `llama-server` embeddings endpoint:

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Gguf.Runtime;

services.AddThemisDecisionRouter(new DecisionRouterOptions("decision-model")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
services.AddThemisRlcdGgufDecisionInference(options =>
{
    options.BundleDirectory = @"C:\models\my-gguf-bundle";
    options.EmbeddingsEndpoint = new Uri("http://localhost:8080/embedding");
});
```

Automatic HTTP redirects are disabled so token inputs aren't silently replayed to another origin. Keep both the bundle path and endpoint in host configuration.

## Packing an unprepared local folder

If your folder has the GGUF backbone, safetensors head, tokenizer, and config files without a `manifest.json` yet, opt into packing explicitly and provide the filenames:

```csharp
services.AddThemisRlcdGgufDecisionInference(
    options =>
    {
        options.BundleDirectory = @"C:\models\my-gguf-bundle";
        options.PackOnMissingManifest = true;
    },
    packer =>
    {
        packer.DefaultModelFile = "model-Q8_0.gguf";
        packer.DefaultHeadFile = "decision-head.safetensors";
        packer.DefaultTokenizerFile = "tokenizer.json";
        packer.DefaultConfigFile = "rl_agent_config.json";
    });
```

Packing is off by default (`PackOnMissingManifest = false`), and remote downloads stay disabled unless `AllowModelDownloads = true` is also set.

## Customizing contracts or embedding transport

- **Custom decision head/preprocessing**: implement `IRlcdGgufDecisionContractFactory` and `IRlcdGgufDecisionContract`, then register with `services.AddThemisRlcdGgufDecisionContractFactory<MyFactory>()`. Put contract-specific fields in `manifest.CustomMetadata` and validate them in `ValidateManifest`; the shared loader still checks schema v1, `llama.cpp-embeddings`, declared paths, symlinks/traversal, and checksums.
- **Custom embedding client**: register `services.AddThemisGgufEmbeddingClient<MyClient>()` to replace the default `llama.cpp` HTTP transport while keeping the provider lifecycle intact.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

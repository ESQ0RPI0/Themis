# Themis.Inference.Gguf

`Themis.Inference.Gguf` is an optional .NET 10 package for RLCD GGUF decision
inference and model packing. It does not contain model weights, start the
llama.cpp embeddings server, or add ONNX Runtime dependencies.

Install it when using the extracted APIs:

```powershell
dotnet add package Themis.Inference.Gguf
```

Applications using GGUF functionality should reference this package directly
and use `Themis.Inference.Gguf.Runtime`. The main `Themis.Inference` package no
longer carries a transitive GGUF dependency.

## RLCD GGUF decisions

Register the decision router and provider directly when using GGUF without the
default ONNX services:

```csharp
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Inference.Gguf.Runtime;

services.AddThemisDecisionRouter(new DecisionRouterOptions("laya-production")
{
    RouteUnspecifiedRequestsToDefaultModel = true
});
services.AddThemisRlcdGgufDecisionInference(options =>
{
    options.BundleDirectory = @"C:\models\laya-gguf";
    options.EmbeddingsEndpoint = new Uri("http://localhost:8080/embedding");
});
```

The bundle contains the GGUF backbone and local RLCD decision head. The
external llama.cpp server must expose embeddings for the same backbone; Themis
does not start or configure that server.

For an unprepared local folder, packing can be opted into during registration.
The GGUF package requires the model, decision-head, tokenizer, and config
filenames, so supply their defaults once through the registration overload
rather than creating a `ModelPackRequest` for each run:

```csharp
services.AddThemisRlcdGgufDecisionInference(
    options =>
    {
        options.BundleDirectory = @"C:\models\laya-gguf";
        options.PackOnMissingManifest = true;
    },
    packer =>
    {
        packer.DefaultModelFile = "laya-Q8_0.gguf";
        packer.DefaultHeadFile = "laya-head.safetensors";
        packer.DefaultTokenizerFile = "tokenizer.json";
        packer.DefaultConfigFile = "rl_agent_config.json";
    });
```

Packing remains disabled unless `PackOnMissingManifest` is set. Remote model
downloads additionally require `AllowModelDownloads = true`; downloads remain
disabled by default.

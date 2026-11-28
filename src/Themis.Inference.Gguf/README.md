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
does not start or configure that server. The built-in clients disable automatic
HTTP redirects so embedding requests containing prepared token inputs are not
replayed to another origin. Keep the endpoint and bundle path in trusted
administrator configuration.

The built-in RLCD preprocessing and decision-head implementation stays
internal. To replace it while retaining the default GGUF provider, implement
`IRlcdGgufDecisionContractFactory` and `IRlcdGgufDecisionContract`, then
register the factory:

```csharp
services.AddThemisRlcdGgufDecisionContractFactory<MyDecisionContractFactory>();
```

For a custom `contractType`, the manifest can omit the built-in decision-head,
tokenizer, configuration files, and head dimensions. Put contract-specific
fields in the manifest's `CustomMetadata` (unknown JSON properties) and
validate them in the factory's `ValidateManifest` method. The shared loader
still validates schema version 1, the `llama.cpp-embeddings` runtime, the
backbone file, declared artifact paths, and checksums. Artifact paths must stay
inside the bundle and cannot resolve through filesystem links to an external
file. Changing those bundle or runtime boundaries requires a custom
provider/loader.

The provider passes the selected contract a public `IGgufEmbeddingClient`.
Register `IGgufEmbeddingClient` with
`AddThemisGgufEmbeddingClient<TClient>()` to replace the default llama.cpp
HTTP transport. This allows custom request and answer semantics without
replacing the default provider lifecycle or embedding boundary.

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

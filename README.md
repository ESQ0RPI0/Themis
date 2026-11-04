# Themis

An application often needs a decision it can act on—not another paragraph of
model-generated text. It may need to route a support ticket, choose an option,
or score a result, then pass that answer through ordinary .NET code.

Themis is a .NET 10 library for that boundary: your application sends context and
typed questions to an inference provider, and receives structured answers
instead of having to parse free-form text. Themis handles decision contracts,
routing, and model execution; your application keeps control of its data,
business rules, and next steps.

For decisions, Themis runs a prepared, compatible ONNX model by default. It also
supports an optional RLCD GGUF bundle through an external llama.cpp embeddings
server. `Themis.Inference.Gguf` provides RLCD decision inference and GGUF model
packing; it does not provide conversational generation. Use a separate chat
library when an application needs general text or tool generation. The optional
`Themis.Inference.OpenVINO` package adds ONNX Runtime's OpenVINO plugin for Intel
accelerators. Themis does not train models or include model weights in its NuGet
packages; model files and their licenses remain separate.

**RLCD** (Reinforcement Learning for Calibrated Decisions) is a model-training
approach for calibrated decisions, separate from Themis. Themis provides
inference and does not implement RLCD training. See the
[RLCD paper](https://arxiv.org/abs/2609.29429) for the method.

## Get started

Install the main package:

```powershell
dotnet add package Themis
```

Then point the service registration at a prepared Themis-compatible ONNX bundle:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\support-triage";
});
```

The bundle must already contain the model, tokenizer, and Themis manifest;
Themis does not download or prepare a model in this configuration. See the
[model configuration guide](docs/configuration.md#configure-a-model) for local
paths and download options, or the
[ModelTools guide](examples/Themis.ModelTools/README.md) to prepare a supported
bundle. Themis focuses on typed decisions rather than general chat generation;
use the provider package of your choice for conversational tasks.

## Documentation

See the [documentation index](docs/README.md) for a guide to the repository.
The main guides cover package selection, setup, operations, and compatibility.

- [Package catalog and runtime support](docs/packages.md), including links to project guides.
- [GPU and accelerator support](docs/gpu-accelerator-support.md).
- [Model configuration and provider setup](docs/configuration.md).
- [Decision inference integrations and batching](docs/inference.md).
- [Tests and integrations](docs/testing.md).
- [Framework support and migration](docs/versioning-and-compatibility.md).
- [NuGet release process](docs/release-process.md).
- [Logging and diagnostics](docs/logging-and-diagnostics.md).
- [Agent skills](docs/agent-skills.md) and [licensing](docs/licensing.md).

## Support

Report issues in the [Themis issue tracker](https://github.com/ESQ0RPI0/Themis/issues).
See [CONTRIBUTING.md](CONTRIBUTING.md) for build guidance; report security concerns
through the private process in [SECURITY.md](SECURITY.md).

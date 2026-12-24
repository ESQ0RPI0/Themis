<p align="center">
  <img src="assets/images/themis-icon.png" alt="Themis" width="256" />
</p>

# Themis

[![CI](https://github.com/ESQ0RPI0/Themis/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/ESQ0RPI0/Themis/actions/workflows/ci.yml)
[![Codecov](https://codecov.io/gh/ESQ0RPI0/Themis/branch/master/graph/badge.svg)](https://codecov.io/gh/ESQ0RPI0/Themis)
[![NuGet: Themis](https://img.shields.io/nuget/v/Themis?label=Themis)](https://www.nuget.org/packages/Themis/)
[![NuGet: Themis.Common](https://img.shields.io/nuget/v/Themis.Common?label=Themis.Common)](https://www.nuget.org/packages/Themis.Common/)
[![NuGet: Themis.Core](https://img.shields.io/nuget/v/Themis.Core?label=Themis.Core)](https://www.nuget.org/packages/Themis.Core/)
[![NuGet: Themis.Inference](https://img.shields.io/nuget/v/Themis.Inference?label=Themis.Inference)](https://www.nuget.org/packages/Themis.Inference/)
[![NuGet: Themis.Inference.Ollama](https://img.shields.io/nuget/v/Themis.Inference.Ollama?label=Themis.Inference.Ollama)](https://www.nuget.org/packages/Themis.Inference.Ollama/)
[![NuGet: Themis.Inference.Foundry](https://img.shields.io/nuget/v/Themis.Inference.Foundry?label=Themis.Inference.Foundry)](https://www.nuget.org/packages/Themis.Inference.Foundry/)
[![NuGet: Themis.Inference.Remote.Http](https://img.shields.io/nuget/v/Themis.Inference.Remote.Http?label=Themis.Inference.Remote.Http)](https://www.nuget.org/packages/Themis.Inference.Remote.Http/)
[![NuGet: Themis.Inference.Remote.Grpc](https://img.shields.io/nuget/v/Themis.Inference.Remote.Grpc?label=Themis.Inference.Remote.Grpc)](https://www.nuget.org/packages/Themis.Inference.Remote.Grpc/)
[![NuGet: Themis.Inference.Remote.Jev](https://img.shields.io/nuget/v/Themis.Inference.Remote.Jev?label=Themis.Inference.Remote.Jev)](https://www.nuget.org/packages/Themis.Inference.Remote.Jev/)
[![NuGet: Themis.Inference.Remote.SystemOne](https://img.shields.io/nuget/v/Themis.Inference.Remote.SystemOne?label=Themis.Inference.Remote.SystemOne)](https://www.nuget.org/packages/Themis.Inference.Remote.SystemOne/)
[![NuGet: Themis.Inference.Remote.Rpc](https://img.shields.io/nuget/v/Themis.Inference.Remote.Rpc?label=Themis.Inference.Remote.Rpc)](https://www.nuget.org/packages/Themis.Inference.Remote.Rpc/)
[![NuGet: Themis.Inference.Gguf](https://img.shields.io/nuget/v/Themis.Inference.Gguf?label=Themis.Inference.Gguf)](https://www.nuget.org/packages/Themis.Inference.Gguf/)
[![NuGet: Themis.Evaluation](https://img.shields.io/nuget/v/Themis.Evaluation?label=Themis.Evaluation)](https://www.nuget.org/packages/Themis.Evaluation/)
[![NuGet: Themis.Verdict.Tool](https://img.shields.io/nuget/v/Themis.Verdict.Tool?label=Themis.Verdict.Tool)](https://www.nuget.org/packages/Themis.Verdict.Tool/)
[![NuGet: Themis.Maf](https://img.shields.io/nuget/v/Themis.Maf?label=Themis.Maf)](https://www.nuget.org/packages/Themis.Maf/)
[![NuGet: Themis.Inference.WinML](https://img.shields.io/nuget/v/Themis.Inference.WinML?label=Themis.Inference.WinML)](https://www.nuget.org/packages/Themis.Inference.WinML/)
[![NuGet: Themis.Ai.Skills](https://img.shields.io/nuget/v/Themis.Ai.Skills?label=Themis.Ai.Skills)](https://www.nuget.org/packages/Themis.Ai.Skills/)

Most applications don't actually need another paragraph of model-generated text. They need a clear decision they can act on in ordinary C# code — route a support ticket, pick an option, score a candidate, or answer yes/no with confidence.

**Themis** is a .NET 10 library for that boundary. You pass your application state and typed questions to an inference provider, and you get back strongly typed answers (`Choice`, `Score`, `Noul`) instead of regex-parsing free-form text. Your application stays in charge of its data, business rules, and what happens next.

## What Themis runs (and what it doesn't)

- **Local ONNX by default**: runs a prepared, compatible ONNX bundle in-process.
- **Pluggable backends**: also works with Ollama's System One API, remote HTTP/gRPC/System One/Jev services, Foundry, RLCD GGUF (via an external `llama-server`), or your own `IDecisionInferenceProvider`.
- **No conversational chat**: Themis is focused on typed decisions. If you need general chat or tool calling, use your preferred chat library alongside it.
- **No bundled weights or training**: Themis does not train models or ship weights in its NuGet packages. Model files and their licenses stay under your control.

> **Note on RLCD**: *Reinforcement Learning for Calibrated Decisions* (RLCD) is a model-training method ([arXiv:2609.29429](https://arxiv.org/abs/2609.29429)), separate from Themis. Themis runs inference; it does not implement RLCD training.

## Quick start

Install the main package:

```powershell
dotnet add package Themis
```

Point it at a prepared Themis-compatible ONNX bundle:

```csharp
services.AddThemis(options =>
{
    options.ModelBundleDirectory = @"C:\models\support-triage";
});
```

That directory should already contain the model, tokenizer, and `manifest.json` — by default, Themis won't download or modify files behind your back.

- Need to configure local paths, Hugging Face downloads, or non-ONNX providers? See [Model configuration and providers](docs/configuration.md#configure-a-model).
- Need to prepare a local model bundle? See the [bundle requirements](docs/configuration.md#configure-a-model); repository-only ModelTools commands are not shipped as a consumer CLI.
- Want a bundle-first local decision? Follow the [local ONNX quickstart](docs/local-onnx-quickstart.md) and run the [local ONNX sample](examples/Themis.LocalOnnx/README.md) with an existing absolute bundle path; no model is downloaded or bundled.
- Want a remote-hosted decision paired with the local path? Try the [support-triage example](examples/Themis.SupportTriage/README.md) — run offline with `--demo`, or against TypeSafe AI with your own API key.
- Want to evaluate a bundle against confirmed cases or run a quick smoke check? Install [`Themis Verdict`](tools/Themis.Verdict.Tool/README.md) (`dotnet tool install --global Themis.Verdict.Tool`).
- Using Copilot CLI or Claude Code? Check out [`Themis.Ai.Skills`](supports/skills/Themis.Ai.Skills/README.md) for portable agent skills.

## Documentation

Browse the [Themis documentation site](https://esq0rpi0.github.io/Themis/) or start with the [documentation index](docs/README.md):

- [Package catalog and runtime support](docs/packages.md) — which package to install and what is stable vs. preview.
- [Model configuration and providers](docs/configuration.md) — local bundles, remote HTTP/gRPC, Ollama, GGUF, and Foundry.
- [Decision inference integrations](docs/inference.md) — typed schemas, batching, confidence escalation, lifecycle, and MAF.
- [GPU and accelerator support](docs/gpu-accelerator-support.md) — Windows ML, OpenVINO, CUDA, TensorRT, MIGraphX, WebGPU, QNN, and Core ML.
- [Offline evaluation (`Themis.Evaluation`)](src/Themis.Evaluation/README.md) and [Verdict CLI](tools/Themis.Verdict.Tool/README.md).
- [Agent skills](docs/agent-skills.md) — portable `SKILL.md` guides for coding agents.
- [Testing](docs/testing.md), [Logging and diagnostics](docs/logging-and-diagnostics.md), [Versioning and compatibility](docs/versioning-and-compatibility.md), [Release process](docs/release-process.md), and [Licensing](docs/licensing.md).

## Support and contributing

Found a bug or have a question? Follow the
[support-report checklist](docs/support-reporting.md) and then use the
[Themis issue tracker](https://github.com/ESQ0RPI0/Themis/issues).
For build instructions and PR expectations, read [CONTRIBUTING.md](CONTRIBUTING.md). Please report security issues privately using [SECURITY.md](https://github.com/ESQ0RPI0/Themis/blob/master/SECURITY.md).

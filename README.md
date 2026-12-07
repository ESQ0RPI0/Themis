<p align="center">
  <img src="assets/images/themis-icon.png" alt="Themis" width="112" />
</p>

# Themis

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
- Need to prepare a bundle from source files? See [ModelTools](examples/Themis.ModelTools/README.md).
- Want to evaluate a bundle against confirmed cases or run a quick smoke check? Install [`Themis Verdict`](tools/Themis.Verdict.Tool/README.md) (`dotnet tool install --global Themis.Verdict.Tool`).
- Using Copilot CLI or Claude Code? Check out [`Themis.Ai.Skills`](supports/skills/Themis.Ai.Skills/README.md) for portable agent skills.

## Documentation

Start with the [documentation index](docs/README.md) or jump straight to a guide:

- [Package catalog and runtime support](docs/packages.md) — which package to install and what is stable vs. preview.
- [Model configuration and providers](docs/configuration.md) — local bundles, remote HTTP/gRPC, Ollama, GGUF, and Foundry.
- [Decision inference integrations](docs/inference.md) — typed schemas, batching, confidence escalation, lifecycle, and MAF.
- [GPU and accelerator support](docs/gpu-accelerator-support.md) — Windows ML, OpenVINO, CUDA, TensorRT, MIGraphX, WebGPU, QNN, and Core ML.
- [Offline evaluation (`Themis.Evaluation`)](src/Themis.Evaluation/README.md) and [Verdict CLI](tools/Themis.Verdict.Tool/README.md).
- [Agent skills](docs/agent-skills.md) — portable `SKILL.md` guides for coding agents.
- [Testing](docs/testing.md), [Logging and diagnostics](docs/logging-and-diagnostics.md), [Versioning and compatibility](docs/versioning-and-compatibility.md), [Release process](docs/release-process.md), and [Licensing](docs/licensing.md).

## Support and contributing

Found a bug or have a question? Open an issue in the [Themis issue tracker](https://github.com/ESQ0RPI0/Themis/issues).
For build instructions and PR expectations, read [CONTRIBUTING.md](CONTRIBUTING.md). Please report security issues privately using [SECURITY.md](SECURITY.md).

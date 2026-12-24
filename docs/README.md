# Themis documentation

New to Themis? Start with the [main README](../README.md) for the quick overview. Everything deeper lives here.

For a searchable site with navigation, browse the
[Themis documentation website](https://esq0rpi0.github.io/Themis/).

## Guides

| What you're looking for | Guide |
| --- | --- |
| Which NuGet package to install and what's stable vs. preview | [Package catalog and runtime support](packages.md) |
| Quickly run a compatible local ONNX decision bundle | [Local ONNX quickstart](local-onnx-quickstart.md) |
| Model paths, Hugging Face downloads, and provider setup | [Model configuration and providers](configuration.md) |
| Typed schemas, batching, confidence escalation, lifecycle, and MAF | [Decision inference integrations](inference.md) |
| A runnable support triage sample (offline demo or remote Jev) | [Themis.SupportTriage sample](support-triage.md) |
| GPU/NPU providers and what has actually been validated on hardware | [GPU and accelerator support](gpu-accelerator-support.md) |
| Offline JSONL evaluation in code | [Themis.Evaluation](../src/Themis.Evaluation/README.md) |
| CLI evaluation, CI quality gates, and bundle diagnostics | [Themis Verdict](../tools/Themis.Verdict.Tool/README.md) |
| Portable coding-agent skills | [Agent skills](agent-skills.md) |
| Running tests and hardware/model integration suites | [Testing](testing.md) |
| Supported .NET targets, dependencies, and upgrades | [Versioning and compatibility](versioning-and-compatibility.md) |
| Commit directives and NuGet publishing | [Release process](release-process.md) |
| Structured logging and OpenTelemetry | [Logging and diagnostics](logging-and-diagnostics.md) |
| Troubleshooting steps and what to include in a package report | [Support reporting](support-reporting.md) |
| License terms and third-party model assets | [Licensing](licensing.md) |

## Repository layout

- `src/Themis` — default application entry point (`AddThemis`) with ONNX wired in.
- `src/Themis.Core` and `src/Themis.Common` — routing, schemas, lifecycle, escalation, and shared decision contracts.
- `src/Themis.Inference` — ONNX provider, artifact validation, and model packing.
- `src/Themis.Inference.*` — optional runtime, remote, and accelerator providers.
- `src/Themis.Evaluation` — offline evaluation engine for confirmed JSONL cases.
- `tools/Themis.Verdict.Tool` — installable `themis-verdict` CLI.
- `modules/Themis.Maf` — Microsoft Agent Framework integration.
- `supports/skills` — content-only `Themis.Ai.Skills` package and portable `SKILL.md` prompts.
- `examples/Themis.ModelTools` and `examples/Themis.ModelTools.WinML` — repository-only CLIs for packing and local diagnostics.

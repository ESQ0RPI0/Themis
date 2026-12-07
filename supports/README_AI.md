# AI support assets

This folder holds reusable, portable agent skills (`SKILL.md` + README) for coding agents working with Themis. You don't need to memorize Themis interfaces, tensor shapes, or package names — install the relevant skill and describe what you want in plain language.

## Available skills

| Skill | Use it when you want an agent to... |
| --- | --- |
| `integrate-themis` | Wire Themis into a .NET 10 app (`AddThemis`, `IDecisionSchema`, Ollama/remote/ONNX providers, escalation, lifecycle, evaluation). |
| `implement-inference-provider` | Build a custom `IDecisionInferenceProvider` or ONNX execution-provider integration. |
| `implement-model-packer` | Add a custom `IModelPacker` for a new model format or source. |
| `onnx-cpu-gpu-inference` | Diagnose, fix, and validate .NET ONNX inference across CPU and GPU providers. |
| `solution-quality` | Keep C# file layout clean and write readable, business-focused tests. |

## How to use them

Copy any skill folder under `supports/skills/prompts/` (keep the folder name and `SKILL.md` intact) into your agent's skill directory — for example `.github/skills/` or `~/.copilot/skills/` for Copilot CLI, or `.claude/skills/` / `~/.claude/skills/` for Claude Code. They are also shipped in the content-only `Themis.Ai.Skills` NuGet package.

Example prompts once installed:

- "Wire Themis into this API to route support tickets with a typed schema and add unit tests."
- "Add a provider for the model in `C:\models\support-agent` with CPU fallback."
- "This model runs on CPU but fails on GPU. Find out why and verify whether nodes actually run on the GPU."

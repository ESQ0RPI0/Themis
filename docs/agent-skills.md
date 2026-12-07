# Agent skills

Themis ships five portable agent skills for Copilot CLI, Claude Code, and compatible coding agents:

- `integrate-themis` — wire Themis into a .NET 10 application (`AddThemis`, `IDecisionSchema`, providers, escalation, lifecycle, and evaluation).
- `implement-inference-provider` — build a custom `IDecisionInferenceProvider` or ONNX execution-provider integration.
- `implement-model-packer` — implement a custom `IModelPacker` for a new model format or source.
- `onnx-cpu-gpu-inference` — diagnose, implement, and validate .NET ONNX CPU/GPU inference.
- `solution-quality` — keep C# file layout clean and write readable, business-focused tests.

## Install agent skills

Install `Themis.Ai.Skills` from NuGet, then add or copy a complete skill folder from
the package's `contentFiles/any/any/skills` directory into a location recognized
by your agent. The package does not automatically modify project files or
agent settings.

For Copilot CLI, use `copilot skill add <skill-directory>` or copy the folder
to `.github/skills`, `.claude/skills`, or `.agents/skills` in a project. For
Claude Code, copy it to `.claude/skills` in a project or `~/.claude/skills` for
user-level use. You can also copy any skill folder directly from
`supports/skills/prompts/` in this repository. See the
[`Themis.Ai.Skills` README](../supports/skills/Themis.Ai.Skills/README.md)
for the exact package-cache paths and commands.

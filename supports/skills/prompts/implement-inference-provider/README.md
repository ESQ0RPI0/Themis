# Implement an inference provider

Use this skill when you need a coding agent to build a custom Themis decision-inference provider or an ONNX Runtime execution-provider integration — from contracts and DI registration through packaging, tests, and hardware validation.

It helps the agent pick the right boundary (manifest template vs. custom ONNX contract vs. non-ONNX `IDecisionInferenceProvider`), keeps proof-of-concept adapters out of production contracts, and pairs with `implement-model-packer` and `onnx-cpu-gpu-inference`.

## How to install

Copy the entire `implement-inference-provider` folder (keeping its name and `SKILL.md` intact) into:

- **Copilot CLI**: `.github/skills/implement-inference-provider` (project) or `~/.copilot/skills/implement-inference-provider` (user)
- **Claude Code**: `.claude/skills/implement-inference-provider` (project) or `~/.claude/skills/implement-inference-provider` (user)

Also bundled in the `Themis.Ai.Skills` NuGet package.

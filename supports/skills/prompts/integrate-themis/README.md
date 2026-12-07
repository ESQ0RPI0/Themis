# Integrate Themis

Use this skill when you want a coding agent to wire Themis into a .NET 10
application. It covers choosing the right packages, defining typed decisions
with `IDecisionSchema<TSelf, TInput>`, registering local ONNX or remote/Ollama
providers, adding confidence escalation or lifecycle control when needed, and
testing the integration without needing a live model.

## How to install

Copy the entire `integrate-themis` folder (keeping the folder name and
`SKILL.md` intact) into:

- **Copilot CLI**: `.github/skills/integrate-themis` (project) or
  `~/.copilot/skills/integrate-themis` (user)
- **Claude Code**: `.claude/skills/integrate-themis` (project) or
  `~/.claude/skills/integrate-themis` (user)

It is also bundled in the `Themis.Ai.Skills` NuGet package.

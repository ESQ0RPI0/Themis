# Implement a custom `IModelPacker`

Use this skill when adding a new model format, source adapter, or bundle preparation workflow behind Themis' `IModelPacker` contract.

`SKILL.md` tells the agent to read the actual packing contracts, registry, existing packers, and tests first — without assuming your new format uses RLCD or Hugging Face. For the built-in RLCD ONNX packer, it also covers constrained manifest-template overrides and typed tensor-name defaults.

## How to install

Copy the entire `implement-model-packer` folder (keeping its name and `SKILL.md` intact) into:

- **Copilot CLI**: `.github/skills/implement-model-packer` (project) or `~/.copilot/skills/implement-model-packer` (user)
- **Claude Code**: `.claude/skills/implement-model-packer` (project) or `~/.claude/skills/implement-model-packer` (user)

Also bundled in the `Themis.Ai.Skills` NuGet package.

# Implement a custom `IModelPacker`

This transferable Copilot skill guides an agent through implementing a model
packer for Themis' `IModelPacker` contract. Use it when adding a new model
format, source repository adapter, or custom bundle preparation flow.

The skill is intentionally stored as a self-contained folder. Before
implementing a packer in this repository, read `SKILL.md`; it directs the
agent to inspect the actual packing interfaces, the existing ONNX packer,
registry, CLI, tests, and bundle contract before choosing an implementation.
It avoids assuming that a new packer should use the RLCD format or Hugging
Face as its source.
For the built-in RLCD ONNX packer, it also documents constrained manifest
template overrides, typed tensor-name defaults, and when different model
semantics require a custom adapter.

## Transfer

Copy this entire folder, keeping the directory name `implement-model-packer`,
to either:

- `%USERPROFILE%\.copilot\skills\implement-model-packer` for user-level use.
- `<target-repository>\.github\skills\implement-model-packer` for
  repository-level use.
- `%USERPROFILE%\.claude\skills\implement-model-packer` for Claude Code
  user-level use, or `<target-repository>\.claude\skills\implement-model-packer`
  for repository-level use.

The `SKILL.md` front-matter name matches the folder name. This README is
orientation; `SKILL.md` contains the actionable instructions the agent should
follow. The same folder is also distributed in the optional
`Themis.Ai.Skills` NuGet package.

# ONNX CPU/GPU inference

This transferable Copilot skill guides diagnosis, implementation, and validation
of .NET ONNX inference on CPU and GPU execution providers, including
provider-specific policies and vendor-package checks. It describes the current
Themis runtime/session boundaries and test strategy as a repository reference,
including the RLCD ONNX packer's constrained manifest-template path, while
requiring every model-specific detail to be verified before reuse. It also
covers matching output semantics to typed response contracts and keeping
one-model proof-of-concept adapters test-only until production support is
explicitly designed and validated.

## Transfer

Copy this entire folder, keeping the directory name
`onnx-cpu-gpu-inference`, to either:

- `%USERPROFILE%\.copilot\skills\onnx-cpu-gpu-inference` for user-level use.
- `<target-repository>\.github\skills\onnx-cpu-gpu-inference` for
  repository-level use.
- `%USERPROFILE%\.claude\skills\onnx-cpu-gpu-inference` for Claude Code
  user-level use, or `<target-repository>\.claude\skills\onnx-cpu-gpu-inference`
  for repository-level use.

The `SKILL.md` front-matter name matches the folder name. `SKILL.md` contains
the actionable workflow and provider-validation requirements. The same folder
is also distributed in the optional `Themis.Ai.Skills` NuGet package.

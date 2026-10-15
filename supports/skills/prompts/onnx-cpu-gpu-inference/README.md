# ONNX CPU/GPU inference

This transferable Copilot skill guides diagnosis, implementation, and validation
of .NET ONNX inference on CPU and GPU execution providers. It describes the
current Themis runtime/session boundaries and test strategy as a repository
reference, while requiring every model-specific detail to be verified before
reuse.

## Transfer

Copy this entire folder, keeping the directory name
`onnx-cpu-gpu-inference`, to either:

- `%USERPROFILE%\.copilot\skills\onnx-cpu-gpu-inference` for user-level use.
- `<target-repository>\.github\skills\onnx-cpu-gpu-inference` for
  repository-level use.

The `SKILL.md` front-matter name matches the folder name. `SKILL.md` contains
the actionable workflow and provider-validation requirements.

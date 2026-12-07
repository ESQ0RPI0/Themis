# ONNX CPU/GPU inference

Use this skill when diagnosing, fixing, or validating .NET ONNX inference across CPU and GPU/NPU execution providers.

`SKILL.md` walks the agent through tracing the request end-to-end, establishing CPU vs. accelerator baselines, checking actual ONNX Runtime profiles (so CPU fallback isn't mistaken for GPU execution), and preserving session lifecycle and typed-answer contracts.

## How to install

Copy the entire `onnx-cpu-gpu-inference` folder (keeping its name and `SKILL.md` intact) into:

- **Copilot CLI**: `.github/skills/onnx-cpu-gpu-inference` (project) or `~/.copilot/skills/onnx-cpu-gpu-inference` (user)
- **Claude Code**: `.claude/skills/onnx-cpu-gpu-inference` (project) or `~/.claude/skills/onnx-cpu-gpu-inference` (user)

Also bundled in the `Themis.Ai.Skills` NuGet package.

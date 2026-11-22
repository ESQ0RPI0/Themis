# Implement an inference provider

This transferable skill guides end-to-end custom Themis decision-inference
providers, including ONNX Runtime execution-provider policies, native package
boundaries, typed decision contracts, GPU/NPU testing, and consumer validation.
It also explains how to distinguish bundle/packer acceptance from inference
compatibility, when the built-in RLCD ONNX manifest template is sufficient, and
when a model-specific adapter or task-specific response contract is required.
It keeps model-contract proof-of-concept adapters test-only until production
support is explicitly designed and validated. The built-in packer also
supports typed, graph-validated input/output tensor-name defaults.
It complements `implement-model-packer`, which focuses on producing model
bundles, and `onnx-cpu-gpu-inference`, which focuses on ONNX execution behavior.

Copy this entire folder, keeping the directory name
`implement-inference-provider`, to a Copilot user-level
`.copilot\skills` directory or a repository-level `.github\skills` directory.
For Claude Code, copy it to the corresponding `.claude\skills` location. The
same folder is included in the optional `Themis.Ai.Skills` NuGet package.

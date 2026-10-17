# AI support assets

This folder contains reusable prompts and agent skills that help maintainers
and end users perform specialized work in Themis. Read the matching
`SKILL.md` before acting on a task it covers; the skill defines the workflow,
contract checks, implementation rules, and expected validation.

Portable skills live below `skills\prompts`. Copy an individual skill folder
to a Copilot user-level `.copilot\skills` directory or a repository-level
`.github\skills` directory to make it available in that scope. Preserve the
folder name and `SKILL.md`; the bundled `README.md` explains the skill's
purpose and transfer steps.

Available skills:

- `implement-model-packer` guides format-specific `IModelPacker` implementation.
- `implement-inference-provider` guides custom Themis inference providers, runtime registration, packaging, and validation.
- `onnx-cpu-gpu-inference` guides .NET ONNX provider/session work, including vendor execution-provider integration and CPU/GPU validation.
- `solution-quality` guides maintainable C# file layout and readable, business-focused tests.

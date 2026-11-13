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

## Quick start

After installing a skill, describe the result you want in ordinary language;
you do not need to know Themis APIs, model formats, tensor shapes, or test
project names. The agent should inspect the current workspace and use its code,
configuration, and model files to discover those details. For provider or
packer work, a local model/bundle path and desired output location are useful
when they are not already clear from the workspace. The agent should ask only
for information it cannot discover and explain why it is needed.

Examples:

- “Add a provider for the model in `C:\models\support-agent`; keep CPU fallback
  available.”
- “Prepare the model files in `C:\models\support-agent` for this application
  and save the bundle under `C:\models\prepared`.”
- “This model runs on CPU but not GPU. Find out why and verify whether the
  model actually uses the GPU.”

Available skills:

- `implement-model-packer` guides format-specific `IModelPacker` implementation.
- `implement-inference-provider` guides custom Themis inference providers, runtime registration, packaging, and validation.
- `onnx-cpu-gpu-inference` guides .NET ONNX provider/session work, including vendor execution-provider integration and CPU/GPU validation.
- `solution-quality` guides maintainable C# file layout and readable, business-focused tests.

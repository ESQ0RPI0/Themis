# Themis documentation

Start with the [main README](../README.md) for a brief introduction and quick
start. Use this index to find package-specific guidance and deeper reference
material.

## Guides

| Topic | Guide |
| --- | --- |
| Package selection and source project links | [Package catalog and runtime support](packages.md) |
| GPU/NPU integrations and validation status | [GPU and accelerator support](gpu-accelerator-support.md) |
| Model setup, providers, and bundle preparation | [Model configuration and providers](configuration.md) |
| Microsoft Agent Framework, batching, typed schemas, escalation, and provider lifecycle | [Decision inference integrations](inference.md) |
| Offline evaluation and JSONL datasets | [Themis.Evaluation](../src/Themis.Evaluation/README.md) |
| Test commands, provider conformance, and hardware/model integrations | [Testing](testing.md) |
| Framework support, compatibility, and migration | [Versioning and compatibility](versioning-and-compatibility.md) |
| NuGet release directives and publishing setup | [Release process](release-process.md) |
| Structured events and logging setup | [Logging and diagnostics](logging-and-diagnostics.md) |
| Installing portable agent skills | [Agent skills](agent-skills.md) |
| License terms and external model assets | [Licensing](licensing.md) |

## Source layout

The source projects are grouped by their role; they remain in their current
directories so project references, package layout, and build paths stay stable.

- `src/Themis` is the primary application package and ONNX composition entry point.
- `src/Themis.Core` and `src/Themis.Common` contain routing and decision contracts.
- `src/Themis.Inference` contains inference abstractions and ONNX/model-artifact
  functionality.
- `src/Themis.Inference.*` contains optional provider integrations. The package
  catalog links to the README for each project that has one.
- `modules/Themis.Maf` provides Microsoft Agent Framework integration.
- `examples/Themis.ModelTools` and `examples/Themis.ModelTools.WinML` provide
  model preparation and diagnostics tools.
- `supports/skills` contains content-only agent skills.

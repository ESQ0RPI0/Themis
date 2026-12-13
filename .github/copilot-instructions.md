# Copilot instructions

- RLCD means Reinforcement Learning for Calibrated Decisions. For prompts about RLCD research, training, or implementation, consult the primary paper (arXiv:2609.29429) and other reputable sources, cite them, and distinguish the method from Themis capabilities. Themis provides inference; it does not implement RLCD training. Do not treat RLCD as a name or alias for this repository.
- Preserve the documented .NET support matrix and package consumer contracts. Target frameworks, SDK versions, runtime requirements, and NuGet dependency versions are separate compatibility decisions.
- The authoritative Themis target-framework/SDK matrix is `.ci/support-policy.json`. Update it together with project targets, `ci.yml`, `release.yml`, tests, and consumer documentation when an approved support line changes.
- When asked to recommend a commit type, use only the release bump types `#patch`, `#minor`, or `#major`; do not suggest Conventional Commit prefixes such as `feat:`, `fix:`, or `docs:`. `[RELEASE]` is a separate optional publication directive, not a commit type.
- Use `.github/skills/themis-versioning-quality-delivery/SKILL.md` for framework/dependency assessments; reusable prompt templates are in `.github/prompts/`.
- Use `supports/skills/prompts/implement-inference-provider/SKILL.md` for custom Themis runtimes/providers, and `supports/skills/prompts/onnx-cpu-gpu-inference/SKILL.md` for ONNX execution-provider and GPU work.
- Do not raise a package's minimum target framework as an incidental dependency upgrade. Assess package assets and API/behavior changes against every supported line; record security-driven exceptions and migration impacts.
- Run `python .ci/check_support_policy.py` and `python -m unittest discover -s .ci -p 'test_*.py' -v` after changing framework, SDK, or release policy.
- Run the model-independent .NET tests and package validation for the targets affected by a change. State which integration tests were excluded and why.
- Update the README/support policy and changelog when consumer compatibility, prerequisites, support status, or release behavior changes.
- Never claim a framework or package combination is supported without successful validation on that combination. Preview SDK results are not stable-release support evidence.
- Preserve meaningful .NET exception contracts, including argument-validation, cancellation, transport, serialization, unsupported-operation, and invalid-data exceptions; do not wrap framework- or provider-originated exceptions in a Themis exception merely for consistency.
- Use `ThemisException` (a subtype of `InvalidOperationException`) for invalid-operation failures raised by Themis, and use `ThemisConfigurationException` or `ThemisMappingException` when those caller-actionable categories apply. Add further subtypes only for stable Themis-owned failure categories.
- When adding context to an existing exception, retain it as `InnerException`; do not wrap cancellation exceptions. At a handling boundary, log actionable operation context once and rethrow unchanged with `throw;` when propagation is intended; avoid duplicate logging and loss of the original exception or stack.
- Keep per-item batch failures as their original exceptions in result objects. If an exception contract intentionally changes, update affected tests, examples, and consumer-facing documentation together.

# Copilot instructions

- RLCD means Reinforcement Learning for Calibrated Decisions. For prompts about RLCD research, training, or implementation, consult the primary paper (arXiv:2609.29429) and other reputable sources, cite them, and distinguish the method from Themis capabilities. Themis provides inference; it does not implement RLCD training. Do not treat RLCD as a name or alias for this repository.
- Preserve the documented .NET support matrix and package consumer contracts. Target frameworks, SDK versions, runtime requirements, and NuGet dependency versions are separate compatibility decisions.
- The authoritative Themis target-framework/SDK matrix is `.ci/support-policy.json`. Update it together with project targets, `ci.yml`, `release.yml`, tests, and consumer documentation when an approved support line changes.
- Use `.github/skills/themis-versioning-quality-delivery/SKILL.md` for framework/dependency assessments; reusable prompt templates are in `.github/prompts/`.
- Use `supports/skills/prompts/implement-inference-provider/SKILL.md` for custom Themis runtimes/providers, and `supports/skills/prompts/onnx-cpu-gpu-inference/SKILL.md` for ONNX execution-provider and GPU work.
- Do not raise a package's minimum target framework as an incidental dependency upgrade. Assess package assets and API/behavior changes against every supported line; record security-driven exceptions and migration impacts.
- Run `python .ci/check_support_policy.py` and `python -m unittest discover -s .ci -p 'test_*.py' -v` after changing framework, SDK, or release policy.
- Run the model-independent .NET tests and package validation for the targets affected by a change. State which integration tests were excluded and why.
- Update the README/support policy and changelog when consumer compatibility, prerequisites, support status, or release behavior changes.
- Never claim a framework or package combination is supported without successful validation on that combination. Preview SDK results are not stable-release support evidence.

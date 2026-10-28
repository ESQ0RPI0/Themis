---
applyTo: "**/*.csproj, **/Directory.Build.*, .ci/**, .github/workflows/**, README.md, changelog.md"
description: "Preserve Themis framework compatibility and keep quality, release, and consumer documentation aligned."
---

- Read `.ci/support-policy.json` before changing project target frameworks or SDK setup. It is the authoritative list of approved Themis target frameworks.
- Update policy, project files, CI/release SDK setup, tests, and consumer documentation together when an approved framework line changes.
- Do not treat .NET 11 as supported until it is explicitly approved and validated; distinguish preview/RC experiments from stable support.
- Do not upgrade a dependency in a way that silently raises the minimum framework of a supported package. Document package requirements, alternatives, and consumer impact.
- Keep `Directory.Build.targets` package metadata/shared release version distinct from per-project dependency versions and target frameworks.
- Preserve the existing release directive behavior unless a reviewed change requires otherwise.
- Use the repository `themis-versioning-quality-delivery` skill or the reusable `dotnet-versioning-quality-delivery` skill for a focused assessment.
- For relevant changes, run `python .ci/check_support_policy.py`, `python -m unittest discover -s .ci -p 'test_*.py' -v`, the model-independent .NET tests, and package/consumer checks for affected targets.
- Update the README and changelog for changes to support status, compatibility, requirements, migration, or published release behavior.

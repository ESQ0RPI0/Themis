---
name: themis-versioning-quality-delivery
description: Assess and evolve Themis' .NET framework support, dependency versions, quality gates, releases, and consumer compatibility without silently dropping supported lines.
user-invocable: true
---

## Purpose

Use this skill for Themis changes involving target frameworks, NuGet dependency upgrades, CI quality gates, package releases, compatibility claims, or consumer-facing migration guidance. Keep Themis' existing consumer support intact unless an explicit policy decision approves a change.

## Input Contract

Users may ask in plain language, for example, “Can we upgrade this package
without dropping older consumers?” They do not need to know the target
framework, SDK, or package compatibility terms. Inspect the actual project
files, `.ci/support-policy.json`, `.github/workflows`, tests,
`Directory.Build.targets`, `changelog.md`, and README before making a claim.
Ask only for a missing compatibility decision that cannot be established from
the repository and would change the recommendation.

## Output Contract

Return the current and proposed support matrix, compatibility evidence, risks and consumer impact, exact validation results, and the minimal related changes to project targets, automation, and documentation.

## Themis Support Baseline

- The currently approved target frameworks are `net10.0` and `net10.0-windows10.0.18362.0`, as recorded in `.ci/support-policy.json`.
- The CI and release workflows currently install the .NET 10 SDK. The Windows-specific target must continue to build on a Windows runner.
- `net11.0` is not currently an approved target or published support claim. Assess it as a candidate; do not add it to the support matrix until the required package, test, workflow, artifact, and consumer checks pass and a policy decision is documented.
- Project package versions are mostly declared directly in project files. `Directory.Build.targets` provides shared NuGet package metadata and the common package release version; do not mistake that package version for a framework or dependency version.
- Releases process `#patch`, `#minor`, `#major`, and `[RELEASE]` commit directives. Preserve that behavior unless the request explicitly changes release policy.

## Rules

1. Before framework or package changes, run `python .ci/check_support_policy.py` and inspect the policy file and relevant projects.
2. Keep framework support separate from SDK selection, NuGet package versioning, and the shared product package version.
3. Do not remove or silently upgrade the minimum supported framework as a side effect of dependency changes. If a dependency requires a higher TFM, identify the exact packages and affected projects and propose a policy decision.
4. Assess direct and transitive package assets, API availability, platform constraints, and security/advisory context for every supported target.
5. Do not claim `net11.0` support based only on a build with an SDK preview/RC or on the assumption that a package targeting an earlier framework is compatible. Validate a consumer restore/build/test on the proposed target and document preview status.
6. Keep project target frameworks, `.ci/support-policy.json`, CI/release SDK setup, tests, package assets, README, and changelog consistent.
7. Build/test all supported targets, preserve Windows runner coverage for Windows ML, inspect packed artifacts, and run consumer-style package validation where possible.
8. Report test failures and exclusions explicitly. Do not silently skip failing or unsupported checks.
9. Preserve the existing shared-version and release-directive behavior unless a reviewed change is requested.

## Resources

- Use [framework support assessment](../../prompts/assess-framework-support.prompt.md) before adopting another target.
- Use [release readiness review](../../prompts/review-release-readiness.prompt.md) before publishing a package or compatibility claim.

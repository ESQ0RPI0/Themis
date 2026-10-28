---
description: Review Themis' compatibility, quality, package, and documentation evidence before release.
---

# Review Themis Release Readiness

Review the pending Themis release, dependency upgrade, or compatibility announcement.

## Work

1. Check project/package versions, target frameworks, `.ci/support-policy.json`, dependency changes, `changelog.md`, and consumer-facing README guidance.
2. Confirm CI installs the SDKs required by the support matrix and builds/tests each target on an appropriate runner.
3. Review test exclusions and results, package contents/TFM assets, and consumer restore/build evidence for each claimed target.
4. Check release directives and confirm the published package version and release notes match the intended change.
5. Treat missing evidence as a blocker; do not infer success from workflow configuration alone.

## Response

Return a concise table with `Check`, `Result`, and `Evidence`, then list blockers and recommend `Ready`, `Not ready`, or `Ready with documented limitations`.

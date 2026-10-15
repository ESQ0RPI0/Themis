---
description: Assess a proposed .NET target framework against Themis' support policy and compatibility evidence.
---

# Assess Themis Framework Support

Assess the requested target-framework or support-line change from the repository evidence.

## Inputs

- Proposed target or support change: `<describe>`
- Consumer constraints: `<describe or unknown>`

## Work

1. Read `.ci/support-policy.json`, every affected project file, dependency declarations, CI/release workflows, tests, and package documentation.
2. Report the currently approved support lines separately from proposed candidates.
3. For each affected package and target, check framework assets, API availability, transitive requirements, OS requirements, and test coverage.
4. Do not edit files or promise a new target unless explicitly requested and the compatibility evidence is sufficient.

## Response

Return a matrix of framework, status, SDK/runtime evidence, dependency compatibility, test coverage, and consumer impact. Identify gaps and the exact work required before the line can be declared supported. Treat preview SDK results as preview-only.

---
name: solution-quality
description: Apply SOLID, KISS, DRY, and YAGNI with discoverable C# file layout and readable, business-focused tests when reviewing or changing the Themis solution.
user-invocable: true
---

# Solution Quality

## Purpose

Keep Themis code straightforward to navigate and maintain, and make tests communicate the behavior that users and callers rely on.

## Input Contract

- A requested feature, refactor, test improvement, or solution-level review,
  described in the user's own terms.
- The affected projects and any applicable repository or user-level coding and test instructions.

Do not require the user to identify project boundaries, classes, or test
framework details. Inspect the solution and translate the requested behavior
into the smallest relevant change. Ask for clarification only when competing
interpretations would produce materially different behavior.

## Output Contract

- Changes that follow existing project structure and preserve behavior unless a behavior change is explicitly requested.
- Tests whose names and setup make the scenario and expected outcome apparent.
- A concise account of validation and any remaining out-of-scope findings.

Describe the change and validation in terms of user-visible behavior first;
include implementation details only when they help the user decide what to do.

## Rules

1. Apply SOLID, KISS, DRY, and YAGNI to verified requirements. Prefer a small, direct design over speculative abstractions, and do not merge flows whose contracts or lifecycles differ.
2. Put each authored top-level class in its own C# file named for that class. Put the file in the existing folder that best matches its responsibility; create a focused folder when no suitable location exists. Do not split nested implementation types or generated code solely to satisfy this rule.
3. Make business-logic tests use plausible scenarios and realistic inputs rather than trivial boundary-level values as their only coverage. For choice and score decisions, provide at least four meaningful alternatives or levels when the model contract supports them. Integration tests must honor the actual bundle's option limit; cover larger option sets in model-independent tests when a pinned model has a narrower contract.
4. Make decision-routing and application scenarios read as user-facing tasks or decisions. Use descriptive test and helper names so the behavior is understandable without tracing low-level setup.
5. Structure each test using Arrange, Act, and Assert, with a blank line between sections. Keep telemetry, metrics, activity listeners, and repetitive infrastructure setup behind small, readable test-support helpers where that improves clarity.
6. Avoid abstractions that hide the behavior under test or make a local scenario harder to understand. Reuse test support only when it provides a clear shared vocabulary or removes noisy mechanics.
7. When renaming types for discoverability, use names that identify their Themis domain and responsibility, update all references and documentation, and call out any public API compatibility impact.
8. Run the narrowest relevant tests first, then broader solution validation when cross-project changes warrant it. Fix regressions introduced by the change; do not expand scope to unrelated findings without direction.

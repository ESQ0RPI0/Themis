# Framework Support and Dependency Compatibility

## Current Themis support matrix

The machine-readable support matrix is `.ci/support-policy.json`. It currently approves:

| Target framework | Status | CI/release SDK |
| --- | --- | --- |
| `net10.0` | Supported | .NET 10 SDK |
| `net10.0-windows10.0.18362.0` | Supported for Windows-specific components | .NET 10 SDK |

Themis does not currently declare or claim a `net11.0` target. A later .NET runtime may be able to consume a package built for an earlier target, but that is not a substitute for Themis validating and documenting the consumer scenario. Treat `net11.0` as a candidate until the compatibility assessment and acceptance gates below are complete.

## Support policy

- Support only stable .NET releases that have been deliberately assessed and recorded in the matrix. Preview and release-candidate builds are evaluation evidence, not a stable support commitment.
- Keep an existing supported target while it remains within the upstream support period and Themis can maintain compatible dependencies and quality coverage. Review exceptions explicitly when upstream support or customer constraints require a different lifecycle.
- Do not raise the minimum target framework of a supported package merely because a newer dependency release requires it. First investigate compatible dependency versions or alternatives; if the minimum must change, record the decision, migration impact, and transition plan before release.
- Keep target framework support, SDK selection, NuGet dependency versions, and Themis' shared package release version distinct. A package version bump does not itself change the support matrix.
- Make dependency updates evidence-driven. Review package release notes and advisories, package target assets, transitive requirements, API/behavior changes, and impact on every supported line. Expedite security fixes while making any compatibility trade-off explicit.

## Adding a support line

Before claiming support for a new target:

1. Confirm stable framework availability and define the intended support status and consumer scenarios.
2. Assess every shipped project and direct/transitive dependency for target assets, API availability, platform requirements, and runtime behavior.
3. Build and run relevant deterministic tests on the new target while preserving tests for all existing supported targets. Use compatible runners for platform-specific targets.
4. Pack the NuGet packages, inspect their target assets, and restore/build a small consumer against every claimed target. Test public APIs and documented examples.
5. Update `.ci/support-policy.json`, project target frameworks, CI and release SDK configuration, automated checks, support documentation, changelog, and migration guidance together.
6. Make the support decision explicit in the pull request. Do not list an unvalidated target as supported.

The policy checker rejects project TFMs absent from `.ci/support-policy.json`, stale matrix entries, and SDK setup that does not match the policy. Run:

```powershell
python .ci/check_support_policy.py
python -m unittest discover -s .ci -p 'test_*.py' -v
```

## Major-version migration

The 2.0.0 major removes deprecated compatibility facades and aliases. GGUF
applications must reference `Themis.Inference.Gguf` directly and use the
`Themis.Inference.Gguf.Runtime` types and registration methods. The old
`Themis.Inference.Gguf` facade namespace types, the GGUF registration methods
on `Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions`, and
the `laya-onnx` / `laya-gguf` packer keys are removed. Use
`AddThemisRlcdGgufDecisionInference()`, `AddThemisRlcdGgufModelPacker()`,
`rlcd-onnx`, and `rlcd-gguf` instead.

Migrate ONNX RLCD manifests from `contractType: "laya-v1"` and
`layaModelContract` to `contractType: "rlcd-v1"` and `rlcdModelContract`.
Repack GGUF bundles so they contain `rlcd-gguf-manifest.json`; the loader no
longer accepts `laya-gguf-manifest.json`. Rename configuration from
`THEMIS_LAYA_GGUF_MODEL_PATH` / `THEMIS_LAYA_GGUF_ENDPOINT` to
`THEMIS_RLCD_GGUF_MODEL_PATH` / `THEMIS_RLCD_GGUF_ENDPOINT`.

`Themis.Inference` no longer depends on the optional GGUF package transitively.
Consumers using GGUF functionality must add `Themis.Inference.Gguf`
explicitly. The supported .NET target frameworks are unchanged.

## Quality and release expectations

For compatibility-sensitive changes, CI must build all supported targets, run the applicable model-independent tests, retain relevant platform-specific coverage, and test packed package assets where feasible. Report skipped integration tests and any unavailable target/runtime explicitly. Keep vulnerability auditing enabled and treat unresolved high-impact advisories as a release decision.

Update the README and changelog with supported frameworks, prerequisites, package/dependency compatibility changes, breaking behavior, and migration steps. Preserve the existing shared package version and release-directive semantics unless a reviewed release-policy change says otherwise.

## Next major release

The next major release removes Themis-owned conversational generation APIs,
including `IInferenceProvider`, the llama.cpp chat adapter, and `AddThemisMaf`.
Use a dedicated chat package for generation. Keep typed RLCD decisions on
`IDecisionInferenceProvider`; use `AddThemisDecisionMaf` for decision requests
through `IChatClient`, or `AddThemisDecisionMafProxy` to constrain a host chat
client to Themis' typed decision contract.
Use `AddThemisDecisionAIAgent` when the host requires the native Microsoft
Agent Framework `AIAgent` abstraction. It adds that keyed contract without
replacing the existing `IChatClient` or `AIFunction` integrations.

The framework-owned decision context moves to the `extras.themis` namespace;
update consumers that inspect this context. Default GGUF bundle and test-model
directories move under `%LOCALAPPDATA%\Themis`; move existing local bundles
to the corresponding directory or configure `THEMIS_RLCD_GGUF_MODEL_PATH` to
use their current location. When extras are present, ONNX and RLCD GGUF inputs
use a state/extras envelope; previous results remain nested under
`extras.themis.currentResults`.

## Package migration

Package IDs, .NET namespaces, public symbols, and model-path environment
variables differ between earlier releases and the current packages. Previously
published package IDs remain separate NuGet packages. See the
[major-version migration notes](#major-version-migration) for removed
compatibility APIs and data formats. The framework-owned decision context is
serialized under `extras.themis`; consumers that inspect the framework
namespace must use this key.

The native `Themis.Maf` `AIAgent` adapter adds `Microsoft.Agents.AI.Abstractions`
1.29.0 and upgrades `Microsoft.Extensions.AI.Abstractions` from 10.11.0 to
11.1.0 without changing the `net10.0` target. Microsoft.Extensions.AI 11 adds
its own `DecisionRequest` and `DecisionResponse` names; consumers importing
both Microsoft.Extensions.AI and Themis request/response namespaces should
alias or fully qualify the Themis types.

---
name: integrate-themis
description: "Integrate Themis typed decision inference into a .NET 10 application, including package selection, DI registration, IDecisionSchema, providers, escalation, lifecycle, and offline evaluation."
user-invocable: true
---

# Integrate Themis into a .NET application

## Purpose

Wire Themis into a consumer .NET application so the application receives typed,
structured decisions (`ChoiceAnswer`, `ScoreAnswer`, `NoulAnswer`) instead of
parsing free-form model text. Keep the setup minimal, match the provider to the
user's actual runtime, and verify the integration with focused tests.

## Input contract

Start from the user's goal in ordinary terms (for example, routing support
tickets, triaging alerts, scoring candidates, or evaluating a model bundle).
Inspect the target .NET project, `.csproj` files, `Program.cs` / DI setup,
configuration, and any local model bundles before asking questions.

Ask only for details that cannot be discovered from the workspace and would
change the implementation:

- Which inference backend the application will call (local ONNX bundle, Ollama
  System One, remote HTTP/gRPC/System One/Jev service, Foundry, RLCD GGUF, or
  an in-memory fake for development/tests).
- The local bundle path or service endpoint/environment variable when not
  already configured.

Do not ask the user to name Themis packages, interfaces, or answer types.

## Package selection

Choose the smallest set of packages that fits the target backend:

- **Local ONNX bundle (default)**: install `Themis` and register with
  `services.AddThemis(...)`.
- **Non-ONNX provider (Ollama, remote HTTP/gRPC/System One/Jev, Foundry, GGUF,
  or custom `IDecisionInferenceProvider`)**: install `Themis.Core` plus the
  chosen provider package and register with `services.AddThemisDecisionRouter(...)`
  so ONNX Runtime and tokenizer packages are not pulled in unnecessarily.
- **Offline evaluation in code**: add `Themis.Evaluation`.
- **CLI evaluation & bundle diagnostics**: install `Themis.Verdict.Tool`
  (`dotnet tool install --global Themis.Verdict.Tool` or repository-local tool
  manifest).

Do not add optional hardware accelerator packages (`Themis.Inference.Cuda`,
`OpenVINO`, `QNN`, `TensorRT`, `MIGraphX`, `WebGpu`, `CoreML`) unless the user
explicitly targets that hardware and understands their hardware-validation
status.

## Required workflow

1. **Model the decision with `IDecisionSchema<TSelf, TInput>`** for fixed
   question sets. Keep the input record small and domain-focused, define typed
   `QuestionDefinition` entries (`Choice`, `Score`, `Noul`), and map answers
   with `response.GetRequiredAnswer<TAnswer>(key)`. Use `DecisionRequest`
   directly only when questions are constructed dynamically at runtime.
2. **Register the router and provider at the composition root.**
   - For local ONNX, configure `ModelBundleDirectory` (absolute path) or
     `Model` + `THEMIS_MODEL_PATH`, never both. Keep `PackOnMissingManifest`
     and `AllowModelDownloads` disabled unless explicitly requested.
   - For keyed multi-provider setups, register each provider with an explicit
     key and select it via `DecisionSchemaContext<TInput>.ProviderKey` or
     `RouteRequest`.
   - Never hardcode secrets or API keys in source code; read credentials from
     environment variables or the host's secret manager.
3. **Add operational controls only when needed.**
   - **Confidence escalation**: register primary and fallback providers under
     keys and compose them with `AddThemisConfidenceEscalationProvider` with
     explicit per-question thresholds.
   - **Local provider lifecycle**: use `AddThemisDecisionProviderLifecycle`
     (or keyed variant) when the host needs explicit `StartAsync`, `WarmupAsync`,
     or graceful `RetireAsync` draining.
   - **Telemetry**: wire OpenTelemetry to the `Themis.DecisionInference`
     activity source and meter without logging sensitive request payloads.
4. **Verify before finishing.**
   - Add a fast, model-independent unit test using a stub
     `IDecisionInferenceProvider` to verify schema mapping, missing/wrong-kind
     answer handling (`ThemisMappingException`), and application business rules.
   - When a local ONNX bundle is available, validate it with
     `themis-verdict diagnose bundle --bundle <path>` and evaluate confirmed
     cases with `themis-verdict evaluate decision --bundle <path> --dataset <jsonl>`.
   - Preserve meaningful .NET exception types; do not swallow cancellation or
     wrap framework/provider exceptions unnecessarily.

## Output contract

Deliver the package references, DI registration, typed decision schema or
request wiring, and focused unit tests. Report what was verified (build, unit
tests, and any Verdict diagnostics) and clearly note any prerequisites the host
must supply (bundle path, environment variables, or external server).

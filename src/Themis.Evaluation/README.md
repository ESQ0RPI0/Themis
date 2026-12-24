# Themis.Evaluation

Before trusting a model with real traffic, you want to know how often it gets your actual cases right — and whether its confidence scores mean anything. `Themis.Evaluation` replays versioned JSONL datasets of confirmed outcomes against any `IDecisionInferenceProvider`, offline by default. Nothing is uploaded, retained, or routed behind your back.

## Dataset format

Each non-empty line in a JSONL file is a `DecisionEvaluationCase` (`version: 1`) containing:

- `state`, `centralQuestion`, `questions`, and human-confirmed `confirmedAnswers`
- Optional `task`, `lang`, and `extras` (forwarded with the request) plus descriptive `metadata`

Use `DecisionEvaluationCase.Create<TState>` or `DecisionEvaluationJsonl.ReadAsync` so you don't have to build `JsonElement` objects by hand. `Create<TState>` accepts `JsonSerializerDefaults.General`, `.Web`, or a custom `IJsonWrapper`.
Use `DecisionEvaluationJsonl.PreflightAsync` to validate every non-empty line
and receive a privacy-safe aggregate report before selecting or loading an
inference provider. It summarizes valid/invalid records, question kinds,
missing required values, and class frequencies without exposing state,
question identifiers, or confirmed-label contents.

## Metrics and coverage

Each report includes per-question accuracy, confusion counts, probability-based Brier score and expected calibration error (ECE) where supported, confidence coverage/review counts, latency percentiles (`p50`/`p95`), throughput, token usage, and failures.

**Use `EvaluateWithQualityAsync` for automation decisions:**

- `EvaluateAsync` (legacy) counts any *confident* answer as covered — even if it was wrong — and reports accuracy separately.
- `EvaluateWithQualityAsync` adds `CorrectnessAwareCoverage` and `CorrectnessAwareReviewCount`, excluding wrong, invalid, failed, or below-threshold answers without breaking the legacy report shape.

Missing or wrong-kind answers count as both failures and review items. Provider selection always belongs to the caller — pass the provider and model explicitly to `DecisionEvaluationRunner`.

## Prefer a CLI for local ONNX bundles?

Install [`Themis Verdict`](https://github.com/ESQ0RPI0/Themis/blob/master/tools/Themis.Verdict.Tool/README.md):

```powershell
dotnet tool install --global Themis.Verdict.Tool
```

Verdict wraps `Themis.Evaluation` for local ONNX bundles and adds CI quality-gate flags (`--min-accuracy`, `--min-coverage`, `--max-failures`). For non-ONNX providers, call `DecisionEvaluationRunner` directly from your app or test suite.
`themis-verdict evaluate preflight --dataset <path>` runs the dataset checks
without a bundle or provider.

> **Reality check**: Evaluation results only describe the dataset you ran. Synthetic fixtures are great for checking formats and metrics; they are not proof of real-world model quality.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

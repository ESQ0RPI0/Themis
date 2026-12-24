<p align="center">
  <img src="https://raw.githubusercontent.com/ESQ0RPI0/Themis/master/assets/images/themis-verdict-icon.png" alt="Themis Verdict" width="96" />
</p>

# Themis Verdict

**Verdict** (`themis-verdict`) is Themis' installable .NET 10 CLI for checking local ONNX bundles and evaluating decision quality against confirmed outcomes — locally, offline, and ready to drop into CI.

## Install

Install globally:

```powershell
dotnet tool install --global Themis.Verdict.Tool
```

Or pin it in a repository-local tool manifest (invoke commands with `dotnet tool run themis-verdict -- ...`):

```powershell
dotnet new tool-manifest
dotnet tool install Themis.Verdict.Tool
```

Check your installed version anytime with `themis-verdict --version`.

## Quick smoke check (`diagnose bundle`)

Verify that a prepared ONNX bundle loads cleanly and returns valid `choice`, `score`, and `noul` answers:

```powershell
themis-verdict diagnose bundle --bundle .\models\support-triage
```

This is a fast sanity check for bundle structure and inference wiring — not a model-quality benchmark.
When a bundle directory, manifest artifact, explicit model ID, or required
execution provider is unavailable, the command prints the next corrective
check while retaining the original failure for diagnostics.

## Preflight a dataset (`evaluate preflight`)

Validate and summarize a JSONL dataset before loading a model:

```powershell
themis-verdict evaluate preflight --dataset .\data\confirmed-cases.jsonl
```

The JSON report includes non-empty record totals, line-numbered sanitized
errors, question-kind counts, missing required-value counts, and anonymized
per-question class frequencies. Question keys and class labels are replaced
with stable anonymous identifiers; state, confirmed labels, and raw record
values are not printed. This command never opens an ONNX bundle or creates a
provider.

## Evaluate against confirmed cases (`evaluate decision`)

Prepare a JSONL dataset (one version 1 case per line with `state`, `centralQuestion`, `questions`, and `confirmedAnswers`). See the
[synthetic example dataset](https://github.com/ESQ0RPI0/Themis/blob/master/examples/Themis.ModelTools/evaluation.synthetic.jsonl)
for the exact shape. It contains 100 privacy-safe synthetic cases across support
routing, incident severity, and security review. Use it to try the workflow and
validate data plumbing, then replace it with reviewed outcomes from your own
workload; synthetic results are not evidence of real-world model quality.

```powershell
themis-verdict evaluate decision `
  --bundle .\models\support-triage `
  --dataset .\data\confirmed-cases.jsonl `
  --threshold 0.75 `
  --report .\out\evaluation-report.json
```

The summary reports accuracy, Brier score, expected calibration error (ECE), latency (`p50`/`p95`), throughput, confidence coverage, and **correctness-aware coverage** (which excludes confident wrong answers). Omit `--report` to print both the summary and full JSON report to stdout.

## CI quality gates

Add optional thresholds to fail a build when model quality regresses:

```powershell
themis-verdict evaluate decision `
  --bundle .\models\support-triage `
  --dataset .\data\confirmed-cases.jsonl `
  --threshold 0.75 `
  --min-accuracy 0.85 `
  --min-coverage 0.70 `
  --max-failures 0
```

- `--min-accuracy <0..1>` — fails if any evaluated question drops below this accuracy.
- `--min-coverage <0..1>` — fails if `correctnessAwareCoverage` drops below this value.
- `--max-failures <n>` — fails if provider or mapping failures exceed `n`.

### Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Success (all configured gates passed) |
| `1` | Runtime, bundle, dataset, preflight, or inference error |
| `2` | Invalid command or CLI usage |
| `3` | Evaluation completed, but one or more CI quality gates failed |
| `130` | Cancelled (`Ctrl+C`) |

## Scope and limits

- Requires the .NET 10 runtime and a prepared Themis ONNX bundle (`--model` optionally overrides the manifest `modelId`; default `--threshold` is `0.5`).
- `evaluate preflight` does not require a bundle, model path, or ONNX runtime.
- Built-in commands run local ONNX only and never send data over the network. To evaluate Ollama, remote HTTP/gRPC, or custom providers, use `Themis.Evaluation` directly in code.
- Evaluation metrics only describe the dataset you supplied — synthetic fixtures validate format and plumbing, not real-world accuracy.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).

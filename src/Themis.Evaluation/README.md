# Themis.Evaluation

`Themis.Evaluation` replays explicitly selected decision providers against
confirmed, versioned JSONL cases. Evaluation is offline by default; the package
does not upload state, retain cases, or select a live provider.

Each non-empty JSONL line is a `DecisionEvaluationCase` with `version: 1`,
`state`, `centralQuestion`, `questions`, `confirmedAnswers`, and optional
`metadata`. Confirmed answers are the ground truth. Reports include per-question
accuracy and confusion counts, probability-based Brier scores and expected
calibration error where supported, configurable confidence coverage/review
counts, latency percentiles, throughput, usage, and provider failures.

Legacy `DecisionEvaluationRunner.EvaluateAsync` preserves `Coverage` as
confidence-qualified response coverage: valid, confident wrong answers still
count as covered, and correctness is reported separately by per-question
accuracy. Use `EvaluateWithQualityAsync` when automation decisions require
correctness-aware coverage. Its `CorrectnessAwareCoverage` excludes wrong,
invalid, failed, or below-threshold answers without changing the legacy report
or its serialized fields.

Evaluation cases can include `task`, `lang`, and `extras`; those values are
forwarded to the provider as part of the decision request. `metadata` is
descriptive only. Use `DecisionEvaluationCase.Create<TState>` or the JSONL
reader so application state does not need to be manually converted to a
`JsonElement`. `Create<TState>` can use `JsonSerializerDefaults.General` or
`.Web`, or an application-provided `IJsonWrapper`. The runner requires an
explicit provider and model; provider keys are not part of a case because
provider selection belongs to the caller.
Missing or wrong-kind answers are counted as failures and review items.

The installable `Themis.Verdict.Tool` command-line tool evaluates and diagnoses
local ONNX bundles; install it with
`dotnet tool install --global Themis.Verdict.Tool`. It requires the .NET 10
runtime. See the [Verdict guide](../../tools/Themis.Verdict.Tool/README.md)
for its `evaluate decision` command. Applications evaluating another provider
can call `DecisionEvaluationRunner` directly with their registered provider.
The ModelTools synthetic fixture includes multiple routing examples plus score
and noul cases. Synthetic fixtures verify input formats and metric behavior;
results from a dataset describe only that dataset and are not a general
model-quality claim.

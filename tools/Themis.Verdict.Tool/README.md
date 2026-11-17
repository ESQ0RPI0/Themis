# Themis Verdict

Verdict is Themis' installable .NET command-line utility for decision
evaluation, bundle diagnostics, and related operational commands. Its commands
are grouped by task so new built-in capabilities can be added without turning
the tool into a collection of unrelated executables. The current commands use
local ONNX bundles and do not send evaluation data to a service.

After publication, install it globally:

```powershell
dotnet tool install --global Themis.Verdict.Tool
```

Or install it in a repository-local tool manifest:

```powershell
dotnet new tool-manifest
dotnet tool install Themis.Verdict.Tool
```

Prepare a JSONL dataset with one version 1 evaluation case per line. Each case
contains the inference `state`, `centralQuestion`, typed `questions`, and
human-confirmed `confirmedAnswers`. The repository's
[synthetic dataset](https://github.com/ESQ0RPI0/Themis/blob/master/examples/Themis.ModelTools/evaluation.synthetic.jsonl)
shows choice, score, and noul examples. Replace those synthetic examples with
representative, reviewed outcomes from your own workload.

Run a confirmed-outcome evaluation:

```powershell
themis-verdict evaluate decision `
  --bundle .\models\support-triage `
  --dataset .\data\confirmed-cases.jsonl `
  --threshold 0.75 `
  --report .\out\evaluation-report.json
```

For a quick bundle and inference diagnostic, run:

```powershell
themis-verdict diagnose bundle --bundle .\models\support-triage
```

This validates the bundle artifacts and runs one typed inference request,
checking that choice, score, and noul answers are returned. It is a smoke
diagnostic, not a model-quality evaluation.

For a repository-local installation, invoke the same command with
`dotnet tool run themis-verdict --` before `evaluate` or `diagnose`.

The bundle must be a prepared Themis ONNX bundle. `--model` optionally
overrides the model identifier in its manifest. The default threshold is `0.5`.
If `--report` is omitted, the tool writes the human-readable summary and full
JSON report to standard output. Reports include accuracy/confusion counts,
probability-based Brier scores and expected calibration error where supported,
confidence-based coverage/review counts, latency, throughput, usage, and
failures.

The tool requires the .NET 10 runtime. Its current built-in commands directly
create the ONNX provider; applications evaluating or diagnosing other
providers can use Themis' APIs and pass their own
`IDecisionInferenceProvider`. Command handlers are currently internal; no
third-party CLI plugin contract is promised.

Evaluation results characterize only the supplied dataset. Synthetic fixtures
help check input formats and metric behavior; they do not establish general
model accuracy or calibration.

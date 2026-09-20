# Transformers ONNX exporter

This tool exports either a standard Transformers sequence-classification
checkpoint or an official Laya checkpoint to an ONNX graph and creates an Rldc
bundle. It does not claim that every Hugging Face repository is executable by
Rldc: custom architectures and models with non-standard output contracts need
their own adapter.

The export boundary follows the Hugging Face Transformers serialization
workflow: an explicit wrapper, named inputs and outputs, an opset, and dynamic
axes are supplied to PyTorch ONNX export. The generic `transformers.onnx`
command is not used because Laya has a custom `forward` signature and
marker-based inputs that are not represented by a built-in Transformers
`OnnxConfig`.

## Setup

```powershell
python -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r tools\laya-onnx-export\requirements.txt
```

## Export

```powershell
python tools\laya-onnx-export\export_laya_onnx.py `
  --repo-id convaiinnovations/laya `
  --adapter laya `
  --revision main `
  --output .\artifacts\laya-onnx `
  --device cpu
```

For a repository containing multiple checkpoints, select a subfolder:

```powershell
python tools\laya-onnx-export\export_laya_onnx.py `
  --repo-id convaiinnovations/laya `
  --subfolder typed-decisions `
  --output .\artifacts\laya-typed-onnx `
  --device cpu
```

The exporter emits a model with the Laya tensor contract:

```text
input_ids, attention_mask, marker_pos, marker_mask, qtype
    -> decision_logits, action_logits
```

For a standard `AutoModelForSequenceClassification` checkpoint:

```powershell
python tools\laya-onnx-export\export_laya_onnx.py `
  --repo-id <owner>/<repository> `
  --adapter transformers `
  --output .\artifacts\transformers-onnx `
  --device cpu
```

The generic adapter emits the
`transformers-sequence-classification-v1` contract and maps its classification
logits to Rldc choice, score, or noul questions when the declared criteria
width matches the model's `num_labels`. It intentionally rejects custom
architectures rather than exporting a graph that Rldc cannot interpret. For
example, `heman10x/openJev-verdict-2.0` declares a custom `GLiClassModel`, so
it requires a dedicated GLiClass adapter; it is not a standard
`AutoModelForSequenceClassification` checkpoint.

## Parity validation

Run this before publishing the generated bundle:

```powershell
python tools\laya-onnx-export\validate_parity.py `
  --bundle .\artifacts\laya-onnx `
  --repo-id convaiinnovations/laya `
  --revision main `
  --device cpu
```

The validator compares the official Python model and ONNX Runtime on the same
encoded tensor fixtures. A successful export can then be published to a
versioned Hugging Face repository and referenced by an immutable commit in
`RldcOptions.HuggingFaceRevision`.

The tool intentionally fails when the installed Laya package does not expose
the expected tensor model or when ONNX export produces unsupported operators.

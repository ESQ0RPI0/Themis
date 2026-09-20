"""Export an official Laya checkpoint into an Rldc-compatible ONNX bundle."""

from __future__ import annotations

import argparse
import hashlib
import json
import shutil
from pathlib import Path
from typing import Any


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo-id", required=True)
    parser.add_argument(
        "--adapter",
        choices=("auto", "laya", "transformers"),
        default="auto",
        help="Checkpoint adapter. 'transformers' supports standard sequence-classification models.",
    )
    parser.add_argument("--revision", default="main")
    parser.add_argument("--subfolder")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--opset", type=int, default=18)
    parser.add_argument("--device", default="cpu")
    parser.add_argument("--max-options", type=int, default=32)
    return parser.parse_args()


def load_agent(args: argparse.Namespace, torch: Any) -> tuple[Any, Path]:
    import laya
    from huggingface_hub import snapshot_download

    snapshot = Path(
        snapshot_download(
            repo_id=args.repo_id,
            revision=args.revision,
            token=None,
            allow_patterns=[
                f"{args.subfolder}/*" if args.subfolder else "*"
            ],
        )
    )
    agent = laya.load(
        str(snapshot),
        device=args.device,
        subfolder=args.subfolder,
    )
    return agent, snapshot / args.subfolder if args.subfolder else snapshot


class LayaExportModule:
    def __init__(self, model: Any):
        self.model = model

    def __call__(self, input_ids, attention_mask, marker_pos, marker_mask, qtype):
        return self.model(
            input_ids,
            attention_mask,
            marker_pos,
            marker_mask,
            qtype,
        )


def export_laya(args: argparse.Namespace) -> None:
    import torch
    from laya.common import build_sequence, collate_items

    if args.device != "cpu":
        raise ValueError("The first exporter implementation supports CPU export only.")

    agent, model_dir = load_agent(args, torch)
    model = agent.model.eval().cpu()
    if not hasattr(model, "forward"):
        raise TypeError("The loaded Laya checkpoint does not expose a tensor forward method.")

    max_len = int(agent.cfg.get("max_len", 512))
    max_options = max(2, args.max_options)
    question = {
        "t": "choice",
        "ins": "Which option is correct?",
        "crit": {f"option_{i}": None for i in range(max_options)},
    }
    sequence, markers = build_sequence(
        agent.tok,
        {"text": "ONNX export fixture"},
        question,
        max_len=max_len,
        head_max_len=int(agent.cfg.get("head_max_len", 192)),
    )
    if len(markers) > max_options:
        raise ValueError("The fixture produced more markers than --max-options.")
    item = {
        "ids": sequence,
        "markers": markers,
        "qtype": 0,
    }
    batch = collate_items([[item]], agent.tok.pad_token_id)
    input_ids = batch["input_ids"].to(torch.int64)
    attention_mask = batch["attention_mask"].to(torch.int64)
    marker_pos = batch["marker_pos"].to(torch.int64)
    marker_mask = batch["marker_mask"].to(torch.bool)
    qtype = batch["qtype"].to(torch.int64)

    args.output.mkdir(parents=True, exist_ok=True)
    model_path = args.output / "model.onnx"
    torch.onnx.export(
        model,
        (input_ids, attention_mask, marker_pos, marker_mask, qtype),
        str(model_path),
        input_names=[
            "input_ids",
            "attention_mask",
            "marker_pos",
            "marker_mask",
            "qtype",
        ],
        output_names=["decision_logits", "action_logits"],
        dynamic_axes={
            "input_ids": {0: "batch", 1: "sequence"},
            "attention_mask": {0: "batch", 1: "sequence"},
            "marker_pos": {0: "batch", 1: "options"},
            "marker_mask": {0: "batch", 1: "options"},
            "qtype": {0: "batch"},
            "decision_logits": {0: "batch", 1: "options"},
            "action_logits": {0: "batch"},
        },
        opset_version=args.opset,
    )

    tokenizer_source = model_dir / "tokenizer" / "tokenizer.json"
    if not tokenizer_source.is_file():
        raise FileNotFoundError(f"Expected tokenizer file was not found: {tokenizer_source}")
    tokenizer_target = args.output / "tokenizer.json"
    shutil.copy2(tokenizer_source, tokenizer_target)

    manifest = {
        "schemaVersion": 1,
        "modelId": args.subfolder or args.repo_id.rsplit("/", 1)[-1],
        "architecture": "laya-decision-model",
        "runtime": "onnx",
        "contractType": "laya-v1",
        "weightsFile": "model.onnx",
        "tokenizerFile": "tokenizer.json",
        "tokenizerFormat": "huggingface-tokenizer-json",
        "onnxModelFile": "model.onnx",
        "layaModelContract": {
            "tokenIdsInput": "input_ids",
            "attentionMaskInput": "attention_mask",
            "markerPositionsInput": "marker_pos",
            "markerMaskInput": "marker_mask",
            "questionTypeInput": "qtype",
            "decisionLogitsOutput": "decision_logits",
            "actionLogitsOutput": "action_logits",
            "sequenceLength": max_len,
            "maxOptions": max_options,
        },
        "inputShape": [1, max_len],
        "outputShapes": {
            "decision": [1, max_options],
            "action": [1, 2],
        },
        "files": [],
        "source": {
            "repositoryId": args.repo_id,
            "revision": args.revision,
            "subfolder": args.subfolder,
            "opset": args.opset,
        },
    }
    for path in (model_path, tokenizer_target):
        manifest["files"].append(
            {
                "path": path.name,
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
                "byteLength": path.stat().st_size,
            }
        )
    (args.output / "manifest.json").write_text(
        json.dumps(manifest, indent=2) + "\n",
        encoding="utf-8",
    )


def export_transformers(args: argparse.Namespace) -> None:
    import torch
    from huggingface_hub import snapshot_download
    from transformers import AutoModelForSequenceClassification, AutoTokenizer

    if args.device != "cpu":
        raise ValueError("The first exporter implementation supports CPU export only.")

    snapshot = Path(
        snapshot_download(
            repo_id=args.repo_id,
            revision=args.revision,
            token=None,
            allow_patterns=["*"],
        )
    )
    try:
        tokenizer = AutoTokenizer.from_pretrained(snapshot, trust_remote_code=False)
        model = AutoModelForSequenceClassification.from_pretrained(
            snapshot,
            trust_remote_code=False,
        ).eval().cpu()
    except Exception as exception:
        raise RuntimeError(
            f"'{args.repo_id}' is not a standard Transformers sequence-classification checkpoint. "
            "Use --adapter laya for Laya checkpoints or provide a custom adapter for models with "
            "custom architectures such as GLiClass."
        ) from exception

    encoded = tokenizer(
        "ONNX export fixture",
        return_tensors="pt",
        padding="max_length",
        truncation=True,
        max_length=min(int(getattr(tokenizer, "model_max_length", 512)), 512),
    )
    supported_inputs = [
        name for name in ("input_ids", "attention_mask", "token_type_ids")
        if name in encoded and name in {"input_ids", "attention_mask", "token_type_ids"}
    ]
    if "input_ids" not in supported_inputs or "attention_mask" not in supported_inputs:
        raise ValueError("The Transformers tokenizer must produce input_ids and attention_mask.")

    class ClassificationWrapper(torch.nn.Module):
        def __init__(self, wrapped_model: Any):
            super().__init__()
            self.wrapped_model = wrapped_model

        def forward(self, *inputs: Any) -> Any:
            values = dict(zip(supported_inputs, inputs))
            output = self.wrapped_model(**values)
            if not hasattr(output, "logits"):
                raise TypeError("The Transformers model output does not expose logits.")
            return output.logits

    wrapper = ClassificationWrapper(model)
    export_inputs = tuple(encoded[name].to(torch.int64) for name in supported_inputs)
    sequence_length = int(export_inputs[0].shape[1])
    args.output.mkdir(parents=True, exist_ok=True)
    model_path = args.output / "model.onnx"
    dynamic_axes = {
        name: {0: "batch", 1: "sequence"} for name in supported_inputs
    }
    dynamic_axes["logits"] = {0: "batch"}
    torch.onnx.export(
        wrapper,
        export_inputs,
        str(model_path),
        input_names=supported_inputs,
        output_names=["logits"],
        dynamic_axes=dynamic_axes,
        opset_version=args.opset,
    )

    tokenizer_source = snapshot / "tokenizer.json"
    if not tokenizer_source.is_file():
        raise FileNotFoundError(f"Expected tokenizer file was not found: {tokenizer_source}")
    tokenizer_target = args.output / "tokenizer.json"
    shutil.copy2(tokenizer_source, tokenizer_target)
    label_count = int(getattr(model.config, "num_labels", 0))
    if label_count <= 0:
        raise ValueError("The Transformers model must declare a positive num_labels value.")

    manifest = {
        "schemaVersion": 1,
        "modelId": args.repo_id.rsplit("/", 1)[-1],
        "architecture": model.config.model_type,
        "runtime": "onnx",
        "contractType": "transformers-sequence-classification-v1",
        "weightsFile": "model.onnx",
        "tokenizerFile": "tokenizer.json",
        "tokenizerFormat": "huggingface-tokenizer-json",
        "onnxModelFile": "model.onnx",
        "transformersModelContract": {
            "tokenIdsInput": "input_ids",
            "attentionMaskInput": "attention_mask",
            "tokenTypeIdsInput": "token_type_ids" if "token_type_ids" in supported_inputs else None,
            "logitsOutput": "logits",
            "sequenceLength": sequence_length,
            "labelCount": label_count,
        },
        "inputShape": [1, sequence_length],
        "outputShapes": {"logits": [1, label_count]},
        "files": [],
        "source": {
            "repositoryId": args.repo_id,
            "revision": args.revision,
            "adapter": "transformers",
            "opset": args.opset,
        },
    }
    for path in (model_path, tokenizer_target):
        manifest["files"].append(
            {
                "path": path.name,
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
                "byteLength": path.stat().st_size,
            }
        )
    (args.output / "manifest.json").write_text(
        json.dumps(manifest, indent=2) + "\n",
        encoding="utf-8",
    )


if __name__ == "__main__":
    arguments = parse_args()
    adapter = arguments.adapter
    if adapter == "auto":
        adapter = "laya" if arguments.repo_id.lower().startswith("convaiinnovations/laya") else "transformers"
    if adapter == "laya":
        export_laya(arguments)
    else:
        export_transformers(arguments)

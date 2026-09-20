"""Compare official Laya tensors with an exported ONNX graph."""

from __future__ import annotations

import argparse
import json
from pathlib import Path

import numpy as np


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle", type=Path, required=True)
    parser.add_argument("--repo-id", required=True)
    parser.add_argument("--revision", default="main")
    parser.add_argument("--subfolder")
    parser.add_argument("--device", default="cpu")
    parser.add_argument("--atol", type=float, default=1e-3)
    parser.add_argument("--rtol", type=float, default=1e-3)
    return parser.parse_args()


def main() -> None:
    import torch
    import onnxruntime as ort
    import laya
    from huggingface_hub import snapshot_download
    from laya.common import build_sequence, collate_items

    args = parse_args()
    manifest = json.loads((args.bundle / "manifest.json").read_text(encoding="utf-8"))
    contract = manifest["layaModelContract"]
    snapshot = Path(
        snapshot_download(
            repo_id=args.repo_id,
            revision=args.revision,
            allow_patterns=[f"{args.subfolder}/*" if args.subfolder else "*"],
        )
    )
    agent = laya.load(
        str(snapshot),
        device=args.device,
        subfolder=args.subfolder,
    )
    questions = [
        {
            "t": "choice",
            "ins": "Which option is correct?",
            "crit": {"option_0": "first", "option_1": "second"},
        },
        {
            "t": "score",
            "ins": "How strong is the evidence?",
            "crit": ["weak", "moderate", "strong"],
        },
        {
            "t": "noul",
            "ins": "Does the statement hold?",
            "crit": {},
        },
    ]
    items = []
    for question in questions:
        sequence, markers = build_sequence(
            agent.tok,
            {"text": "parity fixture"},
            question,
            max_len=int(contract["sequenceLength"]),
            head_max_len=int(agent.cfg.get("head_max_len", 192)),
        )
        items.append(
            {
                "ids": sequence,
                "markers": markers,
                "qtype": {"choice": 0, "score": 1, "noul": 2}[question["t"]],
            }
        )
    batch = collate_items([items], agent.tok.pad_token_id)
    tensors = {
        "input_ids": batch["input_ids"].to(torch.int64),
        "attention_mask": batch["attention_mask"].to(torch.int64),
        "marker_pos": batch["marker_pos"].to(torch.int64),
        "marker_mask": batch["marker_mask"].to(torch.bool),
        "qtype": batch["qtype"].to(torch.int64),
    }
    with torch.no_grad():
        expected = agent.model(**tensors)
    expected_np = [value.detach().cpu().numpy() for value in expected]

    session = ort.InferenceSession(
        str(args.bundle / manifest["onnxModelFile"]),
        providers=["CPUExecutionProvider"],
    )
    actual_np = session.run(
        ["decision_logits", "action_logits"],
        {name: value.cpu().numpy() for name, value in tensors.items()},
    )
    for name, expected_value, actual_value in zip(
        ("decision_logits", "action_logits"),
        expected_np,
        actual_np,
    ):
        if not np.allclose(expected_value, actual_value, rtol=args.rtol, atol=args.atol):
            raise AssertionError(f"{name} differs beyond configured tolerance")
    print("ONNX parity check passed")


if __name__ == "__main__":
    main()

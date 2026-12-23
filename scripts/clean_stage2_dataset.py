#!/usr/bin/env python3
"""Apply final validation and length guards to the targeted Stage 2 JSONL.

The Stage 2 builder already resolves its own prompt conflicts and intentional
FEANEL weighting. This final pass removes any row whose normalized source or
target appears in the internal validation holdout, and removes rows that the
training script would skip because they exceed the configured sequence limit.
The original Stage 2 input is never overwritten by this script.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import pathlib
import re
from collections import Counter
from typing import Any, Dict, List

from transformers import AutoTokenizer


ROOT = pathlib.Path(__file__).resolve().parent.parent
PROCESSED = ROOT / ".build" / "finetune_corpora" / "processed"
DEFAULT_INPUT = PROCESSED / "stage2_k12_targeted_clean.jsonl"
DEFAULT_OUTPUT = PROCESSED / "stage2_k12_targeted_clean.final.jsonl"
DEFAULT_VAL = PROCESSED / "val_holdout.jsonl"
DEFAULT_TOKENIZER = ROOT / ".build" / "hf_models" / "gemma-4-E2B-it"


def read_jsonl(path: pathlib.Path) -> List[Dict[str, Any]]:
    rows: List[Dict[str, Any]] = []
    with path.open("r", encoding="utf-8") as handle:
        for line_number, line in enumerate(handle, 1):
            if not line.strip():
                continue
            try:
                row = json.loads(line)
            except json.JSONDecodeError as exc:
                raise ValueError(f"Invalid JSON at {path}:{line_number}: {exc}") from exc
            rows.append(row)
    return rows


def norm_key(text: str) -> str:
    return re.sub(r"[^a-z0-9\u4e00-\u9fff]+", "", (text or "").lower())


def extract_user_text(user_prompt: str) -> str:
    if user_prompt.startswith("Student: "):
        return user_prompt[len("Student:") :].strip()
    match = re.search(r"<text>\r?\n(.*?)\r?\n</text>", user_prompt, re.DOTALL)
    return match.group(1).strip() if match else user_prompt.strip()


def format_prompt_and_target(messages: List[Dict[str, Any]]) -> tuple[str, str]:
    parts: List[str] = []
    target = ""
    for message in messages:
        content = str(message.get("content") or "").strip()
        if message.get("role") == "system":
            parts.append(f"<|turn>system\n{content}<turn|>\n")
        elif message.get("role") == "user":
            parts.append(f"<|turn>user\n{content}<turn|>\n")
        elif message.get("role") == "assistant":
            target = f"{content}<turn|>\n"
    return "".join(parts) + "<|turn>model\n", target


def write_jsonl(path: pathlib.Path, rows: List[Dict[str, Any]]) -> None:
    with path.open("w", encoding="utf-8", newline="\n") as handle:
        for row in rows:
            handle.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")


def sha256(path: pathlib.Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--input", type=pathlib.Path, default=DEFAULT_INPUT)
    parser.add_argument("--output", type=pathlib.Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--val", type=pathlib.Path, default=DEFAULT_VAL)
    parser.add_argument("--tokenizer", type=pathlib.Path, default=DEFAULT_TOKENIZER)
    parser.add_argument("--max-seq-len", type=int, default=832)
    args = parser.parse_args()

    val_keys = set()
    for row in read_jsonl(args.val):
        messages = row["messages"]
        val_keys.add(norm_key(extract_user_text(messages[1]["content"])))
        val_keys.add(norm_key(messages[2]["content"]))
    val_keys.discard("")

    tokenizer = AutoTokenizer.from_pretrained(str(args.tokenizer), local_files_only=True)
    source_rows = read_jsonl(args.input)
    kept: List[Dict[str, Any]] = []
    drop_reasons: Counter[str] = Counter()
    examples: List[Dict[str, Any]] = []

    for row in source_rows:
        messages = row.get("messages")
        if not isinstance(messages, list) or len(messages) != 3:
            drop_reasons["schema_error"] += 1
            continue
        user_text = extract_user_text(messages[1].get("content", ""))
        target = messages[2].get("content", "")
        source_hit = norm_key(user_text) in val_keys
        target_hit = norm_key(target) in val_keys
        if source_hit or target_hit:
            drop_reasons["validation_source_or_target_overlap"] += 1
            if len(examples) < 10:
                examples.append({"source_tag": row.get("source_tag", ""), "source_hit": source_hit, "target_hit": target_hit})
            continue
        prompt_text, target_text = format_prompt_and_target(messages)
        total_len = (1 if tokenizer.bos_token_id is not None else 0)
        total_len += len(tokenizer.encode(prompt_text, add_special_tokens=False))
        total_len += len(tokenizer.encode(target_text, add_special_tokens=False))
        if total_len > args.max_seq_len:
            drop_reasons["over_max_seq_len"] += 1
            if len(examples) < 10:
                examples.append({"source_tag": row.get("source_tag", ""), "tokens": total_len})
            continue
        kept.append(row)

    args.output.parent.mkdir(parents=True, exist_ok=True)
    write_jsonl(args.output, kept)
    report = {
        "input": str(args.input.resolve()),
        "output": str(args.output.resolve()),
        "input_rows": len(source_rows),
        "output_rows": len(kept),
        "dropped_rows": len(source_rows) - len(kept),
        "drop_reasons": dict(drop_reasons),
        "examples": examples,
        "max_seq_len": args.max_seq_len,
        "sha256": sha256(args.output),
    }
    report_path = args.output.with_suffix(".report.json")
    report_path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()

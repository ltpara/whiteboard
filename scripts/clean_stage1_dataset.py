#!/usr/bin/env python3
"""Clean the broad Stage 1 fine-tuning JSONL without changing the source file.

The cleaning policy is intentionally task-aware.

* Grammar records are deduplicated by the exact production system prompt and
  exact user prompt. This keeps ASR prompts separate from punctuated prompts.
* Exact FEANEL error duplicates with ``feanel_sec`` or ``feanel_elem`` retain
  their two-copy weighting.
* If one grammar prompt has conflicting targets, an unchanged target is kept
  when available. This follows the minimum-edit policy used by the Stage 2
  builder.
* Translation records keep distinct valid target variants. Their source text
  can have more than one natural translation.

The original dataset is never overwritten. The output and audit reports are
written beside it.
"""

from __future__ import annotations

import argparse
import collections
import hashlib
import json
import pathlib
import re
from typing import Any, DefaultDict, Dict, Iterable, List, Tuple

from transformers import AutoTokenizer


ROOT = pathlib.Path(__file__).resolve().parent.parent
DEFAULT_INPUT = ROOT / ".build" / "finetune_corpora" / "processed" / "stage1_broad_train.jsonl"
DEFAULT_OUTPUT = ROOT / ".build" / "finetune_corpora" / "processed" / "stage1_broad_train_clean.jsonl"
DEFAULT_VAL = ROOT / ".build" / "finetune_corpora" / "processed" / "val_holdout.jsonl"
DEFAULT_TOKENIZER = ROOT / ".build" / "hf_models" / "gemma-4-E2B-it"
DEFAULT_MAX_SEQ_LEN = 832

INTENTIONAL_DOUBLE_TAGS = {"feanel_sec", "feanel_elem"}

# Prefer curated task-specific guards when the exact same grammar example is
# already present in a broad source. The choice only affects source_tag. The
# prompt and target remain unchanged.
SOURCE_PRIORITY = {
    "gate_asr_err": 120,
    "gate_asr_clean": 120,
    "gate_style_clean": 110,
    "feanel_sec": 100,
    "feanel_elem": 100,
    "feanel_sec_clean": 95,
    "feanel_elem_clean": 95,
    "realec_clean": 90,
    "wi_locness_clean": 89,
    "c4_target_clean": 88,
    "c4_100k_clean": 87,
    "c4_365k_clean": 86,
    "realec": 80,
    "wi_locness": 79,
    "coedit_gec": 78,
    "c4_100k": 77,
    "c4_365k": 76,
}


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


def write_jsonl(path: pathlib.Path, rows: Iterable[Dict[str, Any]]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8", newline="\n") as handle:
        for row in rows:
            handle.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")


def messages_of(row: Dict[str, Any]) -> Tuple[str, str, str]:
    messages = row.get("messages")
    if not isinstance(messages, list) or len(messages) != 3:
        raise ValueError("Every record must contain exactly three messages")
    roles = [m.get("role") for m in messages]
    if roles != ["system", "user", "assistant"]:
        raise ValueError(f"Unexpected message roles: {roles}")
    return (
        str(messages[0].get("content", "")),
        str(messages[1].get("content", "")),
        str(messages[2].get("content", "")),
    )


def is_grammar(system_prompt: str) -> bool:
    return system_prompt.startswith("Correct the student's English sentence")


def extract_user_text(user_prompt: str) -> str:
    if user_prompt.startswith("Student: "):
        return user_prompt[len("Student: ") :].strip()
    match = re.search(r"<text>\r?\n(.*?)\r?\n</text>", user_prompt, flags=re.DOTALL)
    if match:
        return match.group(1).strip()
    return user_prompt.strip()


def source_priority(tag: str) -> int:
    return SOURCE_PRIORITY.get(tag, 0)


def exact_prompt_key(row: Dict[str, Any]) -> Tuple[str, str]:
    system_prompt, user_prompt, _ = messages_of(row)
    return system_prompt, user_prompt.strip()


def exact_record_key(row: Dict[str, Any]) -> str:
    return json.dumps(row, ensure_ascii=False, sort_keys=True, separators=(",", ":"))


def is_clean_grammar_target(row: Dict[str, Any]) -> bool:
    system_prompt, user_prompt, target = messages_of(row)
    return is_grammar(system_prompt) and target.strip() == extract_user_text(user_prompt)


def normalized_key(text: str) -> str:
    return re.sub(r"[^a-z0-9\u4e00-\u9fff]+", "", (text or "").lower())


def normalized_val_keys(path: pathlib.Path) -> set[str]:
    keys: set[str] = set()
    if not path.exists():
        return keys
    for row in read_jsonl(path):
        _, user_prompt, target = messages_of(row)
        for value in (extract_user_text(user_prompt), target):
            key = normalized_key(value)
            if key:
                keys.add(key)
    return keys


def format_prompt_and_target(messages: List[Dict[str, Any]]) -> Tuple[str, str]:
    parts: List[str] = []
    target_text = ""
    for message in messages:
        role = message["role"]
        content = str(message.get("content") or "").strip()
        if role == "system":
            parts.append(f"<|turn>system\n{content}<turn|>\n")
        elif role == "user":
            parts.append(f"<|turn>user\n{content}<turn|>\n")
        elif role == "assistant":
            target_text = f"{content}<turn|>\n"
    return "".join(parts) + "<|turn>model\n", target_text


def sha256_jsonl(path: pathlib.Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def clean_rows(
    rows: List[Dict[str, Any]],
    val_keys: set[str],
    tokenizer: Any,
    max_seq_len: int,
) -> Tuple[List[Dict[str, Any]], Dict[str, Any]]:
    grouped: DefaultDict[Tuple[str, str], List[Tuple[int, Dict[str, Any]]]] = collections.defaultdict(list)
    drop_reasons: collections.Counter[str] = collections.Counter()
    val_overlap_rows = 0
    val_overlap_source_hits = 0
    val_overlap_target_hits = 0
    overlong_rows = 0
    overlong_examples: List[Dict[str, Any]] = []
    for index, row in enumerate(rows):
        messages_of(row)
        _, user_prompt, target = messages_of(row)
        source_hit = normalized_key(extract_user_text(user_prompt)) in val_keys
        target_hit = normalized_key(target) in val_keys
        if source_hit or target_hit:
            val_overlap_rows += 1
            val_overlap_source_hits += int(source_hit)
            val_overlap_target_hits += int(target_hit)
            drop_reasons["validation_source_or_target_overlap"] += 1
            continue
        prompt_text, target_text = format_prompt_and_target(row["messages"])
        total_len = (1 if tokenizer.bos_token_id is not None else 0)
        total_len += len(tokenizer.encode(prompt_text, add_special_tokens=False))
        total_len += len(tokenizer.encode(target_text, add_special_tokens=False))
        if total_len > max_seq_len:
            overlong_rows += 1
            drop_reasons["over_max_seq_len"] += 1
            if len(overlong_examples) < 5:
                overlong_examples.append({"source_tag": row.get("source_tag", ""), "tokens": total_len})
            continue
        grouped[exact_prompt_key(row)].append((index, row))

    kept_with_index: List[Tuple[int, Dict[str, Any]]] = []
    drop_pairs: collections.Counter[str] = collections.Counter()
    conflict_groups = 0
    conflict_rows_dropped = 0
    translation_variant_groups = 0
    intentional_rows_retained = collections.Counter()
    exact_duplicate_groups = 0

    for _, items in grouped.items():
        first_row = items[0][1]
        system_prompt, user_prompt, _ = messages_of(first_row)

        if not is_grammar(system_prompt):
            # Translation inputs may legitimately have multiple natural
            # translations. Only an identical full record is redundant.
            by_record: DefaultDict[str, List[Tuple[int, Dict[str, Any]]]] = collections.defaultdict(list)
            for item in items:
                by_record[exact_record_key(item[1])].append(item)
            if len(by_record) < len(items):
                exact_duplicate_groups += sum(len(v) > 1 for v in by_record.values())
            selected_translation: List[Tuple[int, Dict[str, Any]]] = []
            for record_items in by_record.values():
                selected_translation.append(record_items[0])
                for _, dropped in record_items[1:]:
                    drop_reasons["exact_duplicate_translation"] += 1
                    drop_pairs[f"{dropped.get('source_tag', '')} -> {record_items[0][1].get('source_tag', '')}"] += 1
            if len({messages_of(row)[2].strip() for _, row in items}) > 1:
                translation_variant_groups += 1
            kept_with_index.extend(selected_translation)
            continue

        targets = collections.defaultdict(list)
        for item in items:
            targets[messages_of(item[1])[2].strip()].append(item)

        chosen_target = next((target for target in targets if target == extract_user_text(user_prompt)), None)
        if chosen_target is None:
            chosen_target = max(
                targets,
                key=lambda target: max(source_priority(item[1].get("source_tag", "")) for item in targets[target]),
            )
        if len(targets) > 1:
            conflict_groups += 1

        candidates = targets[chosen_target]
        preferred_tag = max(
            {item[1].get("source_tag", "") for item in candidates},
            key=source_priority,
        )
        preferred_items = [item for item in candidates if item[1].get("source_tag", "") == preferred_tag]
        max_allowed = 2 if preferred_tag in INTENTIONAL_DOUBLE_TAGS and not is_clean_grammar_target(preferred_items[0][1]) else 1
        selected = preferred_items[:max_allowed]
        kept_with_index.extend(selected)

        selected_indices = {index for index, _ in selected}
        for index, dropped in items:
            if index in selected_indices:
                continue
            dropped_tag = dropped.get("source_tag", "")
            if messages_of(dropped)[2].strip() != chosen_target:
                drop_reasons["grammar_target_conflict"] += 1
                conflict_rows_dropped += 1
            else:
                drop_reasons["duplicate_grammar_prompt"] += 1
            drop_pairs[f"{dropped_tag} -> {preferred_tag}"] += 1

        if max_allowed == 2:
            intentional_rows_retained[preferred_tag] += len(selected)

    kept_with_index.sort(key=lambda pair: pair[0])
    output_rows = [row for _, row in kept_with_index]

    # Exact full-record duplicates in the output are allowed only for the two
    # intentional FEANEL weighting tags.
    output_records: DefaultDict[str, List[Dict[str, Any]]] = collections.defaultdict(list)
    for row in output_rows:
        output_records[exact_record_key(row)].append(row)
    unexpected_exact_duplicates = [
        group for group in output_records.values()
        if len(group) > 1 and group[0].get("source_tag") not in INTENTIONAL_DOUBLE_TAGS
    ]

    report: Dict[str, Any] = {
        "input_rows": len(rows),
        "output_rows": len(output_rows),
        "dropped_rows": len(rows) - len(output_rows),
        "drop_reasons": dict(drop_reasons),
        "drop_source_to_kept_source": dict(drop_pairs),
        "grammar_prompt_groups": sum(
            1 for items in grouped.values() if is_grammar(messages_of(items[0][1])[0])
        ),
        "grammar_conflict_groups_before": conflict_groups,
        "grammar_conflict_rows_dropped": conflict_rows_dropped,
        "grammar_conflict_groups_after": 0,
        "translation_variant_groups_retained": translation_variant_groups,
        "intentional_feanel_rows_retained": dict(intentional_rows_retained),
        "unexpected_exact_duplicate_groups_after": len(unexpected_exact_duplicates),
        "validation_overlap_rows_dropped": val_overlap_rows,
        "validation_overlap_source_hits": val_overlap_source_hits,
        "validation_overlap_target_hits": val_overlap_target_hits,
        "over_max_seq_len_rows_dropped": overlong_rows,
        "over_max_seq_len_examples": overlong_examples,
        "max_seq_len": max_seq_len,
        "source_tag_counts_before": dict(collections.Counter(row.get("source_tag", "") for row in rows)),
        "source_tag_counts_after": dict(collections.Counter(row.get("source_tag", "") for row in output_rows)),
    }

    remaining_conflicts = 0
    final_groups: DefaultDict[Tuple[str, str], set[str]] = collections.defaultdict(set)
    for row in output_rows:
        system_prompt, user_prompt, target = messages_of(row)
        if is_grammar(system_prompt):
            final_groups[(system_prompt, user_prompt.strip())].add(target.strip())
    remaining_conflicts = sum(len(targets) > 1 for targets in final_groups.values())
    report["grammar_conflict_groups_after"] = remaining_conflicts
    return output_rows, report


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--input", type=pathlib.Path, default=DEFAULT_INPUT)
    parser.add_argument("--output", type=pathlib.Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--val", type=pathlib.Path, default=DEFAULT_VAL)
    parser.add_argument("--tokenizer", type=pathlib.Path, default=DEFAULT_TOKENIZER)
    parser.add_argument("--max-seq-len", type=int, default=DEFAULT_MAX_SEQ_LEN)
    args = parser.parse_args()

    rows = read_jsonl(args.input)
    tokenizer = AutoTokenizer.from_pretrained(str(args.tokenizer), local_files_only=True)
    output_rows, report = clean_rows(rows, normalized_val_keys(args.val), tokenizer, args.max_seq_len)
    write_jsonl(args.output, output_rows)

    report["input"] = str(args.input.resolve())
    report["output"] = str(args.output.resolve())
    report["sha256"] = sha256_jsonl(args.output)
    report_path = args.output.with_suffix(".report.json")
    report_path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""
Track-A + Track-B Offline NLP Scoring & Diagnostic Report Generator for
External K12 Translation (Gemma 4 vs HY-MT1.5 vs Marian) and English GEC (Gemma 4).
"""

from __future__ import annotations

import argparse
import collections
import json
import pathlib
import re
import statistics
from typing import Any, Dict, List, Tuple

import errant
import sacrebleu


def load_jsonl(path: pathlib.Path) -> List[Dict[str, Any]]:
    rows = []
    for line in path.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if line:
            rows.append(json.loads(line))
    return rows


def extract_sci_tokens(text: str) -> List[str]:
    """Extract numbers, units, and basic chemical/math symbols for preservation checks."""
    return re.findall(r"\d+(?:\.\d+)?|℃|°|%|mol|kg|km|m/s|CO2|H2O|O2|H2", text)


def score_translation(name: str, path: pathlib.Path) -> Dict[str, Any]:
    rows = load_jsonl(path)
    total = len(rows)
    if total == 0:
        return {"name": name, "total": 0}

    latencies = [r.get("elapsedMs", 0) for r in rows]
    issues = collections.Counter(r.get("issue", "") for r in rows if r.get("issue"))
    layout_fail = sum(1 for r in rows if r.get("issue") == "LAYOUT")
    clean_ok = sum(1 for r in rows if not r.get("issue"))

    # Split by direction
    by_dir: Dict[str, Tuple[List[str], List[str]]] = {
        "EnglishToChinese": ([], []),
        "ChineseToEnglish": ([], []),
    }
    by_group: Dict[str, Tuple[List[str], List[str], List[str]]] = collections.defaultdict(lambda: ([], [], []))
    sci_total_toks, sci_kept_toks = 0, 0
    scored_rows: List[Tuple[float, Dict[str, Any]]] = []

    for r in rows:
        d = r.get("Direction") or "EnglishToChinese"
        hyp = (r.get("actual") or "").strip()
        ref = (r.get("Reference") or "").strip()
        if not ref:
            continue
        if d in by_dir:
            by_dir[d][0].append(hyp)
            by_dir[d][1].append(ref)
        grp = r.get("Group", "Other")
        # Normalize MMESCI-bio/phy/chem into one science bucket for summary
        summary_grp = "学科公式术语-MMESCI" if grp.startswith("学科公式术语-MMESCI") else grp
        by_group[summary_grp][0].append(hyp)
        by_group[summary_grp][1].append(ref)
        by_group[summary_grp][2].append(d)

        sent_chrf = sacrebleu.sentence_chrf(hyp, [ref], word_order=2).score
        scored_rows.append((sent_chrf, r))

        if grp.startswith("学科公式术语"):
            toks = extract_sci_tokens(r.get("Source", ""))
            for tok in toks:
                sci_total_toks += 1
                if tok in hyp:
                    sci_kept_toks += 1

    dir_metrics = {}
    for d, (hyps, refs) in by_dir.items():
        if not hyps:
            continue
        tok = "zh" if d == "EnglishToChinese" else "13a"
        bleu = sacrebleu.corpus_bleu(hyps, [refs], tokenize=tok).score
        chrf = sacrebleu.corpus_chrf(hyps, [refs], word_order=2).score
        dir_metrics[d] = {"count": len(hyps), "bleu": round(bleu, 2), "chrfpp": round(chrf, 2)}

    group_metrics = {}
    for g, (hyps, refs, dirs) in by_group.items():
        chrf = sacrebleu.corpus_chrf(hyps, [refs], word_order=2).score
        group_metrics[g] = {"count": len(hyps), "chrfpp": round(chrf, 2)}

    scored_rows.sort(key=lambda x: x[0])
    worst = [
        {
            "Id": r["Id"],
            "Group": r["Group"],
            "Direction": r.get("Direction"),
            "chrfpp": round(sc, 1),
            "issue": r.get("issue", ""),
            "Source": r["Source"],
            "Reference": r.get("Reference", ""),
            "actual": r.get("actual", ""),
        }
        for sc, r in scored_rows[:12]
    ]

    lat_sorted = sorted(latencies)
    p95 = lat_sorted[int(len(lat_sorted) * 0.95)] if lat_sorted else 0
    return {
        "name": name,
        "total": total,
        "trackA_clean_rate": round(100.0 * clean_ok / total, 2),
        "layout_fail": layout_fail,
        "issues": dict(issues),
        "median_ms": round(statistics.median(latencies), 1),
        "p95_ms": p95,
        "total_sec": round(sum(latencies) / 1000.0, 1),
        "directions": dir_metrics,
        "groups": group_metrics,
        "sci_element_preservation": round(100.0 * sci_kept_toks / sci_total_toks, 2) if sci_total_toks else None,
        "sci_tokens_checked": sci_total_toks,
        "worst_cases": worst,
    }


def score_grammar(path: pathlib.Path) -> Dict[str, Any]:
    rows = load_jsonl(path)
    total = len(rows)
    if total == 0:
        return {"total": 0}
    annotator = errant.load("en")

    def prf05_score(t: int, f_p: int, f_n: int) -> float:
        p = t / (t + f_p) if (t + f_p) else 0.0
        rec = t / (t + f_n) if (t + f_n) else 0.0
        return (1.25 * p * rec) / (0.25 * p + rec) if (0.25 * p + rec) else 0.0

    tp = fp = fn = 0
    by_type: Dict[str, List[int]] = collections.defaultdict(lambda: [0, 0, 0])  # tp, fp, fn
    by_group: Dict[str, List[int]] = collections.defaultdict(lambda: [0, 0, 0])

    clean_total = clean_kept = 0
    err_total = err_exact = err_missed = 0
    ranges_err = fallback_cnt = 0
    trace_outcomes = collections.Counter()
    strict_hit_cnt = 0
    latencies = []
    worst_fp: List[Dict[str, Any]] = []
    worst_fn: List[Dict[str, Any]] = []

    for r in rows:
        src = (r.get("Source") or "").strip()
        hyp = (r.get("actual") or "").strip()
        refs: List[str] = []
        ref_field = (r.get("Reference") or "").strip()
        if ref_field:
            refs.append(ref_field)
        raw_answers = r.get("Answers")
        if isinstance(raw_answers, list):
            for ans in raw_answers:
                if isinstance(ans, str):
                    cand = ans.strip()
                    if cand and cand not in refs:
                        refs.append(cand)
        if not refs:
            refs = [""]

        grp = r.get("Group", "Other")
        issue = r.get("issue", "")
        diag = r.get("diagnostics", "")
        latencies.append(r.get("elapsedMs", 0))

        if issue == "RANGES_OR_ID" or "Exception" in issue:
            ranges_err += 1
        if issue == "FALLBACK" or "Local grammar fallback:" in diag:
            fallback_cnt += 1

        # Parse GrammarTrace
        m_tr = re.search(r"GrammarTrace:\s*strict=(\d+)\s+stage2Changed=(\w+)\s+outcome=(\w+)", diag)
        if m_tr:
            if int(m_tr.group(1)) > 0:
                strict_hit_cnt += 1
            trace_outcomes[m_tr.group(3)] += 1
        else:
            trace_outcomes["no_trace"] += 1

        is_clean_case = any(src == cand for cand in refs)
        if is_clean_case:
            clean_total += 1
            if hyp == src:
                clean_kept += 1
            else:
                worst_fp.append({"Id": r["Id"], "Group": grp, "Source": src, "actual": hyp, "diag": diag})
        else:
            err_total += 1
            if any(hyp == cand for cand in refs):
                err_exact += 1
            if hyp == src:
                err_missed += 1

        # ERRANT span-level alignment against all acceptable references (best match)
        orig_doc = annotator.parse(src)
        hyp_doc = annotator.parse(hyp)
        hyp_edits = annotator.annotate(orig_doc, hyp_doc)
        hyp_set = {(e.o_start, e.o_end, e.c_str): e.type for e in hyp_edits}

        best_choice = None
        for cand_ref in refs:
            ref_doc = annotator.parse(cand_ref)
            gold_edits = annotator.annotate(orig_doc, ref_doc)
            gold_set = {(e.o_start, e.o_end, e.c_str): e.type for e in gold_edits}
            cand_tp = sum(1 for key in hyp_set if key in gold_set)
            cand_fp = len(hyp_set) - cand_tp
            cand_fn = sum(1 for key in gold_set if key not in hyp_set)
            cand_score = (
                1 if hyp == cand_ref else 0,
                prf05_score(cand_tp, cand_fp, cand_fn),
                cand_tp,
                -cand_fp,
                -cand_fn,
            )
            if best_choice is None or cand_score > best_choice[0]:
                best_choice = (cand_score, cand_ref, gold_set)

        _, best_ref, gold_set = best_choice

        case_tp = case_fp = case_fn = 0
        for key, etype in hyp_set.items():
            if key in gold_set:
                tp += 1
                case_tp += 1
                by_type[gold_set[key]][0] += 1
                by_group[grp][0] += 1
            else:
                fp += 1
                case_fp += 1
                by_type[etype][1] += 1
                by_group[grp][1] += 1
        for key, etype in gold_set.items():
            if key not in hyp_set:
                fn += 1
                case_fn += 1
                by_type[etype][2] += 1
                by_group[grp][2] += 1

        if not is_clean_case and case_tp == 0 and case_fn > 0 and len(worst_fn) < 20:
            worst_fn.append(
                {
                    "Id": r["Id"],
                    "Group": grp,
                    "Context": r.get("Context", ""),
                    "Source": src,
                    "Reference": best_ref,
                    "actual": hyp,
                    "gold_types": list(gold_set.values()),
                    "diag": diag,
                }
            )

    def prf05(t: int, f_p: int, f_n: int) -> Dict[str, Any]:
        p = t / (t + f_p) if (t + f_p) else 0.0
        rec = t / (t + f_n) if (t + f_n) else 0.0
        f05 = (1.25 * p * rec) / (0.25 * p + rec) if (0.25 * p + rec) else 0.0
        return {"tp": t, "fp": f_p, "fn": f_n, "P": round(p * 100, 2), "R": round(rec * 100, 2), "F0.5": round(f05 * 100, 2)}

    group_summary = {g: prf05(*vals) for g, vals in by_group.items()}
    type_summary = {
        et: prf05(*vals)
        for et, vals in sorted(by_type.items(), key=lambda kv: -(kv[1][0] + kv[1][1] + kv[1][2]))[:15]
    }

    lat_sorted = sorted(latencies)
    p95 = lat_sorted[int(len(lat_sorted) * 0.95)] if lat_sorted else 0
    return {
        "total": total,
        "ranges_or_exception": ranges_err,
        "fallback_cnt": fallback_cnt,
        "fallback_rate": round(100.0 * fallback_cnt / total, 2),
        "strict_rule_hit_cnt": strict_hit_cnt,
        "trace_outcomes": dict(trace_outcomes),
        "stage2_align_rejected_rate": round(100.0 * trace_outcomes.get("stage2_align_rejected", 0) / total, 2),
        "clean_guard_total": clean_total,
        "clean_guard_kept": clean_kept,
        "false_positive_rate": round(100.0 * (clean_total - clean_kept) / clean_total, 2) if clean_total else 0.0,
        "err_total": err_total,
        "err_exact_match_rate": round(100.0 * err_exact / err_total, 2) if err_total else 0.0,
        "err_miss_rate": round(100.0 * err_missed / err_total, 2) if err_total else 0.0,
        "overall_errant": prf05(tp, fp, fn),
        "by_group": group_summary,
        "top_error_types": type_summary,
        "median_ms": round(statistics.median(latencies), 1),
        "p95_ms": p95,
        "total_sec": round(sum(latencies) / 1000.0, 1),
        "false_positive_examples": worst_fp[:12],
        "missed_examples": worst_fn[:15],
    }


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--gemma-trans", type=pathlib.Path)
    ap.add_argument("--hymt-trans", type=pathlib.Path)
    ap.add_argument("--marian-trans", type=pathlib.Path)
    ap.add_argument("--gemma-gram", type=pathlib.Path)
    ap.add_argument("--out-json", type=pathlib.Path, required=True)
    args = ap.parse_args()

    report: Dict[str, Any] = {"translation": {}, "grammar": None}
    if args.gemma_trans and args.gemma_trans.exists():
        report["translation"]["gemma4_e2b"] = score_translation("Gemma-4-E2B-IT-Q4_K_M", args.gemma_trans)
    if args.hymt_trans and args.hymt_trans.exists():
        report["translation"]["hymt15_1_8b"] = score_translation("HY-MT1.5-1.8B-Q6_K", args.hymt_trans)
    if args.marian_trans and args.marian_trans.exists():
        report["translation"]["marian_onnx"] = score_translation("Marian-OPUS-MT-ONNX", args.marian_trans)
    if args.gemma_gram and args.gemma_gram.exists():
        report["grammar"] = score_grammar(args.gemma_gram)

    args.out_json.parent.mkdir(parents=True, exist_ok=True)
    args.out_json.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Saved Track-B report -> {args.out_json}")

    # Compact console summary
    if report["translation"]:
        print("\n=== TRANSLATION COMPARISON ===")
        for k, v in report["translation"].items():
            en2zh = v["directions"].get("EnglishToChinese", {})
            zh2en = v["directions"].get("ChineseToEnglish", {})
            print(
                f"  {v['name']:22s} | Clean={v['trackA_clean_rate']:5.1f}% | "
                f"En->Zh chrF++={en2zh.get('chrfpp')} BLEU={en2zh.get('bleu')} | "
                f"Zh->En chrF++={zh2en.get('chrfpp')} BLEU={zh2en.get('bleu')} | "
                f"SciKeep={v['sci_element_preservation']}% | Med={v['median_ms']}ms P95={v['p95_ms']}ms"
            )
    if report["grammar"] and report["grammar"].get("total", 0) > 0:
        g = report["grammar"]
        e = g["overall_errant"]
        print("\n=== GRAMMAR (GEMMA-4-E2B) ===")
        print(
            f"  Total={g['total']} | ERRANT P={e['P']}% R={e['R']}% F0.5={e['F0.5']}% | "
            f"CleanFPR={g['false_positive_rate']}% ({g['clean_guard_kept']}/{g['clean_guard_total']}) | "
            f"RangesErr={g['ranges_or_exception']} | Fallback={g['fallback_rate']}% | "
            f"AlignRej={g['stage2_align_rejected_rate']}% | Med={g['median_ms']}ms P95={g['p95_ms']}ms"
        )
        print("  TraceOutcomes:", g["trace_outcomes"])
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

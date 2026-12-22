#!/usr/bin/env python3
"""
Build Expanded External K12 Evaluation Suite v2 (100% unseen, deduplicated against all
internal + v1 external datasets) using newly verified P0 corpora:
  - Grammar (240 cases):
      * FEANEL Elementary (80 authentic Chinese elementary student error sentences)
      * FEANEL Secondary  (80 authentic Chinese middle/high school error sentences)
      * FEANEL Clean Guard (40 authentic error-free Chinese K12 student sentences)
      * CoEdIT GEC Val    (40 general English GEC sentences)
  - Translation (200 cases):
      * GSM8K_zh (100 primary/junior math word problems: 50 En->Zh + 50 Zh->En)
      * Tatoeba-HSK cmn-eng (100 K12 daily sentences filtered by HSK 1-4 & ECDICT zk/gk: 50 En->Zh + 50 Zh->En)

Outputs:
  - ClassroomAi.Tests/Data/External/ExternalK12Grammar_ChineseK12.jsonl
  - ClassroomAi.Tests/Data/External/ExternalK12Translation_Expanded.jsonl
"""

from __future__ import annotations

import csv
import difflib
import json
import pathlib
import random
import re
from typing import Dict, List, Set, Tuple

csv.field_size_limit(50_000_000)

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
CORP_ROOT = REPO_ROOT / ".build" / "external_corpora"
DATA_DIR = REPO_ROOT / "ClassroomAi.Tests" / "Data"
OUT_DIR = DATA_DIR / "External"
RNG = random.Random(20261222)

TOK_RE = re.compile(r"[A-Za-z]+(?:['’][A-Za-z]*)*|\d+(?:[.,]\d+)*|[^\s]")


def norm_key(text: str) -> str:
    return re.sub(r"[^a-z0-9\u4e00-\u9fff]+", "", text.lower())


def load_existing_keys() -> Set[str]:
    keys: Set[str] = set()
    for p in list(DATA_DIR.glob("*.jsonl")) + list(OUT_DIR.glob("ExternalK12Grammar.jsonl")) + list(OUT_DIR.glob("ExternalK12Translation.jsonl")):
        if not p.exists():
            continue
        for line in p.read_text(encoding="utf-8-sig").splitlines():
            line = line.strip()
            if not line:
                continue
            try:
                obj = json.loads(line)
                if "Source" in obj:
                    keys.add(norm_key(str(obj["Source"])))
            except Exception:
                pass
    return keys


def load_k12_vocab() -> Set[str]:
    vocab: Set[str] = set()
    p = CORP_ROOT / "ECDICT" / "ecdict.csv"
    if p.exists():
        with p.open("r", encoding="utf-8", errors="ignore") as f:
            for row in csv.DictReader(f):
                tag = (row.get("tag") or "").lower()
                w = (row.get("word") or "").strip().lower()
                if w and ("zk" in tag or "gk" in tag) and w.isalpha():
                    vocab.add(w)
    vocab.update({
        "i", "you", "he", "she", "it", "we", "they", "me", "him", "her", "us", "them",
        "my", "your", "his", "its", "our", "their", "am", "is", "are", "was", "were",
        "been", "being", "has", "have", "had", "does", "did", "done", "don't", "doesn't",
        "didn't", "can't", "won't", "isn't", "aren't", "wasn't", "weren't", "i'm", "it's",
        "that's", "there's", "let's", "a", "an", "the", "to", "of", "in", "on", "at",
        "for", "with", "from", "by", "about", "as", "into", "like", "through", "after",
        "before", "between", "under", "over", "and", "or", "but", "if", "because", "so",
        "when", "while", "where", "who", "what", "which", "how", "why", "this", "that",
        "these", "those", "not", "no", "yes", "very", "too", "also", "just", "now", "here",
        "there", "all", "some", "any", "many", "much", "more", "most", "one", "two", "three",
    })
    return vocab


def token_edit_count(a: str, b: str) -> int:
    ta, tb = TOK_RE.findall(a), TOK_RE.findall(b)
    sm = difflib.SequenceMatcher(None, ta, tb, autojunk=False)
    cnt = 0
    for tag, i1, i2, j1, j2 in sm.get_opcodes():
        if tag != "equal":
            cnt += max(i2 - i1, j2 - j1)
    return cnt


def is_single_clean_sentence(s: str) -> bool:
    s = s.strip()
    if len(s) < 22 or len(s) > 180:
        return False
    if s[-1] not in ".?!":
        return False
    if "\n" in s or "\r" in s or "  " in s:
        return False
    # Reject multi-sentence strings (allow abbreviations like Mr./Mrs./Dr./No.)
    body = re.sub(r"\b(?:Mr|Mrs|Ms|Dr|Prof|No|St|a\.m|p\.m)\.", "ABBR", s[:-1], flags=re.I)
    if re.search(r"[.?!]\s+[A-Z]", body):
        return False
    if re.search(r"[,.;:!?][A-Za-z]", s):  # missing space after punctuation artifact
        return False
    if not re.match(r"^[A-Z]", s):
        return False
    return True


def extract_feanel(json_path: pathlib.Path, seen: Set[str]) -> Tuple[List[Dict], List[str]]:
    items = json.loads(json_path.read_text(encoding="utf-8"))["samples"]
    err_candidates: List[Dict] = []
    clean_candidates: List[str] = []
    local_seen_err: Set[str] = set()
    local_seen_clean: Set[str] = set()

    for it in items:
        edits = it.get("edits") or []
        err_sents_in_essay: Set[str] = set()
        # Group edits by error_sentence so we skip ambiguous/context-dependent ones
        by_sent: Dict[str, List[Dict]] = {}
        for ed in edits:
            es = (ed.get("error_sentence") or "").strip()
            if es:
                err_sents_in_essay.add(es)
                by_sent.setdefault(es, []).append(ed)

        for es, eds in by_sent.items():
            # Pick sentences with consistent single target correct_sentence
            targets = {(e.get("correct_sentence") or "").strip() for e in eds if e.get("correct_sentence")}
            if len(targets) != 1:
                continue
            cs = next(iter(targets))
            if es == cs:
                continue
            if not is_single_clean_sentence(es) or not is_single_clean_sentence(cs):
                continue
            # Skip edits requiring essay-level context or pure punctuation/comma tweaks
            descs = " ".join((e.get("error_description") or "").lower() for e in eds)
            if any(k in descs for k in ("according to the context", "throughout the text", "following sentence", "previous sentence", "whole passage", "in the context")):
                continue
            etypes = [(e.get("error_type") or "") for e in eds]
            if all("Punctuation" in t or "Space" in t for t in etypes):
                continue
            # Skip comma-only differences
            if re.sub(r"\s*,\s*", " ", es).strip() == re.sub(r"\s*,\s*", " ", cs).strip():
                continue
            ratio = len(cs) / max(1, len(es))
            if ratio < 0.78 or ratio > 1.28:
                continue
            ed_cnt = token_edit_count(es, cs)
            if ed_cnt < 1 or ed_cnt > 4:
                continue
            max_sev = max((e.get("error_severity") or 0) for e in eds)
            if max_sev < 3:
                continue
            nk = norm_key(es)
            if nk in seen or nk in local_seen_err:
                continue
            local_seen_err.add(nk)
            err_candidates.append({
                "Source": es,
                "Reference": cs,
                "error_type": etypes[0] if etypes else "Grammar",
                "severity": max_sev,
            })

        # Extract error-free clean sentences from the same Chinese K12 essays
        src_text = (it.get("source") or "").replace("\r", " ").replace("\n", " ")
        tgt_text = (it.get("target") or "").replace("\r", " ").replace("\n", " ")
        tgt_sents = {s.strip() for s in re.split(r"(?<=[.?!])\s+", tgt_text) if s.strip()}
        for s in re.split(r"(?<=[.?!])\s+", src_text):
            s = s.strip()
            if s in tgt_sents and s not in err_sents_in_essay and is_single_clean_sentence(s) and 38 <= len(s) <= 150:
                nk = norm_key(s)
                if nk not in seen and nk not in local_seen_clean:
                    local_seen_clean.add(nk)
                    clean_candidates.append(s)

    return err_candidates, clean_candidates


def extract_coedit_gec(seen: Set[str]) -> List[Dict]:
    p = CORP_ROOT / "coedit_val.jsonl"
    out: List[Dict] = []
    local_seen: Set[str] = set()
    for line in p.read_text(encoding="utf-8").splitlines():
        if not line.strip():
            continue
        obj = json.loads(line)
        if obj.get("task") != "gec":
            continue
        raw_src = obj.get("src", "")
        if ":" not in raw_src:
            continue
        src = raw_src.split(":", 1)[1].strip()
        tgt = (obj.get("tgt") or "").strip()
        if src == tgt or not is_single_clean_sentence(src) or not is_single_clean_sentence(tgt):
            continue
        if '"' in src or "''" in src:
            continue
        if re.sub(r"\s*,\s*", " ", src).strip() == re.sub(r"\s*,\s*", " ", tgt).strip():
            continue
        ed_cnt = token_edit_count(src, tgt)
        if ed_cnt < 1 or ed_cnt > 4:
            continue
        nk = norm_key(src)
        if nk in seen or nk in local_seen:
            continue
        local_seen.add(nk)
        out.append({"Source": src, "Reference": tgt})
    return out


def build_grammar_v2(seen: Set[str]) -> List[Dict]:
    elem_err, elem_clean = extract_feanel(CORP_ROOT / "FEANEL" / "elementary.json", seen)
    sec_err, sec_clean = extract_feanel(CORP_ROOT / "FEANEL" / "secondary.json", seen)
    coedit_err = extract_coedit_gec(seen)

    print(f"Pool sizes -> FEANEL elem_err={len(elem_err)}, elem_clean={len(elem_clean)}, sec_err={len(sec_err)}, sec_clean={len(sec_clean)}, coedit_gec={len(coedit_err)}")

    RNG.shuffle(elem_err)
    RNG.shuffle(sec_err)
    RNG.shuffle(elem_clean)
    RNG.shuffle(sec_clean)
    RNG.shuffle(coedit_err)

    cases: List[Dict] = []
    idx = 1

    def add_case(group: str, src: str, ref: str):
        nonlocal idx
        cases.append({
            "Id": f"CKG{idx:03d}",
            "Kind": "grammar",
            "Group": group,
            "Source": src,
            "Answers": [ref],
            "Reference": ref,
            "Exact": True,
        })
        seen.add(norm_key(src))
        idx += 1

    for c in elem_err[:80]:
        add_case("FEANEL-中国小学错句", c["Source"], c["Reference"])
    for c in sec_err[:80]:
        add_case("FEANEL-中国中学错句", c["Source"], c["Reference"])
    for s in elem_clean[:20]:
        add_case("FEANEL-中国小学无错守门", s, s)
    for s in sec_clean[:20]:
        add_case("FEANEL-中国中学无错守门", s, s)
    for c in coedit_err[:40]:
        add_case("CoEdIT-综合语法错句", c["Source"], c["Reference"])

    return cases


def build_translation_v2(seen: Set[str], vocab: Set[str]) -> List[Dict]:
    # 1. GSM8K_zh (primary/junior math word problems)
    gsm_raw = json.loads((CORP_ROOT / "GSM8K_zh" / "GSM8K_zh.json").read_text(encoding="utf-8"))
    gsm_pool: List[Tuple[str, str]] = []
    for item in gsm_raw:
        en = (item.get("question") or "").strip()
        zh = (item.get("question_zh") or "").strip()
        if not en or not zh or "\n" in en or "\n" in zh:
            continue
        if 70 <= len(en) <= 240 and 25 <= len(zh) <= 160:
            if re.search(r"[\u4e00-\u9fff]", zh) and re.search(r"\d", en) and re.search(r"\d", zh):
                if norm_key(en) not in seen and norm_key(zh) not in seen:
                    gsm_pool.append((en, zh))
    RNG.shuffle(gsm_pool)

    # 2. Tatoeba-HSK cmn-eng (HSK level 1-4) filtered by ECDICT K12 vocabulary & K12 safety
    tatoeba_pool: List[Tuple[str, str]] = []
    tatoeba_seen: Set[str] = set()
    unsafe_re = re.compile(
        r"\b(?:fuck|shit|bitch|sex|rape|kill|murder|suicide|drug|cocaine|heroin|porn|nude|naked|casino|gambl|alcohol|drunk|beer|wine|whisky|cigarette|smoke|gun|shoot|die|dead|death|blood|hell|damn|stupid|idiot)\b|"
        r"死|杀|血|枪|毒|赌|酒|烟|脏|骂|笨蛋|蠢|傻|滚|肏|性|色情|自杀",
        re.I,
    )
    tatoeba_path = CORP_ROOT / "tatoeba" / "tatoeba_hsk_train.jsonl"
    for line in tatoeba_path.read_text(encoding="utf-8").splitlines():
        if not line.strip():
            continue
        obj = json.loads(line)
        lvl = obj.get("hsk-level", 0)
        if lvl not in (1, 2, 3, 4):
            continue
        en = re.sub(r"[\u00ad\u200b-\u200f\ufeff]", "", (obj.get("eng-txt") or "")).strip()
        zh = re.sub(r"[\u00ad\u200b-\u200f\ufeff]", "", (obj.get("cmn-txt") or "")).strip()
        if not en or not zh or "\n" in en or "\n" in zh:
            continue
        if not (24 <= len(en) <= 95 and 8 <= len(zh) <= 45):
            continue
        if en[-1] not in ".?!" or zh[-1] not in "。？！":
            continue
        if re.search(r"[A-Za-z]", zh) or re.search(r"[\u4e00-\u9fff]", en):
            continue
        if unsafe_re.search(en) or unsafe_re.search(zh):
            continue
        # Reject Traditional Chinese characters not in Simplified (quick heuristic)
        if re.search(r"[這來說個時會對過還們從國學關開點當動進經發問實無樣現見聽寫讀]", zh):
            continue
        words = [w.lower() for w in re.findall(r"[A-Za-z]+", en)]
        if len(words) < 6 or len(words) > 16:
            continue
        in_vocab = sum(1 for w in words if w in vocab or (len(w) > 3 and w.rstrip("s") in vocab))
        if in_vocab / len(words) < 0.80:
            continue
        nk = norm_key(en)
        if nk in seen or nk in tatoeba_seen or norm_key(zh) in seen:
            continue
        tatoeba_seen.add(nk)
        tatoeba_pool.append((en, zh))
    RNG.shuffle(tatoeba_pool)

    print(f"Translation pools -> GSM8K_zh={len(gsm_pool)}, Tatoeba-HSK-K12={len(tatoeba_pool)}")

    cases: List[Dict] = []
    idx = 1

    def add_trans(group: str, src: str, ref: str, direction: str):
        nonlocal idx
        cases.append({
            "Id": f"CKT{idx:03d}",
            "Kind": "translation",
            "Group": group,
            "Source": src,
            "Direction": direction,
            "Answers": [],
            "Reference": ref,
        })
        seen.add(norm_key(src))
        idx += 1

    for en, zh in gsm_pool[:50]:
        add_trans("GSM8K-小初数学应用题", en, zh, "EnglishToChinese")
    for en, zh in gsm_pool[50:100]:
        add_trans("GSM8K-小初数学应用题", zh, en, "ChineseToEnglish")

    half = min(50, len(tatoeba_pool) // 2)
    for en, zh in tatoeba_pool[:half]:
        add_trans("Tatoeba-K12日常短句", en, zh, "EnglishToChinese")
    for en, zh in tatoeba_pool[half:half * 2]:
        add_trans("Tatoeba-K12日常短句", zh, en, "ChineseToEnglish")

    return cases


def main() -> int:
    seen = load_existing_keys()
    vocab = load_k12_vocab()
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    gram = build_grammar_v2(seen)
    trans = build_translation_v2(seen, vocab)

    g_out = OUT_DIR / "ExternalK12Grammar_ChineseK12.jsonl"
    t_out = OUT_DIR / "ExternalK12Translation_Expanded.jsonl"

    g_out.write_text("\n".join(json.dumps(x, ensure_ascii=False) for x in gram) + "\n", encoding="utf-8")
    t_out.write_text("\n".join(json.dumps(x, ensure_ascii=False) for x in trans) + "\n", encoding="utf-8")

    print(f"Wrote {len(gram)} grammar cases -> {g_out}")
    print(f"Wrote {len(trans)} translation cases -> {t_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

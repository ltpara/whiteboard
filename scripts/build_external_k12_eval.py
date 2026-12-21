#!/usr/bin/env python3
"""
Build cleaned, deduplicated, stratified external K12 evaluation JSONL datasets
from downloaded public corpora in .build/external_corpora/.

Outputs:
  - ClassroomAi.Tests/Data/External/ExternalK12Translation.jsonl (200 cases)
  - ClassroomAi.Tests/Data/External/ExternalK12Grammar.jsonl     (240 cases)
"""

from __future__ import annotations

import csv
import html
import json
import pathlib
import random
import re
import sys
from typing import Dict, List, Optional, Set, Tuple

csv.field_size_limit(50_000_000)

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
CORP_ROOT = REPO_ROOT / ".build" / "external_corpora"
INTERNAL_DATA_DIR = REPO_ROOT / "ClassroomAi.Tests" / "Data"
OUT_DIR = INTERNAL_DATA_DIR / "External"

RNG = random.Random(20261221)


def norm_key(text: str) -> str:
    return re.sub(r"[^a-z0-9\u4e00-\u9fff]+", "", text.lower())


def load_internal_keys() -> Set[str]:
    keys: Set[str] = set()
    for p in INTERNAL_DATA_DIR.glob("*.jsonl"):
        for line in p.read_text(encoding="utf-8").splitlines():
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


def load_ecdict_zk_words() -> Set[str]:
    zk: Set[str] = set()
    p = CORP_ROOT / "ECDICT" / "ecdict.csv"
    if not p.exists():
        return zk
    with p.open("r", encoding="utf-8", errors="ignore") as f:
        reader = csv.DictReader(f)
        for row in reader:
            tag = (row.get("tag") or "").lower()
            w = (row.get("word") or "").strip().lower()
            if w and ("zk" in tag or "gk" in tag) and w.isalpha():
                zk.add(w)
    # Add basic function words / inflections
    zk.update(
        {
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
        }
    )
    return zk


def clean_ankichi_html(raw: str) -> str:
    # Ensure spacing around <mark> tags when adjacent to ASCII letters/digits
    s = re.sub(r"([A-Za-z0-9])<mark>", r"\1 <mark>", raw)
    s = re.sub(r"</mark>([A-Za-z0-9])", r"</mark> \1", s)
    s = re.sub(r"<br\s*/?>", " ", s, flags=re.I)
    s = re.sub(r"<[^>]+>", "", s)
    s = html.unescape(s)
    s = re.sub(r"\s+", " ", s).strip()
    # Fix accidental space before English punctuation
    s = re.sub(r"\s+([,.;:!?])", r"\1", s)
    # Strip leading numbering or parenthetical Chinese hints in English
    s = re.sub(r"^\d+[\.、\)]\s*", "", s)
    return s


def has_cjk(s: str) -> bool:
    return bool(re.search(r"[\u4e00-\u9fff]", s))


def has_latin(s: str) -> bool:
    return bool(re.search(r"[A-Za-z]", s))


def clean_text_basic(s: str) -> str:
    s = s.replace("\u3000", " ").replace("\xa0", " ")
    s = re.sub(r"[ \t]+", " ", s).strip()
    return s


def detokenize_english(tokens: List[str]) -> str:
    """Cleanly detokenize BEA-2019 / spaCy-tokenized English sentences."""
    if not tokens:
        return ""
    out: List[str] = []
    no_space_before = {
        ".", ",", "!", "?", ";", ":", ")", "]", "}", "%", "...", "..",
        "'s", "'re", "'ve", "'ll", "'d", "'m", "n't", "'t", "’s", "’re",
        "’ve", "’ll", "’d", "’m", "n’t",
    }
    no_space_after = {"(", "[", "{", "$", "£", "€", "#"}
    in_double_quote = False
    for i, tok in enumerate(tokens):
        t = tok
        if t == '"':
            if not in_double_quote:
                if out and out[-1] not in no_space_after:
                    out.append(" ")
                out.append('"')
                in_double_quote = True
            else:
                out.append('"')
                in_double_quote = False
            continue
        if not out:
            out.append(t)
            continue
        prev = out[-1]
        if (
            t in no_space_before
            or (t == "'" and prev.endswith("s"))
            or prev in no_space_after
            or (prev == '"' and in_double_quote)
            or (prev == "-" and len(out) >= 2 and out[-2].isalnum() and t.isalnum())
        ):
            out.append(t)
        elif t == "-" and prev.isalnum():
            out.append(t)
        else:
            out.append(" ")
            out.append(t)
    text = "".join(out)
    text = re.sub(r"\s+([,.;:!?])", r"\1", text)
    text = re.sub(r"\s+(n't|'s|'m|'re|'ve|'ll|'d)\b", r"\1", text, flags=re.I)
    text = re.sub(r"\b(do|does|did|ca|wo|sha|is|are|was|were|have|has|had|would|could|should|must|might)\s+n't\b", r"\1n't", text, flags=re.I)
    text = re.sub(r"\bcan\s+not\b", "cannot", text)
    text = re.sub(r"\s+", " ", text).strip()
    return text


def parse_bea19_m2(path: pathlib.Path) -> List[Dict]:
    """Parse official BEA-2019 M2 file, applying annotator 0 gold edits."""
    records: List[Dict] = []
    cur_tokens: Optional[List[str]] = None
    cur_edits: List[Tuple[int, int, str, str]] = []

    def flush():
        nonlocal cur_tokens, cur_edits
        if cur_tokens is None:
            return
        src_text = detokenize_english(cur_tokens)
        # Apply annotator-0 edits in reverse order
        real_edits = [e for e in cur_edits if e[0] >= 0 and e[2] != "noop" and e[2] != "UNK"]
        tgt_tokens = list(cur_tokens)
        offset = 0
        for s_idx, e_idx, etype, cor in sorted(real_edits, key=lambda x: (x[0], x[1])):
            cor_toks = cor.split() if cor else []
            tgt_tokens[s_idx + offset : e_idx + offset] = cor_toks
            offset += len(cor_toks) - (e_idx - s_idx)
        tgt_text = detokenize_english(tgt_tokens)
        records.append(
            {
                "source": src_text,
                "target": tgt_text,
                "edit_types": [e[2] for e in real_edits],
                "num_edits": len(real_edits),
            }
        )
        cur_tokens = None
        cur_edits = []

    for line in path.read_text(encoding="utf-8").splitlines():
        if not line.strip():
            flush()
        elif line.startswith("S "):
            flush()
            cur_tokens = line[2:].split()
            cur_edits = []
        elif line.startswith("A ") and cur_tokens is not None:
            parts = line[2:].split("|||")
            if len(parts) >= 6 and parts[5].strip() == "0":
                s_idx, e_idx = map(int, parts[0].split())
                cur_edits.append((s_idx, e_idx, parts[1].strip(), parts[2].strip()))
    flush()
    return records


def build_translation_dataset(seen_keys: Set[str]) -> List[Dict]:
    zk_words = load_ecdict_zk_words()
    cases: List[Dict] = []
    used: Set[str] = set(seen_keys)

    def try_add(group: str, direction: str, src: str, ref: str) -> bool:
        src = clean_text_basic(src)
        ref = clean_text_basic(ref)
        if not src or not ref:
            return False
        k = norm_key(src)
        if k in used or len(k) < 6:
            return False
        used.add(k)
        cases.append(
            {
                "Id": f"EXT_T{len(cases)+1:03d}",
                "Kind": "translation",
                "Group": group,
                "Source": src,
                "Direction": direction,
                "Answers": [],
                "Reference": ref,
            }
        )
        return True

    # ---- Load & clean AnkiChi_English (1,863 real K12 / Shanghai Gaokao pairs) ----
    ankichi_raw = json.loads((CORP_ROOT / "AnkiChi_English" / "1_Translation.json").read_text(encoding="utf-8"))
    ankichi_clean: List[Tuple[str, str]] = []
    for note in ankichi_raw.get("notes", []):
        fields = note.get("fields", [])
        if len(fields) < 2:
            continue
        zh = clean_ankichi_html(fields[0])
        en = clean_ankichi_html(fields[1])
        en = re.sub(r",([A-Za-z])", r", \1", en)
        zh = re.sub(r"[（(][^）)]*(?:用|词|句|语|式|翻译|[A-Za-z*]{1,})[^）)]*[）)]", "", zh).strip()
        if not zh or not en or not has_cjk(zh) or not has_latin(en):
            continue
        if has_cjk(en) or "/" in en or "（" in en or "【" in en or "[" in en:
            continue
        if len(en) < 22 or len(en) > 220 or len(zh) < 8 or len(zh) > 130:
            continue
        if len(zh) < len(en) * 0.22 or len(zh) > len(en) * 0.90:
            continue
        if not en[0].isupper() or en[-1] not in ".?!\"'":
            continue
        ankichi_clean.append((zh, en))

    # Stratify AnkiChi into short K12 basic (<=60 chars), medium Gaokao (61-125 chars), long complex (>125 chars)
    ankichi_short = [(z, e) for z, e in ankichi_clean if len(e) <= 60]
    ankichi_med = [(z, e) for z, e in ankichi_clean if 61 <= len(e) <= 125]
    ankichi_long = [(z, e) for z, e in ankichi_clean if len(e) > 125]
    RNG.shuffle(ankichi_short)
    RNG.shuffle(ankichi_med)
    RNG.shuffle(ankichi_long)

    # ---- Bucket 1: Primary-Junior Short K12 Sentences (60: 30 En->Zh + 30 Zh->En) filtered by ECDICT zk/gk ----
    en2zh_1, zh2en_1 = 0, 0
    for zh, en in ankichi_short:
        words = re.findall(r"[A-Za-z]+(?:'[A-Za-z]+)?", en)
        if not (5 <= len(words) <= 14):
            continue
        in_vocab = sum(1 for w in words if w.lower() in zk_words or w.lower().rstrip("s") in zk_words or w.lower().rstrip("ed") in zk_words or w.lower().rstrip("ing") in zk_words)
        if in_vocab / len(words) < 0.75:
            continue
        if en2zh_1 < 30:
            if try_add("基础短句-K12短句", "EnglishToChinese", en, zh):
                en2zh_1 += 1
        elif zh2en_1 < 30:
            if try_add("基础短句-K12短句", "ChineseToEnglish", zh, en):
                zh2en_1 += 1
        if en2zh_1 >= 30 and zh2en_1 >= 30:
            break

    # ---- Bucket 2: High School / Gaokao Parallel Sentences (80: 50 Zh->En + 30 En->Zh) ----
    zh2en_2, en2zh_2 = 0, 0
    for zh, en in ankichi_med:
        if zh2en_2 < 50:
            if try_add("高考句型-AnkiChi", "ChineseToEnglish", zh, en):
                zh2en_2 += 1
        elif en2zh_2 < 30:
            if try_add("高考句型-AnkiChi", "EnglishToChinese", en, zh):
                en2zh_2 += 1
        if zh2en_2 >= 50 and en2zh_2 >= 30:
            break

    # ---- Bucket 3: Complex Long Sentences & 2-Line Paragraph Layout (40: 20 En->Zh + 20 Zh->En) ----
    # 20 complex long single sentences + 20 two-line paragraphs (\n layout preservation test)
    en2zh_3, zh2en_3 = 0, 0
    idx = 0
    # First 10 En->Zh & 10 Zh->En long complex sentences
    while idx < len(ankichi_long) and (en2zh_3 < 10 or zh2en_3 < 10):
        zh, en = ankichi_long[idx]
        idx += 1
        if en2zh_3 < 10:
            if try_add("长难句与段落-AnkiChi", "EnglishToChinese", en, zh):
                en2zh_3 += 1
        elif zh2en_3 < 10:
            if try_add("长难句与段落-AnkiChi", "ChineseToEnglish", zh, en):
                zh2en_3 += 1

    # Next 10 En->Zh & 10 Zh->En 2-line paragraph pairs (tests multi-sentence & LAYOUT \n preservation)
    rem_med = [(z, e) for z, e in ankichi_med if norm_key(z) not in used and norm_key(e) not in used]
    p_idx = 0
    while p_idx + 1 < len(rem_med) and (en2zh_3 < 20 or zh2en_3 < 20):
        z1, e1 = rem_med[p_idx]
        z2, e2 = rem_med[p_idx + 1]
        p_idx += 2
        z_para = f"{z1}\n{z2}"
        e_para = f"{e1}\n{e2}"
        if en2zh_3 < 20:
            if try_add("多行排版段落-AnkiChi", "EnglishToChinese", e_para, z_para):
                en2zh_3 += 1
        elif zh2en_3 < 20:
            if try_add("多行排版段落-AnkiChi", "ChineseToEnglish", z_para, e_para):
                zh2en_3 += 1

    # ---- Bucket 4: Cross-Subject Science & Math Terms/Formulas (20: 10 En->Zh + 10 Zh->En) from MME-SCI ----
    # Align MMESCI_EN.tsv and MMESCI_ZH.tsv strictly by unique (category, l2-category, answer, numbers_tuple)
    en_tsv = CORP_ROOT / "MME-SCI" / "MMESCI_EN.tsv"
    zh_tsv = CORP_ROOT / "MME-SCI" / "MMESCI_ZH.tsv"

    def mme_sig(row: Dict[str, str]):
        q = re.sub(r"<image_\d+>", "", row.get("question", ""))
        nums = tuple(re.findall(r"\d+(?:\.\d+)?", q))
        if len(nums) < 2:
            return None
        return (row.get("category", ""), row.get("l2-category", ""), row.get("answer", ""), nums)

    en_by_sig: Dict[Tuple, List[Dict[str, str]]] = {}
    with en_tsv.open("r", encoding="utf-8") as f:
        for row in csv.DictReader(f, delimiter="\t"):
            s = mme_sig(row)
            if s:
                en_by_sig.setdefault(s, []).append(row)
    zh_by_sig: Dict[Tuple, List[Dict[str, str]]] = {}
    with zh_tsv.open("r", encoding="utf-8") as f:
        for row in csv.DictReader(f, delimiter="\t"):
            s = mme_sig(row)
            if s:
                zh_by_sig.setdefault(s, []).append(row)

    sci_candidates: List[Tuple[str, str, str]] = []
    for s, elist in en_by_sig.items():
        zlist = zh_by_sig.get(s, [])
        if len(elist) != 1 or len(zlist) != 1:
            continue
        er, zr = elist[0], zlist[0]
        cat = er.get("category", "sci")
        q_en = re.sub(r"<image_\d+>\s*", "", er.get("question", "")).strip()
        q_zh = re.sub(r"<image_\d+>\s*", "", zr.get("question", "")).strip()
        q_en = re.sub(r"\s+", " ", q_en)
        q_zh = re.sub(r"\s+", " ", q_zh)
        if not q_en or not q_zh or "<" in q_en or "<" in q_zh:
            continue
        if not (65 <= len(q_en) <= 280 and 25 <= len(q_zh) <= 180):
            continue
        if has_cjk(q_en):
            continue
        sci_candidates.append((cat, q_en, q_zh))

    # Balance MME-SCI across subjects (math / phy / che / bio)
    sci_by_cat: Dict[str, List[Tuple[str, str, str]]] = {}
    for item in sci_candidates:
        sci_by_cat.setdefault(item[0], []).append(item)
    for lst in sci_by_cat.values():
        RNG.shuffle(lst)
    balanced_sci: List[Tuple[str, str, str]] = []
    for i in range(max(len(v) for v in sci_by_cat.values())):
        for cat in sorted(sci_by_cat.keys()):
            if i < len(sci_by_cat[cat]):
                balanced_sci.append(sci_by_cat[cat][i])

    en2zh_4, zh2en_4 = 0, 0
    for cat, q_en, q_zh in balanced_sci:
        if en2zh_4 < 10:
            if try_add(f"学科公式术语-MMESCI-{cat}", "EnglishToChinese", q_en, q_zh):
                en2zh_4 += 1
        elif zh2en_4 < 10:
            if try_add(f"学科公式术语-MMESCI-{cat}", "ChineseToEnglish", q_zh, q_en):
                zh2en_4 += 1
        if en2zh_4 >= 10 and zh2en_4 >= 10:
            break

    print(
        f"[Translation] Built {len(cases)} cases: "
        f"Basic={en2zh_1}+{zh2en_1}, Gaokao={zh2en_2}+{en2zh_2}, "
        f"Complex/Para={en2zh_3}+{zh2en_3}, Science={en2zh_4}+{zh2en_4}"
    )
    return cases


def extract_gaokao_ec_sentences() -> List[Dict]:
    """Extract clean, verified single-sentence error pairs (with optional prev Context) from GAOKAO-Bench."""
    gk_path = CORP_ROOT / "GAOKAO-Bench" / "Data" / "Subjective_Questions" / "2012-2022_English_Language_Error_Correction.json"
    data = json.loads(gk_path.read_text(encoding="utf-8"))
    results: List[Dict] = []

    for ex in data.get("example", []):
        q = ex.get("question", "")
        ans = ex.get("answer", "")
        year = ex.get("year", "")
        # Passage starts after "不计分。" or "不计分"
        m = re.search(r"不计分[。.]?\s*(.*)", q, flags=re.S)
        if not m:
            continue
        passage = m.group(1).strip()
        passage = re.sub(r"\s+", " ", passage)
        passage = passage.replace("’", "'").replace("“", '"').replace("”", '"')
        # Remove Chinese glosses like (瓷器)
        passage = re.sub(r"\s*[（(][^）)]*[\u4e00-\u9fff][^）)]*[）)]\s*", " ", passage)
        passage = re.sub(r"\s+", " ", passage).strip()

        # Split into sentences cleanly
        sents = re.split(r"(?<=[.!?])\s+(?=[A-Z\"])", passage)
        # Parse answer lines; mark any unparsed edit slot so we only keep sentences
        # that are NOT adjacent to/affected by unparsed answers (preventing half-corrected gold targets).
        raw_ans_lines = [l.strip() for l in ans.splitlines() if l.strip()]
        edits_spec: List[Tuple[str, str, str]] = []
        for line in raw_ans_lines:
            m_sub = re.match(r"^([A-Za-z']+)\s*改[为成]\s*([A-Za-z']+)$", line)
            if m_sub:
                edits_spec.append(("sub", m_sub.group(1), m_sub.group(2)))
                continue
            m_del = re.match(r"^去掉\s*([A-Za-z']+)\s*前的\s*([A-Za-z']+)$", line)
            if m_del:
                edits_spec.append(("del_before", m_del.group(2), m_del.group(1)))
                continue
            m_ins = re.match(r"^在\s*([A-Za-z']+)\s*前加\s*([A-Za-z']+)$", line)
            if m_ins:
                edits_spec.append(("ins_before", m_ins.group(2), m_ins.group(1)))
                continue
            edits_spec.append(("unknown", line, ""))

        # Map parsed edits to sentence indices; also record unknown tokens to avoid half-corrected targets
        unknown_words: Set[str] = set()
        for kind, a, _ in edits_spec:
            if kind == "unknown":
                for tok in re.findall(r"[A-Za-z]{3,}", a):
                    unknown_words.add(tok.lower())

        sent_idx = 0
        sent_edits: Dict[int, List[Tuple[str, str, str]]] = {}
        tainted_sents: Set[int] = set()
        for idx_e, (kind, a, b) in enumerate(edits_spec):
            if kind == "unknown":
                tainted_sents.add(sent_idx)
                tainted_sents.add(sent_idx + 1)
                continue
            found_i = None
            for i in range(sent_idx, len(sents)):
                s = sents[i]
                if kind == "sub" and re.search(rf"\b{re.escape(a)}\b", s, flags=re.I):
                    found_i = i
                    break
                if kind == "del_before" and re.search(rf"\b{re.escape(a)}\s+{re.escape(b)}\b", s, flags=re.I):
                    found_i = i
                    break
                if kind == "ins_before" and re.search(rf"\b{re.escape(b)}\b", s, flags=re.I):
                    found_i = i
                    break
            if found_i is not None:
                sent_edits.setdefault(found_i, []).append((kind, a, b))
                sent_idx = found_i

        # Also taint any sentence containing an unknown-edit word
        for i, s in enumerate(sents):
            s_words = {w.lower() for w in re.findall(r"[A-Za-z]{3,}", s)}
            if s_words & unknown_words:
                tainted_sents.add(i)

        # Only keep clean, untainted sentences with 1-2 complete edits
        corrected_sents = list(sents)
        clean_sent_indices: Set[int] = set()
        for i, s in enumerate(sents):
            if i not in sent_edits and i not in tainted_sents and not re.search(r"[0-9_\\^/]|agternoon|cupswithout|[a-z][A-Z]|\s+,", s):
                clean_sent_indices.add(i)
            if i not in sent_edits or i in tainted_sents:
                continue
            if re.search(r"[0-9_\\^/]|agternoon|cupswithout|[a-z][A-Z]|\s+,", s):
                continue
            if len(s) < 25 or len(s) > 190:
                continue
            tgt = s
            valid = True
            for kind, a, b in sent_edits[i]:
                if kind == "sub":
                    if a.lower() in {"he", "she", "him", "her", "his", "it", "they", "them", "their", "we", "us", "i", "me"} and b.lower() in {"he", "she", "him", "her", "his", "it", "they", "them", "their", "we", "us", "i", "me"}:
                        valid = False
                        break
                    def repl(match, dst=b):
                        w = match.group(0)
                        return dst.capitalize() if w[0].isupper() else dst
                    new_tgt, cnt = re.subn(rf"\b{re.escape(a)}\b", repl, tgt, count=1, flags=re.I)
                    if cnt != 1:
                        valid = False
                        break
                    tgt = new_tgt
                elif kind == "del_before":
                    new_tgt, cnt = re.subn(rf"\b{re.escape(a)}\s+({re.escape(b)})\b", r"\1", tgt, count=1, flags=re.I)
                    if cnt != 1:
                        valid = False
                        break
                    tgt = new_tgt
                elif kind == "ins_before":
                    new_tgt, cnt = re.subn(rf"\b({re.escape(b)})\b", rf"{a} \1", tgt, count=1, flags=re.I)
                    if cnt != 1:
                        valid = False
                        break
                    tgt = new_tgt
            if valid and tgt != s and len(sent_edits[i]) <= 2:
                corrected_sents[i] = tgt
                clean_sent_indices.add(i)
                prev_ctx = corrected_sents[i - 1] if (i > 0 and (i - 1) in clean_sent_indices and len(corrected_sents[i - 1]) <= 160) else ""
                results.append(
                    {
                        "year": year,
                        "source": s,
                        "target": tgt,
                        "context": prev_ctx,
                        "num_edits": len(sent_edits[i]),
                    }
                )
    return results


def perturb_sentence(src: str, tgt: str) -> Optional[Tuple[str, str]]:
    """Apply simple anti-contamination entity/time/subject perturbation preserving exact grammar error."""
    swaps = [
        (r"\bmy father\b", "my uncle"),
        (r"\bmy mother\b", "my aunt"),
        (r"\bmy friend\b", "my cousin"),
        (r"\bmy classmates\b", "my teammates"),
        (r"\bBeijing\b", "Hangzhou"),
        (r"\bLondon\b", "Bristol"),
        (r"\bBritain\b", "Ireland"),
        (r"\bChina\b", "Canada"),
        (r"\byesterday\b", "last Tuesday"),
        (r"\bSunday\b", "Saturday"),
        (r"\bSaturday\b", "Friday"),
        (r"\bschool\b", "library"),
        (r"\bteacher\b", "coach"),
        (r"\bparents\b", "grandparents"),
        (r"\bdog\b", "puppy"),
        (r"\bcat\b", "kitten"),
        (r"\btea\b", "coffee"),
        (r"\btown\b", "village"),
        (r"\bcity\b", "town"),
        (r"\bsummer\b", "autumn"),
        (r"\bwinter\b", "spring"),
    ]
    new_src, new_tgt = src, tgt
    changed = False
    for pat, rep in swaps:
        if re.search(pat, new_src) and re.search(pat, new_tgt):
            new_src = re.sub(pat, rep, new_src, count=1)
            new_tgt = re.sub(pat, rep, new_tgt, count=1)
            changed = True
            break
    if changed and new_src != src and new_tgt != tgt:
        return new_src, new_tgt
    return None


def make_asr_style(src: str, tgt: str) -> Tuple[str, str]:
    """Simulate SenseVoice ASR output: strip trailing period and/or lowercase non-I start."""
    s = src.rstrip()
    t = tgt.rstrip()
    if s.endswith(".") and t.endswith("."):
        s = s[:-1]
        t = t[:-1]
    return s, t


def filter_bea_err(records: List[Dict], min_w: int, max_w: int) -> List[Dict]:
    out = []
    # Require at least one genuine grammar/spelling/collocation edit (not punctuation/orthography-only)
    trivial_types = {"M:PUNCT", "R:PUNCT", "U:PUNCT", "R:ORTH", "R:OTHER"}
    for r in records:
        if not (1 <= r["num_edits"] <= 3):
            continue
        if all(t in trivial_types for t in r["edit_types"]):
            continue
        src, tgt = r["source"], r["target"]
        if src == tgt:
            continue
        words = src.split()
        if not (min_w <= len(words) <= max_w):
            continue
        if len(src) > 220 or re.search(r"[\"“”()\[\]{}<>/\\|*_]", src):
            continue
        if not src[0].isupper() or src[-1] not in ".?!":
            continue
        # Skip British-only spelling traps that conflict with US K12 norms
        if re.search(r"\b(colour|favour|neighbour|centre|theatre|travelling|cancelled|programme|realise|organise)\b", tgt, flags=re.I):
            continue
        out.append(r)
    return out


def filter_bea_clean(records: List[Dict], min_w: int, max_w: int) -> List[Dict]:
    out = []
    for r in records:
        if r["num_edits"] != 0 or r["source"] != r["target"]:
            continue
        src = r["source"]
        words = src.split()
        if not (min_w <= len(words) <= max_w):
            continue
        if len(src) > 200 or re.search(r"[\"“”()\[\]{}<>/\\|*_0-9]", src):
            continue
        if not src[0].isupper() or src[-1] not in ".?!":
            continue
        if re.search(r"\b(colour|favour|neighbour|centre|theatre|travelling|cancelled|programme|realise|organise|whilst|amongst)\b", src, flags=re.I):
            continue
        out.append(r)
    return out


def build_grammar_dataset(seen_keys: Set[str]) -> List[Dict]:
    m2_dir = CORP_ROOT / "wi_locness_official" / "wi+locness" / "m2"
    a_dev = parse_bea19_m2(m2_dir / "A.dev.gold.bea19.m2")
    b_dev = parse_bea19_m2(m2_dir / "B.dev.gold.bea19.m2")
    n_dev = parse_bea19_m2(m2_dir / "N.dev.gold.bea19.m2")

    cases: List[Dict] = []
    used: Set[str] = set(seen_keys)

    def try_add(group: str, src: str, ref: str, context: str = "", is_clean: bool = False) -> bool:
        src = clean_text_basic(src)
        ref = clean_text_basic(ref)
        context = clean_text_basic(context)
        k = norm_key(src)
        if not src or not ref or k in used or len(k) < 10:
            return False
        used.add(k)
        cases.append(
            {
                "Id": f"EXT_G{len(cases)+1:03d}",
                "Kind": "grammar",
                "Group": group,
                "Source": src,
                "Context": context,
                "Answers": [ref],
                "Exact": True,
                "Reference": ref,
            }
        )
        return True

    # ---- Bucket 1: CEFR-A (50 errors) ----
    a_errs = filter_bea_err(a_dev, 7, 26)
    RNG.shuffle(a_errs)
    c_a = 0
    a_leftover = []
    for r in a_errs:
        if c_a < 50:
            if try_add("CEFR-A-小学初中", r["source"], r["target"]):
                c_a += 1
        else:
            a_leftover.append(r)

    # ---- Bucket 2: CEFR-B (50 errors) ----
    b_errs = filter_bea_err(b_dev, 10, 32)
    RNG.shuffle(b_errs)
    c_b = 0
    b_leftover = []
    for r in b_errs:
        if c_b < 50:
            if try_add("CEFR-B-高中进阶", r["source"], r["target"]):
                c_b += 1
        else:
            b_leftover.append(r)

    # ---- Bucket 3: Gaokao Error Correction Split Sentences (40 errors, 15 with Context) ----
    gk_items = extract_gaokao_ec_sentences()
    RNG.shuffle(gk_items)
    c_gk, c_gk_ctx = 0, 0
    gk_leftover = []
    for item in gk_items:
        if c_gk < 40:
            use_ctx = item["context"] if (c_gk_ctx < 15 and item["context"]) else ""
            grp = "高考改错-带Context" if use_ctx else "高考改错-单句"
            if try_add(grp, item["source"], item["target"], context=use_ctx):
                c_gk += 1
                if use_ctx:
                    c_gk_ctx += 1
        else:
            gk_leftover.append(item)

    # ---- Bucket 4: Anti-Contamination Perturbed Gaokao (20) + ASR No-Punctuation Style (20) ----
    c_pert = 0
    # Perturb from leftover Gaokao + A/B leftovers
    for item in gk_leftover + [{"source": r["source"], "target": r["target"]} for r in a_leftover + b_leftover]:
        if c_pert >= 20:
            break
        res = perturb_sentence(item["source"], item["target"])
        if res:
            if try_add("反污染微扰错句", res[0], res[1]):
                c_pert += 1

    c_asr = 0
    asr_pool = [r for r in (a_leftover[10:] + b_leftover[10:]) if not any("PUNCT" in et for et in r["edit_types"])]
    RNG.shuffle(asr_pool)
    for r in asr_pool:
        if c_asr >= 20:
            break
        s_asr, t_asr = make_asr_style(r["source"], r["target"])
        if s_asr != t_asr:
            if try_add("ASR口语无标点错句", s_asr, t_asr):
                c_asr += 1

    # ---- Bucket 5: Clean Guard Set (60 correct sentences: 40 LOCNESS Native + 20 CEFR-C Advanced Noop) ----
    c_dev = parse_bea19_m2(m2_dir / "C.dev.gold.bea19.m2")
    n_clean = filter_bea_clean(n_dev, 8, 28)
    c_clean = filter_bea_clean(c_dev, 8, 26)
    RNG.shuffle(n_clean)
    RNG.shuffle(c_clean)

    c_n, c_ab = 0, 0
    for r in n_clean:
        if c_n >= 40:
            break
        if try_add("无错守门-LOCNESS母语", r["source"], r["source"], is_clean=True):
            c_n += 1
    for r in c_clean:
        if c_ab >= 20:
            break
        if try_add("无错守门-WI高级无错句", r["source"], r["source"], is_clean=True):
            c_ab += 1

    print(
        f"[Grammar] Built {len(cases)} cases: "
        f"CEFR-A={c_a}, CEFR-B={c_b}, Gaokao={c_gk}(ctx={c_gk_ctx}), "
        f"Perturbed={c_pert}, ASR={c_asr}, CleanGuard={c_n}+{c_ab}"
    )
    return cases


def main() -> int:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    seen = load_internal_keys()
    print(f"Loaded {len(seen)} normalized keys from internal Data/*.jsonl for deduplication.")

    trans_cases = build_translation_dataset(seen)
    gram_cases = build_grammar_dataset(seen)

    trans_out = OUT_DIR / "ExternalK12Translation.jsonl"
    gram_out = OUT_DIR / "ExternalK12Grammar.jsonl"

    with trans_out.open("w", encoding="utf-8", newline="\n") as f:
        for c in trans_cases:
            f.write(json.dumps(c, ensure_ascii=False) + "\n")

    with gram_out.open("w", encoding="utf-8", newline="\n") as f:
        for c in gram_cases:
            f.write(json.dumps(c, ensure_ascii=False) + "\n")

    print(f"Wrote {len(trans_cases)} translation cases -> {trans_out}")
    print(f"Wrote {len(gram_cases)} grammar cases -> {gram_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

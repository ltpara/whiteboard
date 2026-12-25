#!/usr/bin/env python3
r"""
Build targeted Stage 2 K12 refinement dataset (stage2_k12_targeted.jsonl)
designed specifically to close the remaining Stage 1 gaps while preserving
our 3/100 clean false-positive rate and 0% eval leakage:

  1. Multi-error full correction (2-5 edits/sentence) mined from FRESH unused
     Stage 1 broad pools (FEANEL, W&I, REALEC, CoEdIT, C4_multi) so 2B fixes
     ALL errors in a sentence instead of stopping after the 1st error.
  2. Targeted K12 blind-spot slices (collocation/verb-prep, missing copula/aux,
     cross-clause/time-marker tense, spelling+capitalization+confusables).
  3. Dense STEM / Chemistry / Math LaTeX -> plain-text translation pairs
     (curing the 2 empty chemistry LaTeX outputs while keeping exact digits).
  4. High-purity K12 Clean Guards (~23% of grammar) + ASR & style-trap guards.
  5. Bidirectional K12 translation anchor (GSM8K + Tatoeba + multi-line + STEM).
"""

from __future__ import annotations

import argparse
import difflib
import json
import pathlib
import random
import re
from collections import Counter
from typing import Dict, List, Set, Tuple

import build_finetune_dataset as base

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
PROCESSED = REPO_ROOT / ".build" / "finetune_corpora" / "processed"
RNG = random.Random(20261223)

TOK_RE = re.compile(r"[A-Za-z0-9']+|[.,!?;:\-\"()]")


def count_edit_spans(src: str, tgt: str) -> int:
    s, t = TOK_RE.findall(src), TOK_RE.findall(tgt)
    return sum(1 for tag, *_ in difflib.SequenceMatcher(None, s, t).get_opcodes() if tag != "equal")


def extract_user_src(rec: Dict) -> str:
    u = rec["messages"][1]["content"]
    if u.startswith("Student: "):
        return u[len("Student: "):].strip()
    m = re.search(r"<text>\r?\n(.*?)\r?\n</text>", u, re.S)
    if m:
        return m.group(1).strip()
    return u.strip()


def extract_assistant_tgt(rec: Dict) -> str:
    return rec["messages"][2]["content"].strip()


def is_grammar_rec(rec: Dict) -> bool:
    return rec["messages"][1]["content"].startswith("Student: ")


# Regex patterns targeting the 4 blind spots found in the 448-case Stage 1 audit:
# (a) Verb/preposition collocations & idioms
COLLOC_RE = re.compile(
    r"\b(?:pay attention|point of view|contribute to|tend to|work as|working as|do .+ favor|"
    r"make .+ happy|make .+ feel|interested in|good at|different from|depend on|listen to|"
    r"look forward to|be used to|used to|aside from|head(?:ed)? (?:for|to)|in accordance with|"
    r"belong to|consist of|take care of|proud of|afraid of|instead of|because of|thanks to|"
    r"in depth|by chance|on the beach|at night|in the past|at the end of|on a .+ scale|"
    r"go (?:swimming|shopping|skiing|skating|fishing|camping|hiking|snowboarding)|"
    r"have a (?:party|headache|cold|fever|rest|look|good time)|take (?:medicine|a bus|photos)|"
    r"do (?:homework|housework|sports|exercise|business|research)|make (?:friends|progress|mistakes|money|decisions|a plan))\b",
    re.I,
)
# (b) Cross-clause / time-marker tense & modal consistency
TENSE_RE = re.compile(
    r"\b(?:since \d{4}|since (?:then|last|childhood|I was)|next (?:week|month|year|summer|weekend)|"
    r"last (?:night|week|month|year|summer|Tuesday|Monday)|yesterday|ago|when I was|while .+ was|"
    r"whenever|before I|after I|by the time|already|for (?:two|three|four|five|ten|\d+) years|"
    r"in the future|tomorrow|would have|could have|should have|had been|has been|have been)\b",
    re.I,
)
# (c) Missing copula / auxiliary / fragment / double-negative / conjunction pairs
STRUCT_RE = re.compile(
    r"\b(?:there (?:is|are|was|were|will be|has been|have been)|not only .+ but also|"
    r"neither .+ nor|either .+ or|none of|although|though|even though|as everyone knows|"
    r"it is .+ (?:for|of) .+ to|it makes .+ (?:happy|sad|angry|excited)|"
    r"want to|wanted to|need to|have to|be able to|so .+ that|too .+ to)\b",
    re.I,
)


def build_stem_latex_plain_pairs(forbidden: Set[str]) -> List[Dict]:
    r"""
    Generate diverse K12 Chemistry / Physics / Math translation pairs whose SOURCE
    contains dense LaTeX markup (\(...\), $...$, _{}, ^{}, \circ C, \frac, \sqrt)
    and whose TARGET is clean plain text with zero LaTeX symbols and exact digits.
    """
    chem_templates = [
        (
            r"In a closed container of volume \({vol}L\) at \({temp}^\circ C\), \({c1}mol\) of \({g1}\) and \({c2}mol\) of \({g2}\) react to reach equilibrium.",
            "在容积为 {vol}L 的密闭容器中，于 {temp}°C 条件下，{c1}mol 的 {g1_p} 与 {c2}mol 的 {g2_p} 发生反应并达到平衡。",
        ),
        (
            r"At room temperature, adjust the pH of a \({salt}\) solution and measure the concentration fraction of \({ion}\) species as a function of pH. Given \(K_{{sp}}[{ppt}] = {ksp}\).",
            "室温下，调节 {salt_p} 溶液的 pH，测定含 {ion_p} 微粒的浓度分数随 pH 的变化情况。已知 Ksp[{ppt_p}] = {ksp_p}。",
        ),
        (
            r"Calculate the molar concentration of \({acid}\) when \({m}g\) of solid is dissolved in \({vol}mL\) of water at \({temp}^\circ C\).",
            "计算在 {temp}°C 时，将 {m}g 固体溶解在 {vol}mL 水中所得 {acid_p} 溶液的物质的量浓度。",
        ),
        (
            r"Given \(pH = {ph_acid}\) for an acidic \({acid}\) solution at \(25^\circ C\), determine the concentration of \(H^{{+}}\) ions in \(mol/L\).",
            "已知 25°C 时某酸性 {acid_p} 溶液的 pH = {ph_acid}，求溶液中 H+ 离子的浓度（单位：mol/L）。",
        ),
        (
            r"Given \(pH = {ph_base}\) for an alkaline \({base_l}\) solution at \(25^\circ C\), determine the concentration of \(OH^{{-}}\) ions in \(mol/L\).",
            "已知 25°C 时某碱性 {base_p} 溶液的 pH = {ph_base}，求溶液中 OH- 离子的浓度（单位：mol/L）。",
        ),
        (
            r"When \({c1}mol\) of \({g1}\) reacts completely with excess \({g2}\) at \({temp}^\circ C\), \({q}kJ\) of heat is released.",
            "在 {temp}°C 时，{c1}mol {g1_p} 与过量 {g2_p} 完全反应，放出 {q}kJ 的热量。",
        ),
        (
            r"Let $A$ and $B$ be two independent events with $P(A) = {pa}$ and $P(B) = {pb}$. Find $P(A \cup B)$ and $P(\overline{{A}})$.",
            "设 A 和 B 为两个相互独立事件，已知 P(A) = {pa}，P(B) = {pb}，求 P(A∪B) 和 P(Ā)。",
        ),
        (
            r"Solve the quadratic equation \(x^2 - {b}x + {c} = 0\) and verify that \(x_1 + x_2 = {b}\) and \(x_1 x_2 = {c}\).",
            "解一元二次方程 x^2 - {b}x + {c} = 0，并验证 x1 + x2 = {b} 且 x1·x2 = {c}。",
        ),
        (
            r"A particle moves along a straight line with initial velocity \(v_0 = {v0} m/s\) and constant acceleration \(a = {acc} m/s^2\) for \(t = {t} s\).",
            "一质点沿直线运动，初速度 v0 = {v0} m/s，恒定加速度 a = {acc} m/s^2，运动时间 t = {t} s。",
        ),
        (
            r"If \(\frac{{a}}{{b}} = \frac{{{p}}}{{{q}}}\) and \(a + b = {s}\), calculate the exact value of \(\sqrt{{a^2 + b^2}}\).",
            "若 a/b = {p}/{q} 且 a + b = {s}，求 √(a^2 + b^2) 的精确值。",
        ),
        (
            r"Under standard pressure, the decomposition reaction \({rxn}\) has an enthalpy change \(\Delta H = +{q} kJ/mol\).",
            "在标准大气压下，分解反应 {rxn_p} 的焓变 ΔH = +{q} kJ/mol。",
        ),
    ]

    zh_en_templates = [
        (
            r"室温下，向 {vol}mL 浓度为 {c1}mol/L 的 {acid_p} 溶液中逐滴加入 {base_p} 溶液，测得溶液 pH 变化曲线如下。已知 K_{{a}} = {ksp}。",
            "At room temperature, a {base_p} solution is added dropwise to {vol} mL of {c1} mol/L {acid_p} solution, and the pH curve is measured as follows. Given Ka = {ksp_p}.",
        ),
        (
            r"在容积为 {vol}L 的恒容密闭容器中，{temp}^\circ C 下充入 {c1}mol {g1} 和 {c2}mol {g2}，经过 {t}min 后达到化学平衡。",
            "In a constant-volume closed container of {vol} L at {temp}°C, {c1} mol of {g1_p} and {c2} mol of {g2_p} are introduced, reaching chemical equilibrium after {t} min.",
        ),
        (
            r"已知函数 $f(x) = {a}x^2 - {b}x + {c}$，求当 $x \in [{p}, {q}]$ 时 $f(x)$ 的最大值与最小值。",
            "Given the function f(x) = {a}x^2 - {b}x + {c}, find the maximum and minimum values of f(x) for x in [{p}, {q}].",
        ),
        (
            r"质量为 {m}kg 的物体在倾角为 {deg}^\circ 的光滑斜面上由静止下滑，已知重力加速度 g = 9.8 m/s^2，求下滑 {t}s 后的速度。",
            "An object of mass {m} kg slides from rest down a smooth inclined plane at an angle of {deg}°. Given gravitational acceleration g = 9.8 m/s^2, find its velocity after {t} s.",
        ),
        (
            r"已知 \(K_{{sp}}[{ppt}] = {ksp}\)，计算 {temp}^\circ C 下 {ppt_p} 饱和溶液中金属离子的浓度（mol/L）。",
            "Given Ksp[{ppt_p}] = {ksp_p}, calculate the metal ion concentration (in mol/L) in a saturated {ppt_p} solution at {temp}°C.",
        ),
    ]

    gas_pairs = [
        (r"SO_{2}", "SO2", r"O_{2}", "O2"),
        (r"N_{2}", "N2", r"H_{2}", "H2"),
        (r"CO", "CO", r"H_{2}O(g)", "H2O(g)"),
        (r"NO", "NO", r"O_{2}", "O2"),
        (r"H_{2}", "H2", r"I_{2}(g)", "I2(g)"),
        (r"CO", "CO", r"Cl_{2}", "Cl2"),
    ]
    salts = [
        (r"AlCl_{3}", "AlCl3", "Al", "Al", r"Al(OH)_{3}", "Al(OH)3"),
        (r"CuSO_{4}", "CuSO4", "Cu", "Cu", r"Cu(OH)_{2}", "Cu(OH)2"),
        (r"ZnCl_{2}", "ZnCl2", "Zn", "Zn", r"Zn(OH)_{2}", "Zn(OH)2"),
        (r"MgCl_{2}", "MgCl2", "Mg", "Mg", r"Mg(OH)_{2}", "Mg(OH)2"),
        (r"FeCl_{3}", "FeCl3", "Fe", "Fe", r"Fe(OH)_{3}", "Fe(OH)3"),
        (r"AgNO_{3}", "AgNO3", "Ag", "Ag", r"AgCl", "AgCl"),
    ]
    acids = [(r"H_{2}SO_{4}", "H2SO4"), (r"HCl", "HCl"), (r"HNO_{3}", "HNO3"), (r"CH_{3}COOH", "CH3COOH"), (r"H_{3}PO_{4}", "H3PO4")]
    bases = [(r"NaOH", "NaOH"), (r"KOH", "KOH"), (r"Ca(OH)_{2}", "Ca(OH)2"), (r"NH_{3}\cdot H_{2}O", "NH3·H2O")]
    rxns = [
        (r"CaCO_{3}(s) \rightarrow CaO(s) + CO_{2}(g)", "CaCO3(s) -> CaO(s) + CO2(g)"),
        (r"2H_{2}O_{2} \rightarrow 2H_{2}O + O_{2}", "2H2O2 -> 2H2O + O2"),
        (r"2KClO_{3} \rightarrow 2KCl + 3O_{2}", "2KClO3 -> 2KCl + 3O2"),
        (r"N_{2}O_{4}(g) \rightleftharpoons 2NO_{2}(g)", "N2O4(g) <=> 2NO2(g)"),
    ]
    ksps = [
        (r"1.8 \times 10^{-5}", "1.8×10^-5"),
        (r"2.5 \times 10^{-10}", "2.5×10^-10"),
        (r"4.0 \times 10^{-16}", "4.0×10^-16"),
        (r"1.2 \times 10^{-8}", "1.2×10^-8"),
        (r"3.6 \times 10^{-12}", "3.6×10^-12"),
    ]

    recs: List[Dict] = []
    seen: Set[str] = set()
    for i in range(250):
        g1, g1_p, g2, g2_p = RNG.choice(gas_pairs)
        salt, salt_p, ion, ion_p, ppt, ppt_p = RNG.choice(salts)
        acid, acid_p = RNG.choice(acids)
        base_l, base_p = RNG.choice(bases)
        rxn, rxn_p = RNG.choice(rxns)
        ksp, ksp_p = RNG.choice(ksps)
        ctx = dict(
            vol=RNG.choice([1, 2, 4, 5, 10, 50, 100, 250, 500]),
            temp=RNG.choice([25, 100, 200, 350, 450, 600, 750]),
            c1=RNG.choice([0.1, 0.2, 0.5, 1.0, 2.0, 4.0]),
            c2=RNG.choice([0.2, 0.4, 0.8, 1.5, 3.0]),
            g1=g1, g1_p=g1_p, g2=g2, g2_p=g2_p,
            salt=salt, salt_p=salt_p, ion=ion, ion_p=ion_p, ppt=ppt, ppt_p=ppt_p,
            acid=acid, acid_p=acid_p, base_l=base_l, base_p=base_p, rxn=rxn, rxn_p=rxn_p,
            ksp=ksp, ksp_p=ksp_p,
            m=RNG.choice([2, 4, 5, 10, 12, 15, 20, 40]),
            ph_acid=RNG.choice([1, 2, 3, 4, 5]),
            ph_base=RNG.choice([9, 10, 11, 12, 13]),
            q=RNG.choice([45, 92, 120, 178, 240, 310]),
            pa=RNG.choice([0.2, 0.3, 0.4, 0.5, 0.7]),
            pb=RNG.choice([0.25, 0.35, 0.45, 0.6, 0.8]),
            a=RNG.choice([1, 2, 3]),
            b=RNG.choice([3, 5, 6, 7, 8, 9]),
            c=RNG.choice([2, 4, 6, 8, 10, 12]),
            v0=RNG.choice([2, 4, 5, 8, 10, 12]),
            acc=RNG.choice([1.5, 2, 2.5, 3, 4]),
            t=RNG.choice([2, 3, 4, 5, 6, 8, 10]),
            p=RNG.choice([1, 2, 3, 4]),
            s=RNG.choice([15, 20, 25, 30, 35]),
            deg=RNG.choice([30, 37, 45, 53, 60]),
        )
        en_t, zh_t = chem_templates[i % len(chem_templates)]
        src, tgt = en_t.format(**ctx), zh_t.format(**ctx)
        k = base.norm_key(src)
        tk = base.norm_key(tgt)
        if k not in forbidden and tk not in forbidden and k not in seen:
            seen.add(k)
            recs.append(base.to_translation_record(src, tgt, "en_zh", "stage2_latex_stem_en_zh", strict=True))

    for i in range(150):
        g1, g1_p, g2, g2_p = RNG.choice(gas_pairs)
        salt, salt_p, ion, ion_p, ppt, ppt_p = RNG.choice(salts)
        acid, acid_p = RNG.choice(acids)
        _, base_p = RNG.choice(bases)
        ksp, ksp_p = RNG.choice(ksps)
        ctx = dict(
            vol=RNG.choice([2, 5, 10, 20, 50, 100, 200]),
            temp=RNG.choice([25, 150, 300, 500, 700]),
            c1=RNG.choice([0.1, 0.2, 0.5, 1.0, 2.0]),
            c2=RNG.choice([0.5, 1.0, 2.0, 3.0]),
            g1=g1, g1_p=g1_p, g2=g2, g2_p=g2_p,
            acid_p=acid_p, base_p=base_p, ppt=ppt, ppt_p=ppt_p, ksp=ksp, ksp_p=ksp_p,
            a=RNG.choice([1, 2, 3]), b=RNG.choice([2, 4, 6, 8]), c=RNG.choice([1, 3, 5, 7]),
            p=RNG.choice([0, 1, 2]), q=RNG.choice([3, 4, 5, 6]),
            m=RNG.choice([2, 3, 5, 8, 10]), deg=RNG.choice([30, 37, 45, 53, 60]),
            t=RNG.choice([2, 3, 4, 5, 6]),
        )
        zh_t, en_t = zh_en_templates[i % len(zh_en_templates)]
        src, tgt = zh_t.format(**ctx), en_t.format(**ctx)
        k = base.norm_key(src)
        tk = base.norm_key(tgt)
        if k not in forbidden and tk not in forbidden and k not in seen:
            seen.add(k)
            recs.append(base.to_translation_record(src, tgt, "zh_en", "stage2_latex_stem_zh_en", strict=True))

    return recs


def main() -> None:
    forbidden = base.load_forbidden_eval_keys()
    val_path = PROCESSED / "val_holdout.jsonl"
    if val_path.exists():
        with val_path.open("r", encoding="utf-8") as vf:
            for line in vf:
                if line.strip():
                    vrec = json.loads(line)
                    forbidden.add(base.norm_key(extract_user_src(vrec)))
                    forbidden.add(base.norm_key(extract_assistant_tgt(vrec)))
    print(f"Loaded {len(forbidden)} forbidden eval + val_holdout keys (source+target, strict 0-leakage).")

    # Load keys already trained in Stage 1 curated 35k so we prioritize FRESH samples from the 233k broad pool!
    s1_used_keys: Set[str] = set()
    s1_curated = PROCESSED / "stage1_curated_35k.jsonl"
    if s1_curated.exists():
        with s1_curated.open("r", encoding="utf-8") as f:
            for line in f:
                if line.strip():
                    s1_used_keys.add(base.norm_key(extract_user_src(json.loads(line))))
    print(f"Stage 1 curated keys loaded: {len(s1_used_keys):,}")

    # Load existing high-purity Stage 2 base (filtering out any accidental eval or val_holdout overlap)
    s2_base_path = PROCESSED / "stage2_k12_refine.jsonl"
    s2_base = []
    for l in s2_base_path.open("r", encoding="utf-8"):
        if not l.strip():
            continue
        rec = json.loads(l)
        if (
            base.norm_key(extract_user_src(rec)) in forbidden
            or base.norm_key(extract_assistant_tgt(rec)) in forbidden
        ):
            continue
        s2_base.append(rec)

    # Split Stage 2 base by category so we can rebalance cleanly (~28,500 total)
    by_tag: Dict[str, List[Dict]] = {}
    for r in s2_base:
        by_tag.setdefault(r["source_tag"], []).append(r)

    # Scan the 233k Stage 1 broad pool for FRESH unused multi-error + K12 blind-spot examples!
    broad_path = PROCESSED / "stage1_broad_train.jsonl"
    fresh_multi: List[Dict] = []
    fresh_colloc: List[Dict] = []
    fresh_tense: List[Dict] = []
    fresh_struct: List[Dict] = []
    fresh_trans_ez: List[Dict] = []
    fresh_trans_ze: List[Dict] = []

    seen_s2: Set[str] = {base.norm_key(extract_user_src(r)) for r in s2_base}

    with broad_path.open("r", encoding="utf-8") as f:
        for line in f:
            if not line.strip():
                continue
            r = json.loads(line)
            src = extract_user_src(r)
            tgt = extract_assistant_tgt(r)
            k = base.norm_key(src)
            tk = base.norm_key(tgt)
            if k in forbidden or tk in forbidden or k in seen_s2 or k in s1_used_keys:
                continue
            tag = r.get("source_tag", "")
            if not is_grammar_rec(r):
                if "en_zh" in tag and len(fresh_trans_ez) < 2000:
                    fresh_trans_ez.append(r)
                    seen_s2.add(k)
                elif "zh_en" in tag and len(fresh_trans_ze) < 2000:
                    fresh_trans_ze.append(r)
                    seen_s2.add(k)
                continue

            if src == tgt or not (24 <= len(src) <= 180):
                continue
            spans = count_edit_spans(src, tgt)
            # Prioritize sentences with 2-5 edits (curing partial-miss "stop after 1st edit"!)
            if spans >= 2 and spans <= 5 and len(fresh_multi) < 12000:
                r_copy = dict(r)
                r_copy["source_tag"] = "stage2_fresh_multi_" + tag
                fresh_multi.append(r_copy)
                seen_s2.add(k)
            elif COLLOC_RE.search(tgt) and len(fresh_colloc) < 4000:
                r_copy = dict(r)
                r_copy["source_tag"] = "stage2_blindspot_colloc"
                fresh_colloc.append(r_copy)
                seen_s2.add(k)
            elif TENSE_RE.search(tgt) and len(fresh_tense) < 4000:
                r_copy = dict(r)
                r_copy["source_tag"] = "stage2_blindspot_tense"
                fresh_tense.append(r_copy)
                seen_s2.add(k)
            elif STRUCT_RE.search(tgt) and len(fresh_struct) < 4000:
                r_copy = dict(r)
                r_copy["source_tag"] = "stage2_blindspot_struct"
                fresh_struct.append(r_copy)
                seen_s2.add(k)

    for lst in (fresh_multi, fresh_colloc, fresh_tense, fresh_struct, fresh_trans_ez, fresh_trans_ze):
        RNG.shuffle(lst)

    print(
        f"Mined fresh unseen Stage 2 pools: multi={len(fresh_multi)}, colloc={len(fresh_colloc)}, "
        f"tense={len(fresh_tense)}, struct={len(fresh_struct)}, trans_ez={len(fresh_trans_ez)}, trans_ze={len(fresh_trans_ze)}"
    )

    # Assemble balanced ~29,000-sample Stage 2 targeted dataset (~1,812 steps, ~4.0 hours on RTX 5060 Ti):
    # - Keep ALL authentic FEANEL elementary/secondary errors (5,766) & clean guards (1,308)
    # - Keep high-purity W&I (4,000 err + 2,500 clean), REALEC (1,500), CoEdIT (1,500)
    # - Keep gate-hardened ASR (1,000 err + 600 clean) + style-trap clean guards (1,800)
    # - Inject FRESH multi-error sentences (3,200) + K12 blind-spot slices (colloc 1,000 + tense 800 + struct 800)
    # - Inject stronger translation mix (3,200 general + 600 multiline + 500 STEM + 400 dense LaTeX-to-plain STEM = 4,700)
    out: List[Dict] = []

    def add_capped(tag_name: str, limit: int):
        items = list(by_tag.get(tag_name, []))
        RNG.shuffle(items)
        out.extend(items[:limit])

    # 1. Core K12 learner grammar errors (authentic)
    add_capped("feanel_sec", 3692)
    add_capped("feanel_elem", 2074)
    add_capped("wi_locness", 4000)
    add_capped("realec", 1500)
    add_capped("coedit_gec", 1500)
    add_capped("gate_asr_err", 1000)

    # 2. Targeted FRESH multi-error + blind-spot slices (5,800 fresh unseen examples!)
    out.extend(fresh_multi[:3200])
    out.extend(fresh_colloc[:1000])
    out.extend(fresh_tense[:800])
    out.extend(fresh_struct[:800])

    # 3. Clean Guards (~6,200 = ~24% of grammar -> protects our 3% clean FPR!)
    add_capped("feanel_sec_clean", 882)
    add_capped("feanel_elem_clean", 426)
    add_capped("wi_locness_clean", 2500)
    add_capped("gate_style_clean", 1800)
    add_capped("gate_asr_clean", 600)

    # 4. Bidirectional K12 Translation + LaTeX-to-Plain STEM (4,700 -> pushes v1/v2 chrF to DeepSeek level & fixes 2 empty chem cases!)
    add_capped("gsm8k_en_zh", 750)
    add_capped("gsm8k_zh_en", 750)
    add_capped("tatoeba_en_zh", 750)
    add_capped("tatoeba_zh_en", 750)
    out.extend(fresh_trans_ez[:300])
    out.extend(fresh_trans_ze[:300])
    add_capped("gate_multiline_en_zh", 300)
    add_capped("gate_multiline_zh_en", 300)
    add_capped("gate_stem_en_zh", 250)
    add_capped("gate_stem_zh_en", 250)
    latex_recs = build_stem_latex_plain_pairs(forbidden)
    out.extend(latex_recs)

    # Resolve grammar label conflicts (same exact input with conflicting targets):
    # if an input appears as both clean (unchanged) and modified, prefer clean (minimal-edit principle);
    # otherwise drop ambiguous conflicting targets.
    targets_by_prompt: Dict[Tuple[str, str], Set[str]] = {}
    for r in out:
        if not is_grammar_rec(r):
            continue
        pk = (r["messages"][0]["content"], extract_user_src(r))
        targets_by_prompt.setdefault(pk, set()).add(extract_assistant_tgt(r))
    conflicting_prompts = {pk: tgts for pk, tgts in targets_by_prompt.items() if len(tgts) > 1}
    if conflicting_prompts:
        cleaned_out: List[Dict] = []
        for r in out:
            if is_grammar_rec(r):
                pk = (r["messages"][0]["content"], extract_user_src(r))
                if pk in conflicting_prompts:
                    # Keep clean guard only when clean target exists; drop contradictory rewrite.
                    if extract_assistant_tgt(r) != pk[1]:
                        continue
            cleaned_out.append(r)
        print(f"Resolved {len(conflicting_prompts)} grammar label conflict(s) (kept clean guard, dropped conflicting rewrites).")
        out = cleaned_out

    # Deduplicate by (system_prompt, user_prompt), explicitly preserving intentional 2x upsampling
    # ONLY for scarce Chinese K12 learner error tags ("feanel_sec", "feanel_elem").
    prompt_counts: Counter = Counter()
    deduped_out: List[Dict] = []
    dropped_dups = 0
    for r in out:
        pk = (r["messages"][0]["content"], r["messages"][1]["content"].strip())
        max_allowed = 2 if r.get("source_tag") in ("feanel_sec", "feanel_elem") else 1
        if prompt_counts[pk] >= max_allowed:
            dropped_dups += 1
            continue
        prompt_counts[pk] += 1
        deduped_out.append(r)
    if dropped_dups:
        print(f"Deduplicated {dropped_dups} cross-source duplicate record(s) (preserving intentional 2x FEANEL error weight).")
    out = deduped_out

    # Final strict 0-leakage & 0-conflict assertions
    leaked = [
        r for r in out
        if base.norm_key(extract_user_src(r)) in forbidden
        or base.norm_key(extract_assistant_tgt(r)) in forbidden
    ]
    assert not leaked, f"Leakage detected: {len(leaked)}"
    final_tgts: Dict[Tuple[str, str], Set[str]] = {}
    for r in out:
        if is_grammar_rec(r):
            final_tgts.setdefault((r["messages"][0]["content"], extract_user_src(r)), set()).add(extract_assistant_tgt(r))
    rem_conflicts = [pk for pk, tgts in final_tgts.items() if len(tgts) > 1]
    assert not rem_conflicts, f"Grammar label conflicts remaining: {len(rem_conflicts)}"

    ap = argparse.ArgumentParser()
    ap.add_argument("--out", type=pathlib.Path, default=PROCESSED / "stage2_k12_targeted.jsonl")
    args = ap.parse_args()

    RNG.shuffle(out)
    out_path = args.out
    base.write_jsonl(out_path, out)

    c = Counter(r["source_tag"] for r in out)
    clean_n = sum(v for k, v in c.items() if "clean" in k)
    trans_n = sum(v for k, v in c.items() if ("en_zh" in k or "zh_en" in k))
    err_n = len(out) - clean_n - trans_n
    print(f"\nWROTE {out_path} | TOTAL={len(out):,} (gram_err={err_n:,}, gram_clean={clean_n:,}, trans={trans_n:,}, leak=0)")
    for k, v in c.most_common():
        print(f"  {k:32s}: {v:6,d} ({v/len(out)*100:5.1f}%)")


if __name__ == "__main__":
    main()

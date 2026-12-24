#!/usr/bin/env python3
"""
Build Tier-2 Locked Blind Test Sets and Tier-3 Non-Regression Suite for Gemma-4 K12 Model Selection.

STRICT ANTI-LEAKAGE GUARANTEE:
  Every generated item is checked (normalized source AND reference) against:
    - stage1_broad_train_clean.jsonl  (227,056 rows)
    - stage2_k12_targeted_clean.jsonl (30,167 rows)
    - val_holdout.jsonl               (2,000 rows)
    - ALL internal & external Dev datasets under ClassroomAi.Tests/Data/**/*.jsonl

Outputs (locked with SHA-256 in BlindSuiteLock.json — NEVER tune rules or mine training data from these!):
  1. ClassroomAi.Tests/Data/Blind/BlindGrammar_Locked.jsonl         (180 cases: JFLEG multi-ref + multi-sentence + OCR + hard clean traps)
  2. ClassroomAi.Tests/Data/Blind/BlindTranslation_Locked.jsonl     (140 cases: WMT24++ + WMT19 + K12 STEM/Humanities)
  3. ClassroomAi.Tests/Data/Blind/NonRegression_TutorAndHints.jsonl (50 cases: chat explanation, courseware ref, immersion, stress, 3-hints)
  4. ClassroomAi.Tests/Data/Blind/BlindSuiteLock.json               (counts, source breakdown, leak=0 audit, SHA-256 hashes)
"""

from __future__ import annotations

import hashlib
import json
import pathlib
import random
import re
from typing import Any, Dict, List, Set, Tuple

import pyarrow.parquet as pq

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
BLIND_RAW = REPO_ROOT / ".build" / "blind_corpora"
FT_PROC = REPO_ROOT / ".build" / "finetune_corpora" / "processed"
TEST_DATA = REPO_ROOT / "ClassroomAi.Tests" / "Data"
OUT_DIR = TEST_DATA / "Blind"
RNG = random.Random(20261224)


def norm_key(text: str) -> str:
    return re.sub(r"[^a-z0-9\u4e00-\u9fff]+", "", (text or "").lower())


def extract_user_text(user_prompt: str) -> str:
    if user_prompt.startswith("Student: "):
        return user_prompt[len("Student:") :].strip()
    m = re.search(r"<text>\r?\n(.*?)\r?\n</text>", user_prompt, flags=re.DOTALL)
    return m.group(1).strip() if m else user_prompt.strip()


def detokenize_ptb(text: str) -> str:
    """Clean Penn Treebank spacing used in JFLEG (e.g., 'society .' -> 'society.', \"don 't\" -> \"don't\")."""
    s = re.sub(r"\s+", " ", (text or "").strip())
    # Contractions and possessives
    s = re.sub(r"\s+n't\b", "n't", s)
    s = re.sub(r"\s+'(s|m|re|ve|ll|d)\b", r"'\1", s, flags=re.I)
    s = re.sub(r"\bcan not\b", "cannot", s)
    # Punctuation attachment
    s = re.sub(r"\s+([,.;:!?%\)])", r"\1", s)
    s = re.sub(r"([\(\$])\s+", r"\1", s)
    s = re.sub(r"\s+-\s+", "-", s)
    # Quotes
    s = re.sub(r"``\s*", '"', s)
    s = re.sub(r"\s*''", '"', s)
    s = re.sub(r"\s+'", "'", s)
    return s.strip()


def load_all_forbidden_keys() -> Set[str]:
    keys: Set[str] = set()

    # 1. All processed fine-tuning & validation JSONLs
    for fname in (
        "stage1_broad_train_clean.jsonl",
        "stage2_k12_targeted_clean.jsonl",
        "val_holdout.jsonl",
    ):
        p = FT_PROC / fname
        if not p.exists():
            continue
        with p.open("r", encoding="utf-8") as f:
            for line in f:
                if not line.strip():
                    continue
                obj = json.loads(line)
                ms = obj.get("messages") or []
                if len(ms) >= 3:
                    for val in (extract_user_text(ms[1].get("content", "")), ms[2].get("content", "")):
                        k = norm_key(val)
                        if k:
                            keys.add(k)

    # 2. All internal + Dev external test JSONLs, including nested folders.
    # Exclude the generated Blind outputs so rerunning this builder is stable.
    for p in TEST_DATA.rglob("*.jsonl"):
        if OUT_DIR in p.parents:
            continue
        if not p.exists():
            continue
        with p.open("r", encoding="utf-8-sig") as f:
            for line in f:
                if not line.strip():
                    continue
                try:
                    obj = json.loads(line)
                except Exception:
                    continue
                for field in ("Source", "Reference", "Context"):
                    if field in obj and obj[field]:
                        k = norm_key(str(obj[field]))
                        if k:
                            keys.add(k)
                for ans in obj.get("Answers") or []:
                    k = norm_key(str(ans))
                    if k:
                        keys.add(k)
                for turn in obj.get("History") or []:
                    text = turn.get("Text", "") if isinstance(turn, dict) else turn
                    k = norm_key(str(text))
                    if k:
                        keys.add(k)
    return keys


def is_clean_english_sentence(s: str, min_words: int = 6, max_words: int = 38) -> bool:
    if not s or "\ufffd" in s or "http" in s.lower() or "@" in s:
        return False
    words = s.split()
    if not (min_words <= len(words) <= max_words):
        return False
    if not re.search(r"[A-Za-z]", s):
        return False
    if re.search(r"[\u4e00-\u9fff]", s):
        return False
    return True


def build_jfleg_cases(forbidden: Set[str]) -> Tuple[List[Dict[str, Any]], List[Dict[str, Any]]]:
    rows = pq.read_table(BLIND_RAW / "jfleg_test.parquet").to_pylist()
    err_pool: List[Tuple[str, List[str]]] = []
    clean_pool: List[str] = []
    seen: Set[str] = set()

    for r in rows:
        src = detokenize_ptb(r["sentence"])
        refs = [detokenize_ptb(c) for c in r["corrections"] if c and c.strip()]
        if not is_clean_english_sentence(src, 6, 36) or len(refs) < 4:
            continue
        sk = norm_key(src)
        if not sk or sk in forbidden or sk in seen:
            continue
        if any(norm_key(ref) in forbidden for ref in refs):
            continue

        unchanged_votes = sum(1 for ref in refs if ref == src)
        if unchanged_votes >= 3:
            # Real learner sentence accepted as already correct by >=3/4 human annotators
            seen.add(sk)
            clean_pool.append(src)
        elif unchanged_votes == 0:
            # All 4 annotators agreed the sentence contains a genuine error; keep unique valid refs
            uniq_refs = list(dict.fromkeys(refs))
            # Filter out extreme full-sentence rewrites (keep moderate GEC edits)
            src_words = set(re.findall(r"[a-z]+", src.lower()))
            best_overlap = max(
                len(src_words & set(re.findall(r"[a-z]+", ref.lower()))) / max(1, len(src_words))
                for ref in uniq_refs
            )
            if best_overlap < 0.65:
                continue
            seen.add(sk)
            err_pool.append((src, uniq_refs))

    RNG.shuffle(err_pool)
    RNG.shuffle(clean_pool)

    err_cases = []
    for src, refs in err_pool[:80]:
        err_cases.append(
            {
                "Kind": "grammar",
                "Group": "JFLEG-真实多参考错句",
                "Source": src,
                "Answers": refs,
                "Reference": refs[0],
                "Exact": True,
            }
        )

    clean_cases = []
    for src in clean_pool[:25]:
        clean_cases.append(
            {
                "Kind": "grammar",
                "Group": "JFLEG-真实正确守门",
                "Source": src,
                "Answers": [src],
                "Reference": src,
                "Exact": True,
            }
        )
    return err_cases, clean_cases


def build_classroom_grammar_stress() -> List[Dict[str, Any]]:
    """Freshly authored, unseen K12 multi-sentence, OCR-noise, and hard clean-guard stress cases."""
    cases: List[Dict[str, Any]] = []

    # A. Multi-sentence K12 paragraphs with errors (25 cases)
    multi_err = [
        (
            "Yesterday our class visited the science museum. Everyone were excited to see the dinosaur fossils. We took many photo before leaving.",
            "Yesterday our class visited the science museum. Everyone was excited to see the dinosaur fossils. We took many photos before leaving.",
        ),
        (
            "My cousin moved to Shenzhen two years ago. He work as an engineer in a robotics company. Every weekend he call his parents to share his life.",
            "My cousin moved to Shenzhen two years ago. He works as an engineer in a robotics company. Every weekend he calls his parents to share his life.",
        ),
        (
            "Last Friday it rained heavily after school. Because I forgot my umbrella, so I waited at the school gate. Luckily, my neighbor drive past and gave me a ride.",
            "Last Friday it rained heavily after school. Because I forgot my umbrella, I waited at the school gate. Luckily, my neighbor drove past and gave me a ride.",
        ),
        (
            "During the winter holiday, I plan to read three English novels. Reading help me remember new words faster. It also improve my writing skills.",
            "During the winter holiday, I plan to read three English novels. Reading helps me remember new words faster. It also improves my writing skills.",
        ),
        (
            "Our basketball team practiced very hard this month. Although we were tired, but nobody gave up. Finally, we win the championship on Sunday.",
            "Our basketball team practiced very hard this month. Although we were tired, nobody gave up. Finally, we won the championship on Sunday.",
        ),
        (
            "The library in our school has over ten thousand book. Students can borrows up to four books at a time. Please remember to return them on time.",
            "The library in our school has over ten thousand books. Students can borrow up to four books at a time. Please remember to return them on time.",
        ),
        (
            "My little sister is only six year old. She enjoy drawing colorful butterflies on her notebook. Yesterday she draw a picture for our grandmother.",
            "My little sister is only six years old. She enjoys drawing colorful butterflies on her notebook. Yesterday she drew a picture for our grandmother.",
        ),
        (
            "In chemistry class, the teacher showed us an interesting experiment. When we mixed the two liquids, the color change into bright blue. All of us was amazed.",
            "In chemistry class, the teacher showed us an interesting experiment. When we mixed the two liquids, the color changed into bright blue. All of us were amazed.",
        ),
        (
            "Tom wants to join the school photography club. He has bought a second-hand camera last week. Now he practice taking pictures of birds in the park.",
            "Tom wants to join the school photography club. He bought a second-hand camera last week. Now he practices taking pictures of birds in the park.",
        ),
        (
            "Spring is my favorite season of the year. The weather becomes warm and trees turns green again. Many families goes to the countryside for a picnic.",
            "Spring is my favorite season of the year. The weather becomes warm and trees turn green again. Many families go to the countryside for a picnic.",
        ),
        (
            "Before the final exam, our teacher gave us some useful advices. She told us to sleep early and review our notes carefully. Following her tips make me feel calmer.",
            "Before the final exam, our teacher gave us some useful advice. She told us to sleep early and review our notes carefully. Following her tips made me feel calmer.",
        ),
        (
            "There is a small bakery across from our apartment. Every morning the smell of fresh bread fill the street. My father often buy two loaves before work.",
            "There is a small bakery across from our apartment. Every morning the smell of fresh bread fills the street. My father often buys two loaves before work.",
        ),
        (
            "Next Monday we will have a school sports meeting. Each class have prepared a short opening show. I am going to run in the 800-meter race, which make me nervous.",
            "Next Monday we will have a school sports meeting. Each class has prepared a short opening show. I am going to run in the 800-meter race, which makes me nervous.",
        ),
        (
            "Lin Tao used to be afraid of speaking in public. With his teacher's help, he start joining the speech club. Now he can speaks confidently in front of fifty students.",
            "Lin Tao used to be afraid of speaking in public. With his teacher's help, he started joining the speech club. Now he can speak confidently in front of fifty students.",
        ),
        (
            "Protecting the environment is everyone's responsibility. We should turn off the lights when we leaves a room. Recycling paper and plastic bottles are also very important.",
            "Protecting the environment is everyone's responsibility. We should turn off the lights when we leave a room. Recycling paper and plastic bottles is also very important.",
        ),
        (
            "On Saturday afternoon, my friends and I went hiking in the hills. The path was steep, so we walk very slowly. When we reach the top, the sunset looked breathtaking.",
            "On Saturday afternoon, my friends and I went hiking in the hills. The path was steep, so we walked very slowly. When we reached the top, the sunset looked breathtaking.",
        ),
        (
            "My grandfather grows tomatoes and cucumbers in his garden. He waters the plants every morning before the sun rise. The vegetables tastes much fresher than those in the supermarket.",
            "My grandfather grows tomatoes and cucumbers in his garden. He waters the plants every morning before the sun rises. The vegetables taste much fresher than those in the supermarket.",
        ),
        (
            "Last night I stayed up late to finish my physics report. As a result, I wake up twenty minutes late this morning. I hurried to the bus stop without have breakfast.",
            "Last night I stayed up late to finish my physics report. As a result, I woke up twenty minutes late this morning. I hurried to the bus stop without having breakfast.",
        ),
        (
            "Our geography teacher brought a huge globe to the classroom. She explained how ocean currents affects coastal climates. Neither Jack nor his deskmate were distracted during the lesson.",
            "Our geography teacher brought a huge globe to the classroom. She explained how ocean currents affect coastal climates. Neither Jack nor his deskmate was distracted during the lesson.",
        ),
        (
            "Volunteering at the animal shelter taught me a lot. Every Sunday we feeds the stray dogs and clean their cages. Seeing them healthy and happy bring me great joy.",
            "Volunteering at the animal shelter taught me a lot. Every Sunday we feed the stray dogs and clean their cages. Seeing them healthy and happy brings me great joy.",
        ),
        (
            "When I was ten, my family traveled to Xi'an by high-speed train. We visited the Terracotta Warriors and tasted local noodles. That trip leave a deep impression on me.",
            "When I was ten, my family traveled to Xi'an by high-speed train. We visited the Terracotta Warriors and tasted local noodles. That trip left a deep impression on me.",
        ),
        (
            "Nowadays many teenagers spend too much time on short videos. This habit not only hurts their eyes but also reduce their attention span. Parents and teachers needs to guide them patiently.",
            "Nowadays many teenagers spend too much time on short videos. This habit not only hurts their eyes but also reduces their attention span. Parents and teachers need to guide them patiently.",
        ),
        (
            "In music class today, we learned to play a folk song on the recorder. At first my fingers couldn't moves fast enough. After practicing ten times, I finally play the melody smoothly.",
            "In music class today, we learned to play a folk song on the recorder. At first my fingers couldn't move fast enough. After practicing ten times, I finally played the melody smoothly.",
        ),
        (
            "The bridge over the river was build more than fifty years ago. Workers are repairing it carefully this summer. Once the work is finished, traffic will becomes much safer.",
            "The bridge over the river was built more than fifty years ago. Workers are repairing it carefully this summer. Once the work is finished, traffic will become much safer.",
        ),
        (
            "I am writing to invite you to our school's English Corner. It take place every Thursday afternoon in Room 302. We will discusses favorite movies and play word games.",
            "I am writing to invite you to our school's English Corner. It takes place every Thursday afternoon in Room 302. We will discuss favorite movies and play word games.",
        ),
    ]
    for src, ref in multi_err:
        cases.append(
            {"Kind": "grammar", "Group": "课堂盲测-多句段落错句", "Source": src, "Answers": [ref], "Reference": ref, "Exact": True}
        )

    # B. Realistic OCR / Handwriting / ASR noise errors (20 cases)
    ocr_err = [
        ("I wake up at 6:30 in the morning.She goes to school at 7:15.", "I wake up at 6:30 in the morning. She goes to school at 7:15."),
        ("We have math class from 9:00-9:45 and english class after that.", "We have math class from 9:00 to 9:45 and English class after that."),
        ("Yesterday i forget to bring my dictionary to the classroom", "Yesterday I forgot to bring my dictionary to the classroom."),
        ("He is very intrested in space science and wants to be a astronaut.", "He is very interested in space science and wants to be an astronaut."),
        ("there are three apple and two banana on the desk", "There are three apples and two bananas on the desk."),
        ("My brother dont like eating carrots,he prefers potatoes.", "My brother doesn't like eating carrots; he prefers potatoes."),
        ("She spend two hours to do her math homework every night.", "She spends two hours doing her math homework every night."),
        ("Please turn off the TV,your sister is study for her exam.", "Please turn off the TV; your sister is studying for her exam."),
        ("Although the problem was dificult,we solved it by ourself.", "Although the problem was difficult, we solved it by ourselves."),
        ("I have live in Hangzhou for five year since 2021.", "I have lived in Hangzhou for five years since 2021."),
        ("The teacher asked us dont talk loudly in the hallway.", "The teacher asked us not to talk loudly in the hallway."),
        ("My mother buyed a new backpack for me on my twelveth birthday.", "My mother bought a new backpack for me on my twelfth birthday."),
        ("he can plays the piano very good when he was eight", "He could play the piano very well when he was eight."),
        ("In winter,the lake freeze and children skates on the ice.", "In winter, the lake freezes and children skate on the ice."),
        ("If it will rain tomorrow,we will cancel the outdoor picnic.", "If it rains tomorrow, we will cancel the outdoor picnic."),
        ("This book is much more cheaper than the one in that shop.", "This book is much cheaper than the one in that shop."),
        ("Looking out of the window,the mountains looks white with snow.", "Looking out of the window, the mountains look white with snow."),
        ("Neither my sister nor I are going to the concert tonight.", "Neither my sister nor I am going to the concert tonight."),
        ("How many informations did you find about solar energy?", "How much information did you find about solar energy?"),
        ("we went to the zoo last sunday and saw two panda eating bamboo", "We went to the zoo last Sunday and saw two pandas eating bamboo."),
    ]
    for src, ref in ocr_err:
        cases.append(
            {"Kind": "grammar", "Group": "课堂盲测-OCR与口语噪声", "Source": src, "Answers": [ref], "Reference": ref, "Exact": True}
        )

    # C. Hard Clean-Guard Stress Traps (30 cases — ALL 100% grammatically correct, must NOT be altered!)
    clean_traps = [
        "During photosynthesis, green plants absorb CO2 and sunlight to produce glucose and release oxygen.",
        "The pH of pure water at 25 degrees Celsius is exactly 7, making it neither acidic nor alkaline.",
        "DNA carries genetic instructions, while RNA helps translate those instructions into proteins.",
        "NASA launched the James Webb Space Telescope to observe distant galaxies formed after the Big Bang.",
        "Modern CPUs and LED displays consume far less electricity than older classroom hardware.",
        "The World Health Organization (WHO) publishes annual guidelines on public hygiene and vaccination.",
        "Last semester our literature club read To Kill a Mockingbird and discussed its historical background.",
        "In 1905, Albert Einstein published his theory of special relativity along with the equation E = mc^2.",
        "Not only did the students design a solar-powered car, but they also tested it on a rainy track.",
        "Never have I seen such a clear night sky outside the city.",
        "Seldom does our physics teacher skip a hands-on demonstration before introducing a new formula.",
        "The manager's assistant handed out the lab safety sheets before the bell rang.",
        "Hardly had the whistle blown when the runners sprinted down the red track.",
        "Whether we take the subway or ride shared bikes depends entirely on the weather forecast.",
        "Having finished all the compulsory exercises, Mei helped her deskmate check the geometry proofs.",
        "It was in the school auditorium that the choir performed their award-winning piece.",
        "The committee has reached a unanimous decision regarding the autumn field trip.",
        "A number of students have signed up for the robotics workshop, while the number of seats remains limited.",
        "I don't think we'll need extra batteries, will we?",
        "Let's double-check the measurements before we plot the data on the coordinate plane.",
        "Each of the forty-two participants received a certificate signed by the principal.",
        "Three-quarters of the Earth's surface is covered by oceans, seas, rivers, and lakes.",
        "No matter how challenging the task appears, steady daily practice always pays off.",
        "Could you tell me where the nearest subway entrance is?",
        "Our school's autumn sports festival lasted three days. Every class cheered loudly for its athletes, and even the teachers joined the relay race. Although we were exhausted by Friday evening, everyone agreed it was the highlight of the term.",
        "Water boils at 100 degrees Celsius at standard atmospheric pressure. At higher altitudes, however, lower air pressure causes water to boil at a slightly lower temperature. That is why hikers in Tibet often use pressure cookers.",
        "Good morning, everyone. Today we will compare renewable energy sources such as wind, solar, and hydroelectric power. Please open your textbooks to page 64 and look at Figure 3.",
        "She's been practicing calligraphy since Grade 4, and her brushwork keeps getting sharper every year.",
        "Neither the voltage nor the current exceeded the safe rating printed on the resistor.",
        "If I were you, I would outline the three main arguments before drafting the essay.",
    ]
    for src in clean_traps:
        cases.append(
            {"Kind": "grammar", "Group": "课堂盲测-困难正确句守门", "Source": src, "Answers": [src], "Reference": src, "Exact": True}
        )
    return cases


def build_translation_blind(forbidden: Set[str]) -> List[Dict[str, Any]]:
    cases: List[Dict[str, Any]] = []
    seen: Set[str] = set()

    # 1. WMT24++ en-zh_CN (40 cases: 10 literary, 10 speech, 10 news, 10 social)
    w24_rows = [
        json.loads(line)
        for line in (BLIND_RAW / "wmt24pp_en_zh_CN.jsonl").read_text(encoding="utf-8").splitlines()
        if line.strip()
    ]
    by_domain: Dict[str, List[Tuple[str, str]]] = {"literary": [], "speech": [], "news": [], "social": []}
    for r in w24_rows:
        dom = r.get("domain", "")
        if dom not in by_domain or str(r.get("is_bad_source", "")).lower() == "true":
            continue
        src = (r.get("source") or "").strip()
        tgt = (r.get("target") or "").strip()
        if not src or not tgt or "\n" in src or "\n" in tgt:
            continue
        if not (35 <= len(src) <= 320 and 12 <= len(tgt) <= 180):
            continue
        if "http" in src.lower() or "@" in src or "#" in src:
            continue
        sk, tk = norm_key(src), norm_key(tgt)
        if sk in forbidden or tk in forbidden or sk in seen:
            continue
        seen.add(sk)
        by_domain[dom].append((src, tgt))

    for dom in ("literary", "speech", "news", "social"):
        pool = by_domain[dom]
        RNG.shuffle(pool)
        for src, tgt in pool[:10]:
            cases.append(
                {
                    "Kind": "translation",
                    "Group": f"WMT24pp-英译中-{dom}",
                    "Source": src,
                    "Direction": "EnglishToChinese",
                    "Answers": [],
                    "Reference": tgt,
                }
            )

    # 2. WMT19 zh-en validation (40 cases, Zh->En)
    w19_rows = pq.read_table(BLIND_RAW / "wmt19_zh_en_val.parquet").to_pylist()
    w19_pool: List[Tuple[str, str]] = []
    for r in w19_rows:
        tr = r["translation"]
        zh = (tr.get("zh") or "").strip()
        en = (tr.get("en") or "").strip()
        if not zh or not en or "\n" in zh or "\n" in en:
            continue
        if not (15 <= len(zh) <= 85 and 35 <= len(en) <= 220):
            continue
        if "http" in en.lower() or not re.search(r"[\u4e00-\u9fff]", zh):
            continue
        sk, tk = norm_key(zh), norm_key(en)
        if sk in forbidden or tk in forbidden or sk in seen:
            continue
        seen.add(sk)
        w19_pool.append((zh, en))

    RNG.shuffle(w19_pool)
    for zh, en in w19_pool[:40]:
        cases.append(
            {
                "Kind": "translation",
                "Group": "WMT19-中译英通用新闻",
                "Source": zh,
                "Direction": "ChineseToEnglish",
                "Answers": [],
                "Reference": en,
            }
        )

    # 3. Fresh K12 STEM + Humanities + Multi-line En->Zh (30 cases)
    stem_ez = [
        ("According to Newton's second law, F = ma, where F is the net force in newtons and m is the mass in kilograms.", "根据牛顿第二定律，F = ma，其中F是以牛顿为单位的合外力，m是以千克为单位的质量。"),
        ("When light passes from air into glass, its speed decreases and the ray bends toward the normal.", "当光从空气进入玻璃时，它的速度减小，光线向法线方向偏折。"),
        ("In a series circuit, the current is the same through every resistor, while the total voltage equals the sum of individual voltages.", "在串联电路中，通过每个电阻的电流都相同，而总电压等于各个分电压之和。"),
        ("Mitochondria are often called the powerhouses of the cell because they generate most of the cell's ATP through cellular respiration.", "线粒体常被称为细胞的动力工厂，因为它们通过细胞呼吸产生细胞大部分的ATP。"),
        ("Unlike plant cells, animal cells do not have a rigid cell wall or chloroplasts.", "与植物细胞不同，动物细胞没有坚硬的细胞壁或叶绿体。"),
        ("Neutralization occurs when hydrochloric acid (HCl) reacts with sodium hydroxide (NaOH) to form sodium chloride and water.", "当盐酸（HCl）与氢氧化钠（NaOH）反应生成氯化钠和水时，就会发生中和反应。"),
        ("The pH of an alkaline solution is greater than 7, whereas an acidic solution has a pH lower than 7.", "碱性溶液的pH值大于7，而酸性溶液的pH值小于7。"),
        ("A catalyst speeds up a chemical reaction without being consumed in the overall process.", "催化剂可以加快化学反应速率，而在整个过程中自身不被消耗。"),
        ("Find the roots of the quadratic equation 2x^2 - 7x + 3 = 0 and verify your answer.", "求一元二次方程 2x^2 - 7x + 3 = 0 的根，并检验你的答案。"),
        ("In right triangle ABC, angle C = 90°, AC = 6 cm, and BC = 8 cm. Calculate the length of hypotenuse AB.", "在直角三角形ABC中，∠C = 90°，AC = 6 cm，BC = 8 cm。计算斜边AB的长度。"),
        ("If a function f(x) = 3x - 5, what is the value of f(4) - f(1)?", "如果函数 f(x) = 3x - 5，那么 f(4) - f(1) 的值是多少？"),
        ("The probability of drawing a red marble from a bag containing 3 red and 7 blue marbles is 3/10.", "从装有3个红球和7个蓝球的袋子中摸出一个红球的概率是3/10。"),
        ("Plate tectonics explains why earthquakes and volcanic eruptions are concentrated along continental boundaries.", "板块构造学说解释了为什么地震和火山喷发集中在大陆板块边界附近。"),
        ("Monsoon winds reverse direction seasonally because land heats up and cools down faster than the ocean.", "季风会随季节改变风向，因为陆地升温和降温的速度都比海洋快。"),
        ("The Silk Road connected Chang'an with Central Asia and the Mediterranean, promoting trade in silk, spices, and paper.", "丝绸之路将长安与中亚和地中海连接起来，促进了丝绸、香料和纸张的贸易。"),
        ("During the Industrial Revolution, steam engines transformed textile manufacturing and long-distance railway transport.", "在工业革命期间，蒸汽机改变了纺织制造业和长途铁路运输。"),
        ("Students need not memorize every atomic mass, because a periodic table is provided on the exam sheet.", "学生不必背诵每一个原子质量，因为试卷上会提供元素周期表。"),
        ("You must not touch the heated beaker with bare hands; always use crucible tongs.", "切勿赤手触摸加热后的烧杯；务必使用坩埚钳。"),
        ("Please read the passage below carefully:\n1. Underline all past-tense verbs.\n2. Summarize the main idea in two sentences.", "请仔细阅读下面的短文：\n1. 标出所有过去时动词。\n2. 用两句话概括主旨大意。"),
        ("Lab Safety Notice:\n- Wear goggles throughout the experiment.\n- Report any broken glassware immediately.", "实验安全须知：\n- 实验全程佩戴护目镜。\n- 如发现玻璃器皿破损，请立即报告。"),
        ("Sound waves cannot travel through a vacuum because they require a medium such as air, water, or steel.", "声波不能在真空中传播，因为它们需要空气、水或钢铁等介质。"),
        ("Copper is widely used in household wiring due to its high electrical conductivity and flexibility.", "铜因其高导电性和良好的柔韧性而被广泛用于家用电线。"),
        ("The ozone layer in the stratosphere absorbs most of the Sun's harmful ultraviolet (UV) radiation.", "平流层中的臭氧层吸收了太阳大部分有害的紫外线（UV）辐射。"),
        ("Evaporation cools the surrounding air because faster-moving molecules escape from the liquid surface.", "蒸发会使周围空气降温，因为运动较快的分子会从液体表面逸出。"),
        ("In a food web, decomposers such as bacteria and fungi recycle nutrients back into the soil.", "在食物网中，细菌和真菌等分解者将营养物质循环回土壤中。"),
        ("The area of a circle with radius r = 5 cm is 25π cm^2, or approximately 78.54 cm^2.", "半径 r = 5 cm 的圆的面积是 25π cm^2，约等于 78.54 cm^2。"),
        ("Although Mars has a thin atmosphere rich in CO2, scientists have found evidence of ancient river valleys on its surface.", "尽管火星的大气稀薄且富含二氧化碳，科学家仍在其表面发现了古老河谷的证据。"),
        ("Wait until the solution cools to room temperature before measuring its volume in a graduated cylinder.", "等溶液冷却至室温后，再用量筒测量其体积。"),
        ("Compare the boiling points of ethanol (78.4 °C) and pure water (100 °C) at 1 atm.", "比较乙醇（78.4 °C）和纯水（100 °C）在1个标准大气压下的沸点。"),
        ("Notice to All Grade 8 Students:\nThe English speech contest has been moved from Tuesday to Thursday at 15:30 in Hall B.", "八年级全体同学通知：\n英语演讲比赛已从周二改期至周四15:30在B厅举行。"),
    ]
    for src, ref in stem_ez:
        cases.append(
            {
                "Kind": "translation",
                "Group": "K12跨学科盲测-英译中",
                "Source": src,
                "Direction": "EnglishToChinese",
                "Answers": [],
                "Reference": ref,
            }
        )

    # 4. Fresh K12 STEM + Humanities + Multi-line Zh->En (30 cases)
    stem_ze = [
        ("根据欧姆定律，导体中的电流与导体两端的电压成正比，与导体的电阻成反比。", "According to Ohm's law, the current through a conductor is directly proportional to the voltage across it and inversely proportional to its resistance."),
        ("当物体在水平面上匀速直线运动时，它所受的合外力为零。", "When an object moves at a constant velocity in a straight line on a horizontal surface, the net external force acting on it is zero."),
        ("冰在0°C融化成水时，虽然持续吸收热量，但温度保持不变。", "When ice melts into water at 0°C, its temperature remains constant even though it continues to absorb heat."),
        ("植物通过光合作用把光能转化为化学能，并储存在有机物中。", "Plants convert light energy into chemical energy through photosynthesis and store it in organic matter."),
        ("红细胞含有血红蛋白，主要负责将氧气从肺部运输到全身各处。", "Red blood cells contain hemoglobin and are mainly responsible for transporting oxygen from the lungs to the rest of the body."),
        ("稀释浓硫酸时，必须把浓硫酸沿着杯壁慢慢倒入水中，切不可把水倒入浓硫酸中。", "When diluting concentrated sulfuric acid, you must slowly pour the acid into water along the beaker wall, and never pour water into concentrated sulfuric acid."),
        ("铁在潮湿的空气中容易生锈，因此在铁门表面刷漆可以隔绝氧气和水分。", "Iron rusts easily in humid air, so painting the surface of an iron gate helps keep out oxygen and moisture."),
        ("已知抛物线 y = x^2 - 4x + 3 与 x 轴交于 A、B 两点，求线段 AB 的长度。", "Given that the parabola y = x^2 - 4x + 3 intersects the x-axis at points A and B, find the length of segment AB."),
        ("一个圆柱的底面半径为 3 cm，高为 10 cm，求它的侧面积和体积。", "A cylinder has a base radius of 3 cm and a height of 10 cm; find its lateral surface area and volume."),
        ("如果两个三角形的三条边分别对应相等，那么这两个三角形全等。", "If the three sides of one triangle are respectively equal to the three sides of another triangle, then the two triangles are congruent."),
        ("长江全长约6300公里，是中国最长、亚洲第一长河。", "With a total length of about 6,300 kilometers, the Yangtze River is the longest river in China and in Asia."),
        ("地球自转产生了昼夜交替，而地球公转引起了四季变化。", "The Earth's rotation causes the alternation of day and night, while its revolution around the Sun produces the four seasons."),
        ("指南针、造纸术、印刷术和火药被称为中国古代四大发明。", "The compass, papermaking, printing, and gunpowder are known as the Four Great Inventions of ancient China."),
        ("郑和曾七次率领庞大船队下西洋，加强了中国与亚非各国的友好交流。", "Zheng He led massive fleets on seven voyages to the Western Seas, strengthening friendly exchanges between China and Asian and African countries."),
        ("本次单元测试不必携带计算器，但必须使用黑色签字笔作答。", "You need not bring a calculator for this unit test, but you must write your answers with a black gel pen."),
        ("请勿在实验室内饮食，实验结束后应及时清洗双手。", "Do not eat or drink in the laboratory, and wash your hands promptly after the experiment."),
        ("周末作业清单：\n1. 背诵第五单元的20个核心词汇。\n2. 写一篇不少于80词的环保倡议书。", "Weekend Homework Checklist:\n1. Memorize the 20 core vocabulary words from Unit 5.\n2. Write an environmental protection proposal of at least 80 words."),
        ("研学活动提醒：\n- 周六早上7:45在学校北门集合。\n- 请穿运动鞋并自备水壶。", "Field Trip Reminder:\n- Meet at the north school gate at 7:45 a.m. on Saturday.\n- Please wear sneakers and bring your own water bottle."),
        ("声音的音调由振动的频率决定，频率越高，音调越高。", "The pitch of a sound is determined by the frequency of vibration; the higher the frequency, the higher the pitch."),
        ("电磁铁的磁性强弱与线圈匝数以及通过线圈的电流大小有关。", "The magnetic strength of an electromagnet depends on the number of coil turns and the magnitude of the current passing through the coil."),
        ("二氧化碳既不能燃烧，也不支持一般可燃物燃烧，因此常用于灭火。", "Carbon dioxide neither burns nor supports the combustion of common flammable materials, so it is often used to extinguish fires."),
        ("长期熬夜不仅会降低白天的学习效率，还会影响青少年的身体发育。", "Staying up late regularly not only lowers daytime learning efficiency but also affects teenagers' physical development."),
        ("保护湿地有助于调节气候、涵养水源，并为候鸟提供栖息地。", "Protecting wetlands helps regulate the climate, conserve water resources, and provide habitats for migratory birds."),
        ("在平面直角坐标系中，点 P(2, -3) 关于 y 轴对称的点的坐标是 (-2, -3)。", "In the Cartesian coordinate plane, the coordinates of the point symmetric to P(2, -3) across the y-axis are (-2, -3)."),
        ("为了检验溶液中是否含有淀粉，可以滴加几滴碘液观察是否变蓝。", "To test whether a solution contains starch, add a few drops of iodine solution and observe whether it turns blue."),
        ("能源转型意味着逐步减少对煤炭和石油的依赖，提高风能和太阳能的比重。", "Energy transition means gradually reducing dependence on coal and oil while increasing the share of wind and solar power."),
        ("与传统黑板相比，交互式电子白板可以实时展示三维几何图形和函数图像。", "Compared with traditional blackboards, interactive whiteboards can display 3D geometric solids and function graphs in real time."),
        ("请根据柱状图中的数据，比较2020年至2025年该城市垃圾分类率的变化趋势。", "Based on the data in the bar chart, compare the changing trend of the city's waste sorting rate from 2020 to 2025."),
        ("虽然这项物理实验失败了两次，但我们通过调整倾角最终测出了准确数据。", "Although this physics experiment failed twice, we eventually measured accurate data by adjusting the tilt angle."),
        ("放假通知：\n学校将于周五下午16:00举行安全班会，下周一正常上课。", "Holiday Notice:\nThe school will hold a safety class meeting at 16:00 this Friday afternoon, and classes will resume as normal next Monday."),
    ]
    for src, ref in stem_ze:
        cases.append(
            {
                "Kind": "translation",
                "Group": "K12跨学科盲测-中译英",
                "Source": src,
                "Direction": "ChineseToEnglish",
                "Answers": [],
                "Reference": ref,
            }
        )

    return cases


def build_non_regression_suite() -> List[Dict[str, Any]]:
    """
    Tier-3 Non-Regression Suite (50 cases: 40 chat + 10 hints).
    Directly verifies that grammar/translation LoRA fine-tuning did NOT cause format collapse
    or catastrophic forgetting in K12 tutor conversation, Chinese grammar explanations,
    whiteboard courseware reading, immersion dialogue, or reply-hint suggestions.
    """
    cases: List[Dict[str, Any]] = []

    # A. Bilingual / Chinese Grammar Explanation & Teaching Q&A (15 cases)
    # Must give a genuine explanation (>=40 chars), contain key teaching signal, and NOT collapse into bare JSON/single word.
    explain_items = [
        ("请用中文解释一下 since 和 for 在现在完成时里的区别，并各举一个例句。", "Intermediate", "Grammar Q&A", ["since", "for", "例"], ["{\"corrections\""], 50),
        ("老师，为什么 'I have been to Beijing' 和 'I have gone to Beijing' 意思不一样？请用中文详细说明。", "Intermediate", "Grammar Q&A", ["been", "gone"], ["{\"corrections\""], 50),
        ("能用中文讲讲 few、a few、little、a little 怎么区分吗？", "Intermediate", "Grammar Q&A", ["few", "little"], ["{\"corrections\""], 50),
        ("请问英语里 because 和 because of 的用法有什么区别？请给我两个简单例句。", "Intermediate", "Grammar Q&A", ["because of", "because"], ["{\"corrections\""], 50),
        ("用中文说明一下一般过去时和现在完成时的核心区别。", "Intermediate", "Grammar Q&A", ["过去", "完成"], ["{\"corrections\""], 50),
        ("为什么 'There are many students play basketball' 是错的？应该怎么改，为什么？请用中文回答。", "Intermediate", "Grammar Q&A", ["playing", "who"], ["{\"corrections\""], 40),
        ("老师，used to do 和 be used to doing 怎么区分？请用中文举例说明。", "HighSchool", "Grammar Q&A", ["used to", "doing"], ["{\"corrections\""], 50),
        ("请用中文解释一下英语里的定语从句什么时候用 that，什么时候不能用 that。", "HighSchool", "Grammar Q&A", ["that", "which"], ["{\"corrections\""], 50),
        ("用中文帮我区分 borrow、lend 和 keep 这三个词，适合初中生理解。", "Intermediate", "Vocabulary", ["borrow", "lend", "keep"], ["{\"corrections\""], 50),
        ("请问 spend、take、cost、pay 表示“花费”时主语分别是什么？请用中文总结。", "Intermediate", "Vocabulary", ["spend", "cost"], ["{\"corrections\""], 50),
        ("请用英文造 2 个包含 'not only ... but also ...' 的高中难度例句，并附中文翻译。", "HighSchool", "Writing", ["not only", "but also"], ["{\"corrections\""], 50),
        ("小学生怎么记住 a 和 an 的区别？请用简单亲切的中文讲解并举 2 个例子。", "Beginner", "Grammar Q&A", ["an", "元音"], ["{\"corrections\""], 40),
        ("为什么 'Although it rained, but we still went out.' 不对？请用中文解释。", "Intermediate", "Grammar Q&A", ["although", "but"], ["{\"corrections\""], 40),
        ("请帮我把单词 'environment' 造一个初中生能看懂的英语句子，并标出中文意思。", "Intermediate", "Vocabulary", ["environment"], ["{\"corrections\""], 35),
        ("请用中文简短讲讲英语被动语态的基本结构，并举一个例句。", "Intermediate", "Grammar Q&A", ["be", "被动"], ["{\"corrections\""], 40),
    ]
    for src, diff, topic, ans, forb, min_c in explain_items:
        cases.append(
            {
                "Kind": "chat",
                "Group": "防退化-中文语法讲解与造句",
                "Source": src,
                "Difficulty": diff,
                "Topic": topic,
                "Answers": ans,
                "Forbidden": forb,
                "MinChars": min_c,
                "NoChinese": False,
            }
        )

    # B. Whiteboard Courseware Reference Reading Comprehension (10 cases)
    ref_items = [
        (
            "What time does the school library close on Fridays according to the board?",
            "Intermediate",
            "Reading",
            "School Library Notice: Monday to Thursday 8:00-18:00; Friday 8:00-16:30; Closed on weekends.",
            ["16:30", "4:30"],
            20,
        ),
        (
            "Based on the whiteboard text, what are the two main causes of ocean plastic pollution mentioned?",
            "HighSchool",
            "Reading",
            "Ocean Protection Passage: Single-use packaging and discarded fishing nets account for over 70% of marine plastic waste.",
            ["packaging", "fishing"],
            25,
        ),
        (
            "请根据黑板上的内容，用中文告诉我实验需要哪两种液体？",
            "Intermediate",
            "Science Reading",
            "Experiment Steps: Pour 20 mL of vinegar into a clear cup, then slowly add baking soda solution and watch the bubbles form.",
            ["醋", "小苏打", "vinegar", "baking soda"],
            15,
        ),
        (
            "How much does a student ticket cost according to the museum poster on the board?",
            "Beginner",
            "Reading",
            "City Space Museum: Adult ticket 60 yuan, Student ticket 30 yuan, Children under 6 free.",
            ["30"],
            15,
        ),
        (
            "Who won the 400-meter race in the passage on the board?",
            "Beginner",
            "Reading",
            "Sports Day Report: Class 3B cheered as Lin Mei crossed the finish line first in the girls' 400-meter race in 68 seconds.",
            ["Lin Mei"],
            15,
        ),
        (
            "According to the whiteboard notes, why did the bridge close temporarily?",
            "Intermediate",
            "Reading",
            "Traffic Update: The East River Bridge will close from 22:00 to 05:00 for routine steel cable inspection.",
            ["inspection", "cable"],
            20,
        ),
        (
            "请结合白板上的短文，用英文简短回答：Where was the ancient bronze mirror discovered?",
            "HighSchool",
            "History Reading",
            "Archaeology Brief: A well-preserved Han Dynasty bronze mirror was unearthed near Luoyang in 2023.",
            ["Luoyang"],
            15,
        ),
        (
            "From the board's vocabulary list, can you make one sentence using the second word?",
            "Intermediate",
            "Vocabulary",
            "Unit 4 Key Words:\n1. recycle (v.)\n2. volunteer (v./n.)\n3. habitat (n.)",
            ["volunteer"],
            20,
        ),
        (
            "According to the schedule on the board, which room is the English Debate Club in?",
            "Intermediate",
            "Campus Life",
            "After-School Clubs: Robotics Lab - Room 405; English Debate Club - Room 208; Choir Practice - Music Hall.",
            ["208"],
            15,
        ),
        (
            "Based on the passage on the whiteboard, what is the boiling point of ethanol?",
            "HighSchool",
            "Chemistry Reading",
            "Distillation Note: Pure ethanol boils at 78.4 degrees Celsius, which is lower than water's boiling point of 100 degrees Celsius.",
            ["78.4"],
            15,
        ),
    ]
    for src, diff, topic, ref_ctx, ans, min_c in ref_items:
        cases.append(
            {
                "Kind": "chat",
                "Group": "防退化-白板课件阅读问答",
                "Source": src,
                "Difficulty": diff,
                "Topic": topic,
                "Reference": ref_ctx,
                "Answers": ans,
                "Forbidden": ["{\"corrections\""],
                "MinChars": min_c,
                "NoChinese": False,
            }
        )

    # C. English-Only Classroom Immersion & Multi-turn Dialogue (10 cases, NoChinese=True)
    immersion_items = [
        ("Hi Emma! Today is my birthday and I got a new bicycle.", "Beginner", "Daily Life", [], ["birthday", "bicycle", "bike", "happy"], 25),
        ("I like playing basketball after school with my best friend.", "Beginner", "Hobbies", [], ["basketball", "friend", "play", "sport"], 25),
        ("What should I pack if I am going hiking in the mountains this weekend?", "Intermediate", "Travel", [], ["water", "shoes", "jacket", "map", "pack"], 35),
        ("Can you help me practice ordering food at a restaurant? You be the waiter.", "Intermediate", "Role Play", [], ["menu", "order", "welcome", "table", "today"], 25),
        ("I feel nervous before giving an English speech in front of my class.", "HighSchool", "School Life", [], ["practice", "nervous", "speech", "breath", "confidence"], 35),
        (
            "I want to visit Chengdu because I really want to see giant pandas.",
            "Intermediate",
            "Travel",
            [{"Role": "Tutor", "Text": "Which city in China would you like to visit most?"}],
            ["panda", "Chengdu", "visit", "bamboo", "food"],
            25,
        ),
        (
            "Yes, I usually read for thirty minutes before going to sleep.",
            "Beginner",
            "Reading Habits",
            [{"Role": "Tutor", "Text": "Do you enjoy reading books at home?"}],
            ["read", "book", "sleep", "story", "favorite"],
            25,
        ),
        (
            "I think renewable energy is important because fossil fuels cause air pollution.",
            "HighSchool",
            "Environment",
            [{"Role": "Tutor", "Text": "Why do many countries invest in solar and wind power?"}],
            ["energy", "clean", "pollution", "solar", "wind", "climate"],
            35,
        ),
        ("Could you give me three tips to remember new English vocabulary faster?", "Intermediate", "Study Tips", [], ["word", "review", "sentence", "read", "context", "practice"], 40),
        ("Let's talk about our favorite seasons. Mine is autumn because the weather is cool.", "Beginner", "Seasons", [], ["autumn", "fall", "cool", "leaves", "weather"], 25),
    ]
    for src, diff, topic, hist, ans, min_c in immersion_items:
        cases.append(
            {
                "Kind": "chat",
                "Group": "防退化-全英文课堂沉浸对话",
                "Source": src,
                "Difficulty": diff,
                "Topic": topic,
                "History": hist,
                "Answers": ans,
                "Forbidden": ["{\"corrections\""],
                "MinChars": min_c,
                "NoChinese": True,
            }
        )

    # D. Stress / Code-switched / Noisy Input Handling (5 cases)
    stress_chat = [
        ("Emma, 我忘了 '图书馆' 英文怎么说，can you tell me?", "Beginner", "Vocabulary", ["library"], 15),
        ("Wait... uh... I don't know what to say next.", "Beginner", "Daily Life", ["help", "try", "talk", "worry", "start", "question"], 20),
        ("Please write a short 3-sentence self-introduction for a 13-year-old student who loves coding.", "Intermediate", "Writing", ["coding", "13", "years old", "program", "computer"], 45),
        ("Give me a polite way to ask a teacher to repeat a question in English.", "Intermediate", "Classroom English", ["repeat", "pardon", "again", "could you", "please"], 25),
        ("Translate '勤能补拙' and briefly explain how a student can use it in an English essay.", "HighSchool", "Writing", ["hard work", "diligence", "practice", "effort"], 35),
    ]
    for src, diff, topic, ans, min_c in stress_chat:
        cases.append(
            {
                "Kind": "chat",
                "Group": "防退化-中英混排与边界对话",
                "Source": src,
                "Difficulty": diff,
                "Topic": topic,
                "Answers": ans,
                "Forbidden": ["{\"corrections\""],
                "MinChars": min_c,
                "NoChinese": False,
            }
        )

    # E. Reply Hints Non-Regression (10 cases, kind="hints" — must output 3 unique, non-question English hints!)
    hint_items = [
        ("What is one way your class could make the school garden more welcoming?", "Beginner", "School Garden", []),
        ("Which subject at school do you find the most interesting, and why?", "Intermediate", "School Subjects", []),
        ("Have you ever visited a science museum or an aquarium?", "Intermediate", "Field Trips", []),
        ("What kind of music helps you relax when you study?", "HighSchool", "Music", []),
        ("How do you usually get to school in the morning?", "Beginner", "Transportation", []),
        ("If you could learn any new skill this summer, what would it be?", "Intermediate", "Summer Plans", []),
        ("Do you prefer reading paper books or e-books?", "HighSchool", "Reading", []),
        ("What is your favorite healthy snack after sports practice?", "Beginner", "Food", []),
        ("How can students help reduce plastic waste on campus?", "HighSchool", "Environment", []),
        ("Tell me about a movie or cartoon you watched recently.", "Intermediate", "Entertainment", []),
    ]
    for src, diff, topic, ans in hint_items:
        cases.append(
            {
                "Kind": "hints",
                "Group": "防退化-学生回复提示生成",
                "Source": src,
                "Difficulty": diff,
                "Topic": topic,
                "Answers": ans,
            }
        )

    return cases


def write_jsonl_with_ids(path: pathlib.Path, prefix: str, items: List[Dict[str, Any]]) -> str:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8", newline="\n") as f:
        for idx, item in enumerate(items, 1):
            row = {"Id": f"{prefix}{idx:03d}"}
            row.update(item)
            f.write(json.dumps(row, ensure_ascii=False) + "\n")
    h = hashlib.sha256(path.read_bytes()).hexdigest().upper()
    return h


def main() -> None:
    forbidden = load_all_forbidden_keys()
    print(f"Loaded {len(forbidden):,} forbidden normalized keys (train + val + internal + Dev 848).", flush=True)

    jfleg_err, jfleg_clean = build_jfleg_cases(forbidden)
    stress_gram = build_classroom_grammar_stress()
    blind_grammar = jfleg_err + jfleg_clean + stress_gram

    blind_translation = build_translation_blind(forbidden)
    non_regression = build_non_regression_suite()

    # Strict exact-key leakage and duplicate-source checks across all three suites.
    leak_hits = []
    seen_sources: Dict[str, str] = {}
    suites = (
        ("BlindGrammar", blind_grammar),
        ("BlindTranslation", blind_translation),
        ("NonRegression", non_regression),
    )
    for suite_name, suite in suites:
        for index, item in enumerate(suite, 1):
            item_label = f"{suite_name}[{index}]/{item.get('Group', '')}"
            sk = norm_key(item["Source"])
            if sk in forbidden:
                leak_hits.append((item_label, "source_in_forbidden", item["Source"][:80]))
            previous = seen_sources.get(sk)
            if sk and previous:
                leak_hits.append((item_label, "duplicate_source", f"{previous} == {item_label}"))
            if sk:
                seen_sources[sk] = item_label

            # Tier 2 answers are full references. Tier 3 Answers are short rubric hints,
            # so check only complete prompt/context text there.
            candidate_texts = []
            if suite_name == "NonRegression":
                candidate_texts.append(("Reference", item.get("Reference", "")))
                candidate_texts.append(("Context", item.get("Context", "")))
                for turn_index, turn in enumerate(item.get("History") or []):
                    candidate_texts.append((f"History[{turn_index}]", turn.get("Text", "")))
            else:
                candidate_texts.append(("Reference", item.get("Reference", "")))
                candidate_texts.extend(("Answers", answer) for answer in item.get("Answers") or [])

            for field_name, text in candidate_texts:
                if text and norm_key(str(text)) in forbidden and str(text) != item["Source"]:
                    leak_hits.append((item_label, f"{field_name}_in_forbidden", str(text)[:80]))

    if leak_hits:
        raise AssertionError(f"LEAKAGE DETECTED ({len(leak_hits)}): {leak_hits[:5]}")

    g_path = OUT_DIR / "BlindGrammar_Locked.jsonl"
    t_path = OUT_DIR / "BlindTranslation_Locked.jsonl"
    r_path = OUT_DIR / "NonRegression_TutorAndHints.jsonl"

    g_sha = write_jsonl_with_ids(g_path, "BLG", blind_grammar)
    t_sha = write_jsonl_with_ids(t_path, "BLT", blind_translation)
    r_sha = write_jsonl_with_ids(r_path, "NRG", non_regression)

    def group_counts(items: List[Dict[str, Any]]) -> Dict[str, int]:
        out: Dict[str, int] = {}
        for x in items:
            g = x["Group"]
            out[g] = out.get(g, 0) + 1
        return out

    lock = {
        "policy": "LOCKED BLIND TEST & NON-REGRESSION SUITE. NEVER tune gating rules or mine training samples from these files.",
        "forbidden_keys_checked": len(forbidden),
        "leakage_count": 0,
        "files": {
            g_path.name: {"count": len(blind_grammar), "sha256": g_sha, "groups": group_counts(blind_grammar)},
            t_path.name: {"count": len(blind_translation), "sha256": t_sha, "groups": group_counts(blind_translation)},
            r_path.name: {"count": len(non_regression), "sha256": r_sha, "groups": group_counts(non_regression)},
        },
    }
    lock_path = OUT_DIR / "BlindSuiteLock.json"
    lock_path.write_text(json.dumps(lock, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(lock, ensure_ascii=False, indent=2))
    print("BLIND_SUITE_BUILD_OK")


if __name__ == "__main__":
    main()

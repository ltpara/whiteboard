# Gemma 模型 K12 英文翻译与英文纠错外部语料评测方案

> 创建日期：2026-12-21  
> 目标模型与管线：`gemma-4-E2B-it-Q4_K_M.gguf` + `LocalEnglishTutorService` + `ClassroomAi.Tests --tutor-eval`  
> 适用范围：K12（小学 / 初中 / 高中及中高考）场景下的**英文中英互译（Translation）**与**英文语法纠错（English GEC）**准确度摸底与回归验证

---

## 一、背景与现有评测基线盘点

项目在 `ClassroomAi.Tests/Data/` 下已建设 13 份自编评测集（合计 **1,008 条**用例），覆盖小学/初中/高中核心句型、缺口补齐与对抗样例：

| 文件 | 条数 | 说明 |
| :--- | ---: | :--- |
| `TutorK12PrimaryGrammar.jsonl` / `TutorK12PrimaryTranslation.jsonl` | 112 / 70 | 小学段语法与翻译 |
| `TutorK12JuniorGrammar.jsonl` / `TutorK12JuniorTranslation.jsonl` | 100 / 90 | 初中段语法与翻译 |
| `TutorK12SeniorGrammar.jsonl` / `TutorK12SeniorTranslation.jsonl` | 110 / 90 | 高中段语法与翻译 |
| `TutorGrammarExtended.jsonl` / `TutorGrammarGaps.jsonl` | 80 / 60 | 扩展句型与课标缺口补齐 |
| `TutorTranslationPatterns.jsonl` | 70 | K12 核心句型与表达陷阱翻译 |
| `TutorK12Adversarial.jsonl` / `TutorK12Stress.jsonl` | 66 / 82 | 易错对抗、长文与跨学科压力 |
| `TutorRegression.jsonl` / `TutorIndependent.jsonl` | 48 / 30 | 回归集与独立基线 |

**引入外部公开 K12 语料的必要性：**
1. **避免自编题过拟合**：检验 Prompt、规则后处理与模型在真实考题、真实学生作文上的泛化能力。
2. **还原真实错误分布**：真实 K12 学生文本存在“一句多错”、标点/大小写混乱、中式直译、逗号拼接等长尾现象。
3. **建立客观横向基准**：借助公开数据集与标准指标（ERRANT $F_{0.5}$、chrF++/BLEU、COMET/LLM-Judge），便于对比不同量化版本、Prompt 或后续换模（如 Gemma 新版本/不同参数量）的真实收益。

---

## 二、外部语料清单与下载地址（2026-12-22 联网核验更新）

> **网络连通性与下载门槛实测说明（Windows 本地环境）**：
> - `github.com`、`hf-mirror.com`、`www.cl.cam.ac.uk`、`corpus.bfsu.edu.cn`、`arxiv.org` 均已实测返回 **HTTP 200**；`huggingface.co` 直连易超时，请统一走 **`hf-mirror.com`**。
> - 下表已通过 Hugging Face API 逐一核验 **`gated=False`（免 Token 直接下载）** 与 **`gated=auto`（需登录 HF 同意协议并配 Token）**，优先推荐使用免登录直下源。

### 2.1 英文翻译（中英互译）语料

| 优先级 | 数据集名称 | 学段与覆盖场景 | 官方地址 | 国内直连 / 镜像地址 | 门槛与当前验证状态 |
| :---: | :--- | :--- | :--- | :--- | :--- |
| **P0** | **AnkiChi_English** | 高中 / 上海高考中译英真题、模拟题、考纲例句 | https://github.com/iskyzh/AnkiChi_English | 同左（GitHub 直连） | CC-BY-4.0 / 免登录；✅ 已纳入 v1（180 题） |
| **P0** | **MME-SCI** | 高考数理化生真题（1,019+ 题）专业中英平行对照，专测公式/单位/术语 | https://huggingface.co/datasets/JCruan/MME-SCI | https://hf-mirror.com/datasets/JCruan/MME-SCI | `gated=False` 免登录；✅ 已纳入 v1（20 题） |
| **P0** | **GSM8K_zh** *(新增)* | **小学～初中数学应用题**（8,500 题，同文件内含原版英文 `question` + 中文 `question_zh` 平行对照） | https://huggingface.co/datasets/meta-math/GSM8K_zh | https://hf-mirror.com/datasets/meta-math/GSM8K_zh | `gated=False` 单文件 `GSM8K_zh.json` 直下；⬜ 待纳入 |
| **P0** | **OPUS-100 (`en-zh`)** *(新增)* | 100 万级中英平行句对（含 `test`/`validation` Parquet），配合 `ECDICT zk` 词表过滤后可高质量抽取小学～初中日常短句 | https://huggingface.co/datasets/Helsinki-NLP/opus-100 | https://hf-mirror.com/datasets/Helsinki-NLP/opus-100 | `gated=False` 免登录（替代需授权的 Tatoeba）；⬜ 待纳入 |
| **P0** | **GAOKAO-Math24** | 2024 高考数学真题及英文对照翻译，专测高中数学表达式保真 | https://github.com/zhengaq/GAOKAO-Math24 | 同左（GitHub 直连） | 公开仓库免登录；⬜ 待纳入 |
| **P0** | **ECDICT / HK-SHAO 词库** | 含 `zk`（中考）/ `gk`（高考）标签的词表与双语例句，用于按学段分级过滤 | https://github.com/skywind3000/ECDICT | https://github.com/HK-SHAO/English-Dictionary | MIT 免登录；✅ 已用于过滤 |
| **P1** | **OlympiadBench** *(新增)* | 高中高考（CEE）与数理竞赛双语（En/Zh）题目库，测高阶理工公式与专业术语 | https://huggingface.co/datasets/Hothan/OlympiadBench | https://hf-mirror.com/datasets/Hothan/OlympiadBench <br> https://github.com/OpenBMB/OlympiadBench | `gated=False` 免登录；⬜ 待纳入 |
| **P1** | **FLORES+ (`eng_Latn-zho_Hans`)** *(新增)* | Meta / OLDI 国际权威人工精译评测集（~2,000 句百科/新闻平行句），适合作为域外通用翻译金标基准 | https://huggingface.co/datasets/openlanguagedata/flores_plus | https://hf-mirror.com/datasets/openlanguagedata/flores_plus | `gated=auto`（需 HF Token）；⬜ 可选域外金标 |
| **P1** | **Tatoeba MT (`zho-eng`)** | 大规模日常口语中英平行句对 | https://huggingface.co/datasets/Helsinki-NLP/tatoeba_mt | https://hf-mirror.com/datasets/Helsinki-NLP/tatoeba_mt | `gated=auto`（需 HF Token）；建议优先用 `OPUS-100` |
| **P1** | **Overseas Chinese Edu Data** | K12 阶段中英双语教育参考资料（含来源标注） | https://huggingface.co/datasets/huayiguide/overseas-chinese-education-data | https://hf-mirror.com/datasets/huayiguide/overseas-chinese-education-data <br> https://github.com/Birong-byte/overseas-chinese-edu-data | CC-BY-4.0 免登录；⬜ 待纳入 |
| **P1** | **K12textbook / cn-k12** | 国内小学、初中、高中课本提取文本及 K12 考题英译语料 | https://huggingface.co/datasets/opendatalab/K12textbook | https://hf-mirror.com/datasets/opendatalab/K12textbook <br> https://hf-mirror.com/datasets/aslawliet/cn-k12 | 公开数据集（需清洗去噪）；⬜ 待纳入 |
| **P1** | **TowerBlocks-v0.2** *(新增)* | Unbabel 开源高质量指令式多语翻译语料（含 `en-zh` 高质量句对） | https://huggingface.co/datasets/Unbabel/TowerBlocks-v0.2 | https://hf-mirror.com/datasets/Unbabel/TowerBlocks-v0.2 | `gated=False` 免登录；⬜ v2 扩充备选 |
| **P2** | **RACE / UM-Corpus (Education)** | `RACE` 含 2.8 万篇中高考阅读（无中文译文，适合无参考 LLM-Judge）；`UM-Corpus` 含教育领域双语 | https://huggingface.co/datasets/ehovy/race | https://hf-mirror.com/datasets/ehovy/race <br> https://github.com/quincyliang/nlp-public-dataset | `RACE` 无中文参考，仅作无参考扩充 |
| **参考** | **PEP 点读 / 新概念 NCE** *(仅限内部测试)* | `cyforkk/pep-english-words`（人教版 PEP 词句）、`iChochy/NCE`（新概念 1–4 册分级双语单句） | https://github.com/cyforkk/pep-english-words | https://github.com/iChochy/NCE <br> https://github.com/TapXWorld/ChinaTextbook | ⚠️ 含教材版权，**仅限本地内部离线评测，严禁公开发布/商用分发** |

### 2.2 英文语法纠错（English GEC）语料与评测工具

| 优先级 | 数据集 / 工具名称 | 学段与覆盖场景 | 官方地址 | 国内直连 / 镜像地址 | 特点与当前验证状态 |
| :---: | :--- | :--- | :--- | :--- | :--- |
| **P0** | **FEANEL (2025)** *(重磅新增)* | **1,000 篇中国 K12 学生真实英语作文**（500 小学 + 500 中学，8,676 处专家标注最小编辑纠错、29 类错误、严重度与解释；arXiv:2511.22883） | https://huggingface.co/datasets/Feanel/FEANEL | https://hf-mirror.com/datasets/Feanel/FEANEL <br> https://arxiv.org/abs/2511.22883 | **`gated=False` 免登录直下**（`elementary.json` + `secondary.json`）！**完美补齐中国中小学真实中式英语最大缺口**；⬜ 优先纳入 |
| **P0** | **BEA-2019 (`W&I+LOCNESS`)** | 按 **CEFR A / B / C** 与母语 **N** 分级的真实学生写作（~4.5 万句），标准 M2 编辑标注 | https://www.cl.cam.ac.uk/research/nl/bea2019st/ | https://hf-mirror.com/datasets/martinsr/wi_locness <br> https://hf-mirror.com/datasets/lzc03211/wi_locness | ✅ 已纳入 v1（200 题：CEFR A/B + 微扰 + ASR + 无错守门 60） |
| **P0** | **GAOKAO-Bench** | 2010–2023+ 全国卷高考真题，含英语短文改错与语法填空 | https://github.com/OpenLMLab/GAOKAO-Bench | 同左（GitHub）<br> https://hf-mirror.com/datasets/RUCAIBox/gaokao-bench | ⚠️ v1 仅抽出 **8 题**，待结合 `AI-Gaokao` 补齐至 40 题 |
| **P0** | **AI-Gaokao** | 高考英语专项数据集，含结构化 `writing-grammar`（短文改错）子集 | https://github.com/ExpressAI/AI-Gaokao | 同左（GitHub 直连） | 免登录直连；⬜ 待拉取补齐高考改错 |
| **P1** | **Chinese Middle School English Exams** | 10 万+ 条中国**初中 7–9 年级**结构化英语考题（按 `grade7/8/9` 分目录，含完形/单选/阅读） | https://huggingface.co/datasets/dry-melon/Chinese-middle-school-English-exam-questions | https://hf-mirror.com/datasets/dry-melon/Chinese-middle-school-English-exam-questions | `gated=False` 免登录直下；可提取初中语法高频干扰项构造错题；⬜ 待纳入 |
| **P1** | **CoEdIT (`gec` 子集)** | Grammarly 开源的指令式英文语法纠错语料（`train.jsonl` + `validation.jsonl`） | https://huggingface.co/datasets/grammarly/coedit | https://hf-mirror.com/datasets/grammarly/coedit | `gated=False` 免登录直下；⬜ v2 扩充备选 |
| **P1** | **JFLEG** | 面向流利度（Fluency）的多参考英文纠错集（每句 4 个参考改写） | https://huggingface.co/datasets/jhu-clsp/jfleg | https://hf-mirror.com/datasets/jhu-clsp/jfleg | `gated=False` 免登录；仅作独立流利度观测项 |
| **P1** | **TECCL V1.1 / CLEC (`ST2`)** | 北外中国学习者作文库（~180 万词，小/初/高全覆盖）与 CLEC 高中子集 | https://corpus.bfsu.edu.cn/ | 同左（官网可直连，学术免费申请） | 需学术申请（注：`FEANEL` 已覆盖其精华专家精标子集） |
| **工具** | **ERRANT** | 英文 GEC 国际标准评测与 25 类错误分桶工具 | https://github.com/chrisjbryant/errant | 同左（GitHub 直连，`pip install errant`） | ✅ 已集成至 `scripts/score_external_k12_eval.py` |

---

## 三、国内环境下载与本地存储规范

建议将外部语料统一拉取至 `.\.build\external_corpora\`（已被 `.gitignore` 忽略，避免大文件污染代码仓库），清洗抽样后的评测集再放入 `ClassroomAi.Tests\Data\External\`。

### 3.1 PowerShell 环境变量与依赖准备
```powershell
# 1. 配置 Hugging Face 国内镜像
$env:HF_ENDPOINT = "https://hf-mirror.com"

# 2. 创建本地语料目录
New-Item -ItemType Directory -Force -Path .\.build\external_corpora | Out-Null

# 3. 安装 Python 数据下载与评测依赖（建议使用独立 venv）
pip install -U huggingface_hub datasets errant sacrebleu
python -m spacy download en_core_web_sm
```

### 3.2 P0 核心语料一键拉取命令
```powershell
# GitHub 仓库直连克隆
git clone --depth 1 https://github.com/iskyzh/AnkiChi_English.git .\.build\external_corpora\AnkiChi_English
git clone --depth 1 https://github.com/OpenLMLab/GAOKAO-Bench.git .\.build\external_corpora\GAOKAO-Bench
git clone --depth 1 https://github.com/ExpressAI/AI-Gaokao.git .\.build\external_corpora\AI-Gaokao
git clone --depth 1 https://github.com/zhengaq/GAOKAO-Math24.git .\.build\external_corpora\GAOKAO-Math24
git clone --depth 1 https://github.com/skywind3000/ECDICT.git .\.build\external_corpora\ECDICT

# Hugging Face 镜像下载（依赖上方 HF_ENDPOINT，以下均为 gated=False 免登录直下）
huggingface-cli download --repo-type dataset Feanel/FEANEL --local-dir .\.build\external_corpora\FEANEL
huggingface-cli download --repo-type dataset martinsr/wi_locness --local-dir .\.build\external_corpora\wi_locness
huggingface-cli download --repo-type dataset JCruan/MME-SCI --local-dir .\.build\external_corpora\MME-SCI
huggingface-cli download --repo-type dataset meta-math/GSM8K_zh --local-dir .\.build\external_corpora\GSM8K_zh
huggingface-cli download --repo-type dataset Helsinki-NLP/opus-100 --include "en-zh/*" --local-dir .\.build\external_corpora\opus-100
huggingface-cli download --repo-type dataset Hothan/OlympiadBench --local-dir .\.build\external_corpora\OlympiadBench
huggingface-cli download --repo-type dataset grammarly/coedit --local-dir .\.build\external_corpora\coedit
huggingface-cli download --repo-type dataset dry-melon/Chinese-middle-school-English-exam-questions --local-dir .\.build\external_corpora\middle_school_exams
```

---

## 四、测试方案设计（英文翻译 + 英文纠错）

考虑到本地运行 `gemma-4-E2B-it-Q4_K_M.gguf` 的单题推理耗时，建议采用**两级评测规模**：
- **快速外部摸底集（v1，合计 440 题）**：日常调优 Prompt / 后处理后 15–25 分钟内可跑完。
- **全量外部基准集（v2，合计 1,500+ 题）**：用于版本发布前封板验收与跨模型横向对比。

### 4.1 英文翻译评测方案（`ExternalK12Translation.jsonl`，首期 200 题，同集对比 Gemma 4 vs HY-MT1.5）

| 分层维度 | 题数 | 语料来源 | 翻译方向 | 核心考察点 |
| :--- | ---: | :--- | :--- | :--- |
| **小学～初中基础句** | 60 | `Tatoeba`（按 `ECDICT` `zk` 词表过滤、词长 6–18 词） | 英译汉 30 + 汉译英 30 | 基础时态、常见固定句型、无漏译/错译、口语自然度 |
| **高中 / 高考平行句** | 80 | `AnkiChi_English`（汉译英 50 + 反向英译汉 30，均带权威平行参考译文） | 汉译英 50 + 英译汉 30 | 从句拆分合并、倒装/强调/非谓语、长难句语序重组 |
| **课堂段落与 K12 教材** | 40 | `overseas-chinese-education-data` / `AnkiChi` 复合长句（均带平行参考译文） | 英译汉 20 + 汉译英 20 | 多句上下文连贯、多行排版保真（`LAYOUT`）、无多余解释性前缀 |
| **跨学科公式与理化术语** | 20 | `MME-SCI`（12）+ `GAOKAO-Math24`（8） | 英译汉 10 + 汉译英 10 | 公式符号、物理单位、化学式与数字原样保留，不篡改数值 |

> **说明**：
> - `RACE` 不含中文参考译文，不放入自动计算 `chrF++`/`sacreBLEU` 的主集，可按需作为无参考长难句 LLM-Judge 补充集。
> - 同一份 `ExternalK12Translation.jsonl` 将通过 `--tutor-eval`（Gemma 4 E2B）、`--translator-eval`（混元 HY-MT1.5-1.8B-Q6_K）及 `--marian-eval`（Marian ONNX）三引擎同集对比。

**清洗与去重规则：**
1. 与现有 `ClassroomAi.Tests/Data/*.jsonl` 做文本归一化去重，确保 100% 为未见样本（Unseen）。
2. 剔除含乱码、超长（> 600 字符，避免超出单次课堂短文本场景）或明显机器烂译的脏样本。
3. 保留完整参考译文（写入 `Reference` 字段并随 `--tutor-eval` 结果落盘，用于 `sacreBLEU` / `chrF++` / 要素保真核对）。

### 4.2 英文语法纠错评测方案（`ExternalK12Grammar.jsonl`，首期 240 题）

| 分层维度 | 题数 | 语料来源 | 正/错比例 | 核心考察点 |
| :--- | ---: | :--- | :--- | :--- |
| **小学～初中基础纠错（CEFR A）** | 50 | `W&I+LOCNESS` **dev 集**（CEFR-A 子集，经 detokenize 还原，含 1–3 处 edits） | 50 错 | 基础主谓一致、be 动词、单复数、冠词、基础介词、拼写 |
| **高中进阶纠错（CEFR B）** | 50 | `W&I+LOCNESS` **dev 集**（CEFR-B 子集，经 detokenize 还原） | 50 错 | 时态呼应、从句引导词、非谓语、搭配错误、一句多错 |
| **高考短文改错（拆句 + Context）** | 40 | `GAOKAO-Bench` / `AI-Gaokao` 拆分为单句（其中 15 题保留前句作为 `Context`） | 40 错 | 单句与跨句时态呼应、固定搭配、避免撞上 `Align()` 512 字符/16 编辑上限 |
| **中国学生高频错句与口语 ASR 场景** | 40 | 高考/中考真实错句提取 + 去标点/小写 ASR 风格变体（其中含反污染微扰样本） | 40 错 | 中式英语典型错误（`although...but`、`very like`、无主句等）及口语无标点鲁棒性 |
| **无错句守门集（防过纠）** | 60 | `LOCNESS`（母语者无错句 30）+ `W&I dev` 无编辑原句（30，均 detokenize） | 60 正 | **严测误报率（False Positive / Over-Correction）**，确保学生写对时不乱改 |

**特别约束（针对 `LocalEnglishTutorService` 业务特性）：**
- **数据预处理硬要求**：BEA-2019 仅从 `dev` / `train` 抽取（官方 `test` 无参考答案），且必须先做 **detokenize** 还原标点空格，避免原生 M2 空格分词触发大量标点误报。
- **规则层与模型层拆解**：通过 `LocalEnglishTutorService` 输出的 `GrammarTrace:` 诊断日志，拆分统计 `strict` 规则命中率、Stage-2 采纳率、Stage-3 恢复率以及 **Stage-2 被 `GrammarSentenceEdits.Align` 静默拒收率（`stage2_align_rejected`）**。
- **`JFLEG` 定位**：与本引擎“最小必要编辑”目标相反，不纳入主评分集，仅按需作为独立流利度观测项。

---

## 五、评价指标体系与双轨验收标准

由于外部真实语料的翻译与纠错通常存在**多解性**（例如同一中文句子有多种地道英文译法，同一病句也有不止一种合理修法），不能只依赖精确字符串匹配，需采用 **“项目内自动化回归 + 外部标准 NLP 评分” 双轨制**：

### 5.1 轨道 A：直接复用 `ClassroomAi.Tests`（工程可用性与快速回归）

对应 [ClassroomAi.Tests/TutorEvaluation.cs](file:///d:/whiteboard/ClassroomAi.Tests/TutorEvaluation.cs) 的输出字段与错误分类（外部语料准确度以轨道 B 为主，轨道 A 聚焦工程红线，不拿单参考精确匹配率当最终准确度）：

| 维度 | 关注指标 | 计算方式 | 建议参考门槛（E2B-Q4_K_M） |
| :--- | :--- | :--- | :--- |
| **工程稳定性** | `RANGES_OR_ID` / 异常率 | 定位错误与超时异常占比 | **0%**（红线） |
| **异常规则回退率** | `FALLBACK` 占比 | 触发 `Local grammar fallback:` 的样本占比 | **≤ 2%** |
| **静默对齐拒收率** | `stage2_align_rejected` 占比 | `GrammarTrace:` 中 Stage-2 被 `Align()` 静默拒收的占比 | **≤ 8%**（用于拆分规则层 vs 模型本体贡献） |
| **格式/语种洁净度** | `LAYOUT` + `CHINESE_LEAK` / 输出校验失败率 | `ValidateTranslationOutput` + 换行符序列一致率 | **≥ 98%** |
| **过纠守门率** | `FALSE_POSITIVE` 率（仅无错句守门集） | 无错句被误改的比例 | **≤ 8%**（理想目标 ≤ 5%） |
| **推理延迟** | 单句中位数 / P95 耗时 | `elapsedMs` 统计（标明 Vulkan GPU 或 CPU 线程数） | 记录基线，监控不劣化（Vulkan GPU 约 5–15 分钟，纯 CPU 约 35–60 分钟） |

### 5.2 轨道 B：外部标准 NLP 离线评分脚本（客观准确度摸底）

对输出 JSONL 结果文件（已包含 `Source`、`actual`、`edits`、`Reference`、`diagnostics`），用 Python 脚本计算客观指标：

#### 1. 英文纠错（GEC）客观指标
- **ERRANT Span-level Precision / Recall / $F_{0.5}$**（核心主指标，参考区间：2B 量化模型在未见外部集目标 $F_{0.5} \ge 0.50$、Precision $\ge 0.60$）：
  - GEC 场景强调“宁缺毋滥、不要把学生对的改错”，因此使用 $F_{0.5}$：
    $$F_{0.5} = \frac{(1 + 0.5^2) \cdot P \cdot R}{0.5^2 \cdot P + R}$$
  - **错误类型分桶报告**：利用 ERRANT 的 25 类标签（如 `R:VERB:TENSE`、`R:VERB:SVA`、`M:DET`、`R:PREP`、`R:SPELL`、`R:WO` 等），直接定位 Gemma 在哪几类 K12 语法点上召回最低或误改最多。
- **无错句保持率（True Negative Rate）**：在 60 题无错句中 `actual == Source` 的比例（目标 $\ge 92\%$）。
- **规则层 vs 模型层归因**：根据 `GrammarTrace:` 分别统计 `strict_only`、`stage2_delta`、`stage2_direct`、`stage3_*`、`stage2_align_rejected` 占比。

#### 2. 英文翻译（MT）客观指标（Gemma 4 vs HY-MT1.5 vs Marian 同集对比）
- **chrF++ 与 sacreBLEU**（双向分别统计 En→Zh / Zh→En）：
  - En→Zh 使用 `sacrebleu --tokenize zh`，Zh→En 使用标准 `13a` 分词，同时汇报 `chrF++`（对形态变化和短句更稳健；参考基线：K12 平行句 `chrF++ ≥ 55`）。
- **学科要素保真率（Rule-based Check）**：针对 `MME-SCI` / `GAOKAO-Math24`，自动抽取数字、化学式、单位、公式变量，核对译文保留率（目标 ≥ 99%）。
- **低分错题本**：自动输出各引擎 `chrF++` 最低的 Top-20 样例供人工或强模型复盘。

---

## 六、JSONL 格式映射与执行流程

### 6.1 与现有 `--tutor-eval` 的字段映射

`ClassroomAi.Tests/TutorEvaluation.cs` 读取的 `TutorCase` 结构如下：
```json
// 英文翻译外部用例示例（ExternalK12Translation.jsonl）
{
  "Id": "EXT_T001",
  "Kind": "translation",
  "Group": "高考汉译英-AnkiChi",
  "Source": "直到昨天晚上我才得知这个消息。",
  "Direction": "ChineseToEnglish",
  "Answers": ["not until|didn't know|did not know", "yesterday evening|last night", "news"],
  "Reference": "I did not know the news until yesterday evening."
}

// 英文纠错外部用例示例（ExternalK12Grammar.jsonl）
{
  "Id": "EXT_G001",
  "Kind": "grammar",
  "Group": "CEFR-A-WI",
  "Source": "She go to school by bus every morning.",
  "Answers": ["She goes to school by bus every morning."],
  "Exact": true
}
```
> **说明**：现有 `TutorCase` 已内置 `Reference` 字段，刚好可用于保存外部语料的原始标准译文/标准改写，不影响 `--tutor-eval` 运行，同时供轨道 B 的 Python 评分脚本直接读取。对于外部翻译集，如果不手工编写 `Answers` 关键词组，可将 `Answers` 置为空数组 `[]`（`--tutor-eval` 会自动执行格式/语种/排版校验并完整落盘 `actual`），再交由轨道 B 计算 `chrF++` / `sacreBLEU` / LLM-Judge。

### 6.2 四步落地流程

1. **Step 1 — 下载原始语料**：按第三节命令将 P0 语料拉取到 `.\.build\external_corpora\`。
2. **Step 2 — 清洗与分层抽样**：编写转换脚本（建议放 `scripts/build_external_k12_eval.py`），完成去重、难度分桶，生成：
   - `ClassroomAi.Tests\Data\ExternalK12Translation.jsonl`（200 题）
   - `ClassroomAi.Tests\Data\ExternalK12Grammar.jsonl`（240 题）
3. **Step 3 — 跑 Gemma 4 与混元 HY-MT1.5 端到端推理**：
   ```powershell
   # 1. 跑外部 K12 英文翻译评测（Gemma 4 E2B）
   .\ClassroomAi.Tests\bin\Release\net10.0-windows\win-x64\ClassroomAi.Tests.exe `
     --tutor-eval D:\models\ClassroomAi\Tutor `
     .\ClassroomAi.Tests\Data\External\ExternalK12Translation.jsonl `
     .\.build\eval-external-translation-gemma.jsonl

   # 2. 同集对比混元 HY-MT1.5-1.8B-Q6_K 与离线 Marian
   .\ClassroomAi.Tests\bin\Release\net10.0-windows\win-x64\ClassroomAi.Tests.exe `
     --translator-eval D:\models\ClassroomAi\Translator `
     .\ClassroomAi.Tests\Data\External\ExternalK12Translation.jsonl `
     .\.build\eval-external-translation-hymt.jsonl

   .\ClassroomAi.Tests\bin\Release\net10.0-windows\win-x64\ClassroomAi.Tests.exe `
     --marian-eval D:\models\Translation `
     .\ClassroomAi.Tests\Data\External\ExternalK12Translation.jsonl `
     .\.build\eval-external-translation-marian.jsonl

   # 3. 跑外部 K12 英文纠错评测（Gemma 4 E2B）
   .\ClassroomAi.Tests\bin\Release\net10.0-windows\win-x64\ClassroomAi.Tests.exe `
     --tutor-eval D:\models\ClassroomAi\Tutor `
     .\ClassroomAi.Tests\Data\External\ExternalK12Grammar.jsonl `
     .\.build\eval-external-grammar-gemma.jsonl
   ```
4. **Step 4 — 双轨汇总与错因分析**：运行离线评分脚本（ERRANT + sacreBLEU/chrF++ + 过纠率/回退率统计），输出按学段与错误类型拆分的摸底报告，指导后续 Prompt 优化、规则补丁或模型选型。

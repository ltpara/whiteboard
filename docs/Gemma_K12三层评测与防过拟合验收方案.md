# Gemma-4-E2B K12 三层评测与防过拟合验收方案

> **制定日期**：2026-12-24
> **适用范围**：`gemma-4-E2B-it-Q4_K_M` 微调模型（`v1` / `v2` Stage 1 / Stage 2 / Model Soup）上线前最终选模与防退化验收。

---

## 一、为什么要升级为「三层评测」？

过去使用的 **848 题外部语料**（448 语法 + 400 翻译）虽然在训练集里严格保持 0 泄漏，但在多轮迭代中被反复用于「错题归因 → 门控调优（v1→v7）→ Stage 2 盲区补数 → Soup 权重选择」，因此在方法论上已转化为 **Dev 验证集**。

如果继续仅凭 848 题最高分拍板上线，存在两类核心风险：
1. **隐性过拟合风险**：模型与门控规则在 848 题上得分很高，但在未见过的真实学生句型、多句段落、OCR/手写噪声、跨学科术语上泛化不足。
2. **非微调能力退化风险（灾难性遗忘）**：微调数据 100% 为「语法改写 + 英汉互译」，可能损伤应用内同样依赖该模型的**外教对话、中文语法讲解、白板课件阅读问答、3 条回复提示生成**。

因此，上线选模正式采用 **Tier 1（Dev） + Tier 2（锁死盲测） + Tier 3（通用能力防退化）** 三层体系。

---

## 二、三层评测集总览与隔离铁律

| 层级 | 定位 | 数据集文件 | 题量 | 允许调参 / 归因？ |
|---|---|---|---:|:---:|
| **Tier 1：Dev 调参集** | 迭代诊断、门控打磨、训练中期抽检 | `ExternalK12Grammar*.jsonl` + `ExternalK12Translation*.jsonl` | **848**（448 语法 + 400 翻译） | 允许 |
| **Tier 2：锁死盲测集** | **最终选模泛化考卷**（从未见过的全新公开语料 + 多句/OCR/跨学科压力） | [BlindGrammar_Locked.jsonl](../ClassroomAi.Tests/Data/Blind/BlindGrammar_Locked.jsonl) + [BlindTranslation_Locked.jsonl](../ClassroomAi.Tests/Data/Blind/BlindTranslation_Locked.jsonl) | **320**（180 语法 + 140 翻译） | **严禁！** |
| **Tier 3：通用防退化集** | 验证微调未破坏对话、语法讲解、白板课件阅读与回复提示 | [NonRegression_TutorAndHints.jsonl](../ClassroomAi.Tests/Data/Blind/NonRegression_TutorAndHints.jsonl) | **50**（40 `chat` + 10 `hints`） | 仅用于守门验收 |

> **Tier 2 锁死铁律**：
> 1. 严禁针对 `BlindGrammar_Locked.jsonl` / `BlindTranslation_Locked.jsonl` 的错例去修改门控规则或补充相似训练样本；
> 2. 仅在候选模型全部训完后（对比 `原版 2B`、`v1 Soup`、`v2 S1`、`v2 S2`、`v2 Soup`）一次性盲跑评分；
> 3. 文件指纹锁死在 [BlindSuiteLock.json](../ClassroomAi.Tests/Data/Blind/BlindSuiteLock.json)。生成脚本对训练、验证、现有测试文本建立 `397,940` 个唯一归一化整句 key，并校验盲测题目与上下文。当前精确 key 命中为 **0**。该检查不涵盖子串、近似改写或语义相似。

---

## 三、Tier 2 与 Tier 3 详细构成

由 [build_blind_and_regression_eval.py](../scripts/build_blind_and_regression_eval.py) 生成并校验：

### 1. Tier 2 语法盲测集（`BlindGrammar_Locked.jsonl`，180 题）
- **JFLEG 真实多参考错句（80 题）**：来自 Johns Hopkins `JFLEG test`（从未进入任何训练/Dev 池），每句附带 **4 位母语标注员独立参考答案**，天然契合「答案不唯一」的老师口径。
- **JFLEG 真实正确守门（25 题）**：`JFLEG test` 中 ≥3/4 标注员均认为无需修改的真实学生正确句。
- **课堂盲测 - 多句段落错句（25 题）**：3 句连写 K12 段落，考察跨句时态、主谓一致与单复数，突破原 848 题仅测单句的局限。
- **课堂盲测 - OCR 与口语噪声（20 题）**：覆盖句点后漏空格（`morning.She`）、连字符粘连（`9:00-9:45`）、无标点口语转写、拼写/冠词混合错。
- **课堂盲测 - 困难正确句守门（30 题）**：3 句无错段落、学科缩写（`CO2`/`pH`/`DNA`/`RNA`/`NASA`/`CPU`/`LED`/`WHO`）、倒装句、强调句、书名与习语，专测 Clean FPR 底线。

### 2. Tier 2 翻译盲测集（`BlindTranslation_Locked.jsonl`，140 题）
- **WMT24++ 英译中（40 题）**：Google 2024 现代人工精译基准，均衡覆盖 `literary` / `speech` / `news` / `social`（各 10 题）。
- **WMT19 中译英（40 题）**：通用新闻与社会文化高质量人工译文。
- **K12 跨学科盲测（60 题，英译中 30 + 中译英 30）**：覆盖物理、化学、生物、数学公式、地理、历史、实验安全须知与多行作业清单排版保留。

### 3. Tier 3 通用能力防退化集（`NonRegression_TutorAndHints.jsonl`，50 题）
直接调用 `LocalEnglishTutorService.ReplyAsync` 与 `SuggestRepliesAsync`：
- **中文语法讲解与造句（15 题）**：检验模型是否仍能清晰讲解语法区别、造句，**不发生格式坍塌**（不误输出 JSON 或裸改写句）。
- **白板课件阅读问答（10 题）**：注入 `[Whiteboard Courseware Reference]`，检验模型是否依然准确读取黑板课件内容作答。
- **全英文课堂沉浸对话（10 题，`NoChinese=true`）**：覆盖 `Beginner` / `Intermediate` / `HighSchool` 及多轮历史连贯性，检验无中文泄漏、回答自然完整。
- **中英混排与边界对话（5 题）**：学生中英夹杂求助、卡壳引导、短文写作与成语解释。
- **学生回复提示生成（10 题，`kind="hints"`）**：验证 `SuggestRepliesAsync` 仍稳定返回 3 条去重、非问句、无中文泄漏的英文参考回复。

---

## 四、最终上线「一票否决」硬红线与选模流程

任何候选模型必须**先全部通过硬红线**，才有资格进入综合排名：

| 红线项 | 验收标准 | 检验层级 |
|---|---|---|
| **正确句误改率（Clean FPR）** | 语法正确守门组误改率 **`≤ 5%`**（55 题最多误改 2 题） | Tier 2 语法（JFLEG 正确 + 困难正确守门） |
| **有害改写率（True Error）** | 人工判为输出比原句更差的改写数 / 所有发生改写的输出数 **`≤ 2.5%`**；未改写的漏改率单独报告 | Tier 2 语法 + Tier 1 |
| **多句/OCR 稳定性** | 无复读死循环、无整段截断、无重叠 `GrammarCorrection` | Tier 2 语法（多句 + OCR） |
| **翻译底线** | 跨学科公式/数字/否定/换行完整保留，盲测 chrF 不低于原版 2B | Tier 2 翻译（140 题） |
| **通用教学防退化** | `chat` + `hints` 总通过率较原版 2B 下降不超过 **4 个百分点**（50 题最多净下降 2 题，且 0 例格式坍塌） | Tier 3（50 题） |
| **端侧资源约束** | 量化格式固定 **`Q4_K_M`（~3.18 GB）**，兼容 8 GB 内存教室机 | 导出阶段 |

**最终拍板顺序**：在所有满足上述 6 条红线的候选中（`v2 S1`、`v2 S2`、`v2 Soup 50/50`、`v2 + 原版权重退火 Soup`），以 **Tier 2 锁死盲测集综合表现为主、Tier 1 Dev 848 为辅** 选出最终部署版本。

---

## 五、一键运行命令（直接复用现有 `ClassroomAi.Tests`）

> 注意：为避免与 GPU 训练争抢显存，请等训练完成后再执行。

```powershell
$exe = "D:\whiteboard\ClassroomAi.Tests\bin\Release\net10.0-windows\win-x64\ClassroomAi.Tests.exe"
$python = "D:\whiteboard\.build\ft_venv\Scripts\python.exe"
$modelDir = "D:\Models\ClassroomAi\Tutor_FT_V2"   # 替换为待测模型目录
$outDir = "D:\whiteboard\.build\blind_eval_v2"

# 1. Tier 2 语法盲测 (180 题)
& $exe --tutor-eval $modelDir "D:\whiteboard\ClassroomAi.Tests\Data\Blind\BlindGrammar_Locked.jsonl" "$outDir\blind_gram.jsonl"

# 2. Tier 2 翻译盲测 (140 题)
& $exe --tutor-eval $modelDir "D:\whiteboard\ClassroomAi.Tests\Data\Blind\BlindTranslation_Locked.jsonl" "$outDir\blind_trans.jsonl"

# 3. Tier 3 通用对话与回复提示防退化 (50 题)
& $exe --tutor-eval $modelDir "D:\whiteboard\ClassroomAi.Tests\Data\Blind\NonRegression_TutorAndHints.jsonl" "$outDir\nonreg_chat_hints.jsonl"

# 4. 按参考答案评分。上面的翻译 pass 只代表输出格式和换行检查通过。
& $python "D:\whiteboard\scripts\score_external_k12_eval.py" --gemma-trans "$outDir\blind_trans.jsonl" --out-json "$outDir\blind_trans_scores.json"
& $python "D:\whiteboard\scripts\score_external_k12_eval.py" --gemma-gram "$outDir\blind_gram.jsonl" --out-json "$outDir\blind_gram_scores.json"
```

评分环境需要安装 `sacrebleu` 和 `errant`。首次使用可运行 `python -m pip install sacrebleu errant`，并安装 ERRANT 所需的 spaCy 英语模型 `python -m spacy download en_core_web_sm`。当前训练虚拟环境尚未安装这些依赖，安装完成后才能运行离线评分脚本。

翻译优劣以离线评分中的方向和分组 chrF++ 为准，并与原版 2B 使用相同数据和参数比较。语法输出中的 `pass` 接受 `Answers` 中任意一个完整参考答案。现有 ERRANT 报告每题只用第一个 `Reference`，JFLEG 多参考题的 ERRANT 汇总仅作辅助。Tier 3 自动通过条件检查格式、长度、关键词与语言泄漏，不能单独证明回答正确或自然。候选模型的 Tier 3 输出需要逐题复核，并报告配对通过/失败计数。

训练内的 `eval_loss` 按完整验证阶段的交叉熵总和除以全部有效移位标签数计算，并继续用于 `load_best_model_at_end` 的 checkpoint 选择。盲测集用于训练完成后的最终候选比较。

---

## 六、锁死文件校验指纹（SHA-256）

- `BlindGrammar_Locked.jsonl`（180 题）：`BB7B6D1D5062057F564F51977B70768984EE86A5D2C30B0B7F6975C071AA8F59`
- `BlindTranslation_Locked.jsonl`（140 题）：`0B28FBA5C399678CD786846786868CFB93CD5FBFD2A2F08D0C1B423263AB0284`
- `NonRegression_TutorAndHints.jsonl`（50 题）：`12F6FE52F5274057B18B1464BE518FD060C19A605EA6D9A90CA83D806B96E013`

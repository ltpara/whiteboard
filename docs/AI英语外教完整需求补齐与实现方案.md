# AI 英语外教与实时中英互译 — 完整需求补齐实现方案与实施步骤

> 更新日期：2026-12-16  
> 所属分支：`codex/ai-classroom-module`  
> 目标范围：对照项目 4 项初始核心需求，明确当前已完成基线、尚未补齐的缺口、详细技术架构方案、分阶段实施步骤与验收标准。

---

## 1. 初始需求全景与现状对标

### 1.1 四项初始需求

1. **虚拟人教学互动与对话转写**：完整演示从教学软件中打开虚拟人互动，支持与虚拟人英语对话互动，支持将师生的英语对话转写成英语文本。
2. **发音准确性打分**：支持对发音的准确性进行打分。
3. **常见语法错误纠正**：支持对常见的语法错误进行纠正，如单复数、时态、介词。
4. **一键实时中英互译**：支持一键中英互译，中文可以实时翻译成英文，英文可以实时翻译成中文。

### 1.2 当前完成度审计矩阵

| 需求 | 当前状态 | 已实现能力与代码落点 | 现存缺口 / 待补齐项 |
| :--- | :---: | :--- | :--- |
| **1. 虚拟人互动与对话转写** | **已完成 (98%)** | 授课模式「更多工具」与备课模式「学科工具」双入口直达 `AI 英语外教` 与 `中英实时互译`（`MainWindow.Tutor.cs` / `MainWindow.Translation.cs`）；3 套 K12 卡通外教形象与 6 态口型动画（`TutorAvatarControl`）；SenseVoiceSmall 中英自动识别 + Gemma 4 E2B IT 多轮对话 + 双引擎 Kokoro 24kHz 流式语音；支持对标科大讯飞的 Word `.docx`（默认，含学情概览表与内嵌无损归档）/ `.txt` / `.json` / `.md` 对话转写导出、导入往期档案或教师 Word/TXT 英语教案自动结构化生成跟读卡片，以及「📌 汇总重点对话到白板页」 | 仅剩结合真机麦克风做现场全链路演示复核 |
| **2. 发音准确性打分** | **已完成 (95%)** | 已完成 `PronunciationScoreSummary` / `WordPronunciationScore` / `PhonemePronunciationScore` / `PhonemeArticulationTips` 契约扩展、`FallbackPronunciationAssessmentService` 与可选 `AzurePronunciationAssessmentService`（`PronunciationApiSettingsStore` DPAPI 加密）；新增 `scripts/Get-PronunciationScorerModel.ps1` 拉取并校验 `wav2vec2-lv-60-espeak-cv-ft` INT8 ONNX 模型；实现 `LocalAcousticPronunciationService`（`EnglishPronunciationG2p` + `CtcGopScorer` CTC 强制对齐与 GOP 评分）；`MainWindow.Tutor.cs` 完成在线优先/离线兜底注入；`TutorWindow.Practice.cs` 升级跟读结果卡片为总分圆环徽章 + 三维进度条 + 红黄绿单词得分块 + 点击 0.78x 慢速示范与中文音素纠偏提示 + 动态能量星奖励 | 仅剩结合真机课堂录音持续微调口音宽容度 |
| **3. 常见语法错误纠正** | **已完成 (95%)** | 已完成 `OpenAiCompatibleGrammarFeedbackService` + `FallbackGrammarFeedbackService`（在线 API 优先，断网无缝回退本地 Qwen + 规则库）；扩容 `RuleBasedGrammarFeedbackService` 覆盖 35+ 单复数/时态（按分句隔离）/介词/冠词高频规则；新增 `LocateAndNormalize` + `Merge` 自动纠偏定位；升级学生气泡「✨ 魔法润色」为红绿对比高亮 + 彩色 `[单复数]/[时态]/[介词]` 徽章 + 中文讲解 + 范读/跟读（`commit 04b8b7b`） | 仅剩结合真实课堂语料持续扩充规则边界与验收回归 |
| **4. 一键实时中英互译** | **已完成 (98%)** | 独立窗口 `TranslationWindow` 支持分段方向切换（自动识别/中→英/英→中）+「⇄ 一键互换方向」、边说边翻语音实时互译（SenseVoice/Vosk 1.2s 快照 + Latest-Wins 离线 Marian 快速预览 + 定稿三层高精度翻译）、「🔊 朗读译文」与「译后自动朗读」（双引擎 Kokoro 中英自动路由）、「📌 插入白板」（带撤销的双语富文本卡片）；主白板选中文本对象支持右键菜单与属性栏「🌐 一键中英互译」浮卡（朗读/复制/➕ 译文追加到下方，支持 Ctrl+Z 撤销）；外教窗口支持「双语字幕」一键切换 | 仅剩结合真机麦克风做端到端授课联调 |

---

## 2. 模块一：发音准确性打分引擎实现方案（补齐需求 2）

### 2.1 架构设计原则

延续项目已建立的 `Fallback` 分层架构，做到**纯离线可用、在线可选增强、零伪造分数**：

```text
学生跟读录音 (16kHz Mono PCM)
       │
       ▼
AudioQualityAnalyzer (收音能量/信噪比/削波质检)
       │ 通过质检
       ▼
FallbackPronunciationAssessmentService (IPronunciationAssessmentService)
  ├── [优先·可选] OnlinePronunciationAssessmentService
  │     (Azure Speech Pronunciation Assessment / 讯飞 ISE，配置密钥且联网时启用)
  └── [默认·兜底] LocalAcousticPronunciationService (100% 本地离线 ONNX)
        ├── 1. 文本音素展开 (复用 KokoroEnglishPhonemizer ARPAbet/IPA)
        ├── 2. 声学帧级后验概率提取 (Wav2Vec2-CTC INT8 ONNX)
        ├── 3. CTC 强制对齐 (词/音素起止帧与置信度)
        └── 4. GOP (Goodness of Pronunciation) 评分算法 → 0~100 分
```

### 2.2 核心数据契约升级

修改 [PronunciationContracts.cs](file:///e:/whiteboard/ClassroomAi.Core/Feedback/PronunciationContracts.cs)，在保持向后兼容的前提下扩展评分结果结构：

```csharp
public sealed class PronunciationScoreSummary
{
    public double OverallScore { get; }          // 综合总分 0-100
    public double AccuracyScore { get; }         // 发音准确度 0-100 (音素 GOP 加权)
    public double CompletenessScore { get; }     // 完整度 0-100 (有效对齐词占比)
    public double FluencyScore { get; }          // 流利度 0-100 (语速节奏与异常停顿惩罚)
    public string EngineName { get; }            // "本地声学评测 (Wav2Vec2-GOP)" / "Azure 发音评测"
    public IReadOnlyList<WordPronunciationScore> Words { get; }
}

public sealed class WordPronunciationScore
{
    public string Word { get; }
    public double AccuracyScore { get; }         // 单词得分 0-100
    public TimeSpan Start { get; }
    public TimeSpan End { get; }
    public PronunciationWordStatus Status { get; } // Good(>=85) / Fair(60-84) / NeedsPractice(<60) / Omitted
    public IReadOnlyList<PhonemePronunciationScore> Phonemes { get; }
}

public sealed class PhonemePronunciationScore
{
    public string Phoneme { get; }               // 目标音素 (如 /θ/, /æ/, /r/)
    public double Score { get; }                 // 0-100
    public string Tip { get; }                   // 常见发错提示（如“舌尖轻触上齿背”）
}
```

### 2.3 纯本地离线声学打分方案（Wav2Vec2-CTC + GOP）

1. **模型选型与部署（明确锁定音素级 CTC 模型）**
   - 锁定开源音素级英文语音声学模型 **`wav2vec2-lv-60-espeak-cv-ft` (INT8 量化 ONNX)**（或基于已引入 Sherpa-ONNX 英文 MFA 声学模型）；**避免选用字母级 `wav2vec2-base-960h`**（其输出词表为 26 个英文字母而非 IPA 音素，无法给出精准音素级 `/θ/`、`/æ/` 得分，且拼写与发音分离词如 `though / knight` 易导致字母 GOP 失真）。
   - 建立显式的 **eSpeak 音素词表 ↔ `KokoroEnglishPhonemizer` 展示 IPA 映射表**，确保参考音素序列与模型输出维度严格一致。
   - 新增下载与校验脚本 `scripts/Get-PronunciationScorerModel.ps1`（UTF-8 with BOM），将 `model.int8.onnx`、`vocab.json`、`manifest.json`（含 SHA-256 校验值）安装到：
     `%LOCALAPPDATA%\ltpara\Whiteboard\Models\ClassroomAi\Pronunciation\`。
2. **声学 GOP（Goodness of Pronunciation）打分算法**
   - **Step 1 预处理**：复用 `AudioSignalPreprocessor` 进行 16kHz 单声道 DC 去偏移与幅度归一化，剔除首尾静音段。
   - **Step 2 声学推理**：输入 ONNX Runtime 得到帧级 Log-Softmax 后验概率矩阵 $L \in \mathbb{R}^{T \times V}$。
   - **Step 3 CTC 强制对齐**：将参考句转为字符/音素序列 $S = (s_1, \dots, s_N)$，在矩阵 $L$ 上运行 Viterbi / CTC Forced Alignment，得到每个目标单元对应的帧区间 $[t_i^{\text{start}}, t_i^{\text{end}}]$。
   - **Step 4 计算单音素/单字 GOP 分值**：
     对每个对齐单元 $s_i$，计算其在对齐区间内的平均目标对数后验与最优竞争音素最大对数后验之差：
     $$\text{GOP}(s_i) = \frac{1}{|I_i|} \sum_{t \in I_i} \left( L[t, s_i] - \max_{v \neq \text{blank}} L[t, v] \right)$$
     通过经校准的 Sigmoid 映射函数将 $\text{GOP}(s_i) \in (-\infty, 0]$ 映射为 $0 \sim 100$ 分。
   - **Step 5 结合 ASR 漏读/错读检测计算三大维度**：
     - **完整度 (`CompletenessScore`)**：结合 SenseVoice 识别结果与对齐区间能量阈值，判定漏读/跳词比例，防止学生只读一个词或沉默却拿高分。
     - **准确度 (`AccuracyScore`)**：各有效词声学得分的加权均值（对重音实词加权，对漏读词记 0 分）。
     - **流利度 (`FluencyScore`)**：统计有效语速（音节/秒，K12 合理区间 2.0–4.5 音节/秒）与词间异常停顿时长（> 0.6s 扣分）。
     - **总分 (`OverallScore`)**：`0.55 * Accuracy + 0.25 * Completeness + 0.20 * Fluency`（若完全未匹配到目标词或录音能量过低，直接判为 `AudioRejected` 或低于 30 分）。
   - **Step 6 校准标定闸门**：冻结 Sigmoid 映射参数与 `85 / 60` 三色阈值前，必须用不少于 20 条真机录音（覆盖标准朗读、故意错读、漏读、静音与不同麦克风距离）实测标定，确保标准朗读与错读/漏读之间存在稳定区分度。

### 2.4 在线专业口语评测扩展（可选增强）

- 新增 `ClassroomAi.Core/Feedback/AzurePronunciationAssessmentService.cs`（REST API 无需额外重型 SDK，直接通过 `HttpClient` 发送 WAV + `Pronunciation-Assessment` Base64 JSON Header 至 Azure Speech Endpoint）。
- 新增 `Whiteboard.App/PronunciationApiSettingsStore.cs`，在「⚙ 语音与设置」抽屉中提供可选配置项（Region / Subscription Key / 启用开关）；未配置或断网时自动无缝回退到 `LocalAcousticPronunciationService`。

### 2.5 K12 卡通评分 UI 展示设计

在 [TutorWindow.xaml.cs](file:///e:/whiteboard/Whiteboard.App/TutorWindow.xaml.cs) 的 `ProcessPracticeAsync` 中升级跟读结果卡片：

- **顶部评分仪表区**：
  - 左侧圆形徽章显示总分（如 `92 分`、`🌟 发音小达人` / `👍 读得很棒` / `💪 再练一遍`）。
  - 右侧三条圆角进度条分别展示：**准确度**、**完整度**、**流利度**，并标注评测引擎来源（离线声学 / 在线评测）。
- **单词级三色标色词块**：
  - 绿色（≥ 85 分）、琥珀黄（60–84 分）、珊瑚红（< 60 分或漏读），每块下方显示单字得分。
  - **点击任意红/黄色单词**，立即调用 Kokoro 慢速（`0.78x`）范读该词，并在 Tooltip / 下方展示易错音素提示。
- **动态能量星激励**：≥ 90 分奖励 `+3 ⭐`、≥ 75 分奖励 `+2 ⭐`、≥ 60 分奖励 `+1 ⭐`；未达 75 分自动保留跟读横幅方便一键重读。

---

## 3. 模块二：常见语法错误纠正加固方案 — 单复数 / 时态 / 介词（补齐需求 3）

### 3.1 现存根因定位

1. **字符下标静默丢弃 Bug**：`LocalEnglishTutorService.GenerateGrammarJsonAsync` 要求 1.5B 模型手算 UTF-16 `startIndex` 和 `length`，小模型经常算错 1–2 位，导致 `GrammarCorrectionValidator.KeepMatchingRanges` 将本来正确的纠错整条丢弃。
2. **规则兜底覆盖面极窄**：`RuleBasedGrammarFeedbackService` 仅硬编码了 3 条固定短语，无法在模型漏检时兜住常见 K12 错误。
3. **展示不够直观**：解释语言未强制中文，缺少「单复数 / 时态 / 介词」分类标签与原句红绿对比。

### 3.2 纠错链路改造方案

#### (1) 文本定位容错器（彻底消除下标算错丢弃）
修改 [LocalEnglishTutorService.cs](file:///e:/whiteboard/ClassroomAi.Llm/LocalEnglishTutorService.cs) 中的 `ParseGrammarCorrections`：
- 当模型返回的 `startIndex` + `length` 与 `source` 原文不完全匹配时，**不再直接丢弃**，而是按 `original` 字符串在 `source` 中做**大小写不敏感 + 词边界校验的自动检索**（优先取距模型猜测 `startIndex` 最近的匹配项），回填正确的 `startIndex` 与 `length`。
- 过滤无效改写（`original` 与 `suggestion` 忽略大小写和末尾标点后相同、或过度改写整句超过原句 70% 长度）。

#### (2) Qwen 语法 Prompt 定向优化
重写 `GenerateGrammarJsonAsync` 的 System Prompt：
- 重点聚焦 K12 三大高频错误类型：**`单复数`**、**`时态`**、**`介词`**（兼顾主谓一致、冠词）。
- 要求 `category` 必须使用简体中文规范标签：`单复数` / `时态` / `介词` / `主谓一致` / `冠词` / `搭配`。
- 要求 `explanation` 必须使用**简短易懂的简体中文**（25 字以内，适合中小学生阅读）。
- 内置 3 条覆盖单复数、一般过去时、介词搭配的 Few-Shot 示例，不再强制依赖模型手算精准 `startIndex`（可置 0 由后端自动定位）。

#### (3) K12 正则与词形规则库扩容
全面升级 [RuleBasedGrammarFeedbackService.cs](file:///e:/whiteboard/ClassroomAi.Core/Feedback/RuleBasedGrammarFeedbackService.cs)，从 3 条死句扩充为覆盖 **35+ 高频错误模式** 的结构化规则引擎：

| 类别 | 覆盖规则示例（含词形表与正则） | 纠错示例 |
| :--- | :--- | :--- |
| **单复数** | ① `two/three/.../ten/many/several/these/those/some` + 常见可数单数名词（100+ K12 高频名词词表）；② `a/an` + 复数名词；③ 常见不规则复数误加 `-s`（`childs/foots/tooths/mouses/sheeps/peoples/womens/mens`）；④ `much` + 可数复数名词 | `three book` → `three books`<br>`many student` → `many students`<br>`a apples` → `an apple`<br>`two childs` → `two children` |
| **时态** | ① 含 `yesterday / last night|week|year|Sunday / ... ago` 的句子中主谓误用原形（`go/eat/see/buy/do/have/come/take/make/get/play/visit/watch`）；② `did / didn't` 后误接过去式（`did you went`, `didn't ate`）；③ `does / doesn't` 后误接三单（`doesn't likes`）；④ 三单主语 `he / she / it` 后动词未加 `-s/-es`（`he go`, `she like`, `it have`）；⑤ `am/is/are` + 动词原形（`I am play` → `I am playing`） | `I go to school yesterday` → `I went to school yesterday`<br>`Did you went there?` → `Did you go there?`<br>`He like apples` → `He likes apples` |
| **介词** | ① 星期/具体日期误用 `in/at`（`in Monday`, `at Friday` → `on ...`）；② 年份/月份/季节/早中晚误用 `on/at`（`on summer`, `on 2025`, `at the morning` → `in ...`）；③ 具体钟点误用 `in/on`（`in 7 o'clock` → `at 7 o'clock`）；④ 高频固定搭配误用或漏介词（`good in` → `good at`, `listen music` → `listen to music`, `go to home/here/there` → `go home`, `interested on` → `interested in`, `arrive to` → `arrive at`, `look the blackboard` → `look at the blackboard`, `wait you` → `wait for you`） | `good in English` → `good at English`<br>`in Monday` → `on Monday`<br>`listen music` → `listen to music`<br>`go to home` → `go home` |

#### (4) 规则 + LLM 混合融合策略
在 `LocalEnglishTutorService.ReviewAsync` 中改为**始终运行规则引擎 + Qwen LLM，并按字符区间合并去重**（而非仅在 LLM 返回空时才跑规则）：
- 两者命中同一重叠区间时，优先采用 LLM 解释（更贴合上下文）或合并中文规则说明；
- LLM 漏检的明显单复数/时态/介词错误由规则引擎 100% 兜底捕获。

#### (5) UI 卡片可视化升级
在 [TutorWindow.xaml.cs](file:///e:/whiteboard/Whiteboard.App/TutorWindow.xaml.cs) 的 `ReviewGrammarAsync` 中升级「✨ 魔法润色」卡片：
- 顶部展示**彩色分类徽章**（如蓝色 `单复数`、紫色 `时态`、橙色 `介词`）。
- 展示**原句内联对比**：错误片段以红色删除线标出，紧跟绿色加粗建议词。
- 下方逐条展示简体中文讲解 + `🔊 听地道说法` + `🎯 跟读地道版`。

---

## 4. 模块三：一键实时中英互译升级方案（补齐需求 4）

### 4.1 独立「中英互译」窗口语音实时化

升级 [TranslationWindow.xaml](file:///e:/whiteboard/Whiteboard.App/TranslationWindow.xaml) 与 [TranslationWindow.xaml.cs](file:///e:/whiteboard/Whiteboard.App/TranslationWindow.xaml.cs)，注入复用的 `ISpeechRecognitionService`（SenseVoiceSmall）、`ILocalSpeechSynthesisService`（双引擎 Kokoro）、`IAudioPlaybackService`、`Func<int, IAudioCaptureService>` 以及「插入白板」回调 `Action<string, string>`：

1. **一键语音实时互译**：
   - 在顶部方向栏新增快捷按钮：**`自动识别` / `中 → 英` / `英 → 中`** 分段切换 + **`⇄ 一键互换`** 按钮（点击后互换方向，并将当前译文快速置为原文反向校对）。
   - 在底部操作栏左侧新增 **`🎤 点击说话实时翻译`** 按钮（支持点击开始/结束与按住说话）：
     - 说话过程中每 **1.2 秒** 通过 SenseVoice 快照识别当前语音；
     - 识别文本变化时通过 **Latest-Wins（取消前序未完成请求）防抖通道** 触发轻量预览翻译（避免在线 API 限流与本地 Qwen 队列积压：离线预览优先走低延迟 Marian，松手定稿后再用高精度在线 API / 本地 Qwen 产出最终译文），在下方译文区实时刷新；
     - 松手/停止后输出最终定稿译文，若开启「译后自动朗读」开关，自动调用 Kokoro 朗读目标语种（英文走 Kokoro v1.0，中文走 Kokoro v1.1-zh）。
2. **译文一键朗读与上板**：
   - 译文区右上角新增 **`🔊 朗读译文`** 按钮（支持英文/中文双语自动路由朗读）。
   - 底部新增 **`📌 插入白板`** 按钮，一键将「原文 + 译文」作为美观双语文本框插入当前白板页，授课不中断。

### 4.2 主白板选中文本一键中英互译

修改 `MainWindow.Text.cs` 与 `MainWindow.Translation.cs`：
- 当教师在白板选中任意文本对象（`BoardElement` 含文本）时，在选中悬浮工具条或右键菜单提供 **`🌐 一键中英互译`**。
- 点击后自动识别语种并翻译，弹出轻量双语浮卡（支持「🔊 朗读」「📋 复制」「➕ 译文追加到下方」），实现真正的“一键中英互译”。

---

## 5. 模块四：教学软件入口与师生对话转写留存（完善需求 1）

1. **演示入口便捷化**：
   - 保持授课模式「更多工具」中的「AI 英语外教」与「中英互译」入口，同时在授课底部快捷栏或备课工具栏提供可配置的快捷入口（或在备课模式允许打开外教与翻译窗口预览，方便教师课前备课与演示测试）。
2. **师生对话转写文本留存与上板**：
   - 在 `TutorWindow` 顶部栏或设置抽屉新增 **`📄 导出对话记录`**（导出带时间戳、角色标注、英文原文、中文译文、语法纠错与发音得分的 `.md` / `.txt` 文件）和 **`📌 汇总到白板`**（一键把本轮师生与外教的重点英语对话卡片插入当前课件页）。

---

## 6. 分阶段实施步骤（WBS 执行计划）

### 阶段 1：语法纠错加固与在线 API 全链路接入 — ✅ 已完成（`commit 04b8b7b`）
- [x] 修改 `ClassroomAi.Core/Feedback/RuleBasedGrammarFeedbackService.cs`：实现覆盖单复数、时态（按分句隔离防串句）、介词、冠词 35+ K12 高频错误的正则与词形规则库。
- [x] 修改 `ClassroomAi.Core/Feedback/GrammarFeedbackContracts.cs` 与 `ClassroomAi.Llm/LocalEnglishTutorService.cs`：新增 `LocateAndNormalize` / `Merge` 自动定位与融合、升级中文讲解 Prompt。
- [x] 新增 `OpenAiCompatibleGrammarFeedbackService` / `FallbackGrammarFeedbackService` 与 `OpenAiCompatibleConversationService`（SSE 流式）/ `FallbackConversationService`，实现在线 API 优先、断网无缝回退本地 Qwen + 规则库。
- [x] 修改 `Whiteboard.App/TutorWindow.xaml.cs`：升级「✨ 魔法润色」卡片 UI，增加 `[单复数]/[时态]/[介词]` 彩色分类徽章与原句红绿对比高亮。
- [x] 在 `ClassroomAi.Tests/Program.cs` 中补充单复数、时态、介词、自动定位与在线回退自动化单元测试并通过全部测试套件。

### 阶段 2：发音准确性打分引擎（本地离线声学打分 + 可选在线 API）— ✅ 已完成
- [x] 扩展 `ClassroomAi.Core/Feedback/PronunciationContracts.cs`：增加 `PronunciationScoreSummary`、`WordPronunciationScore`、`PhonemePronunciationScore`、`PhonemeArticulationTips` 与 `FallbackPronunciationAssessmentService`。
- [x] 编写下载脚本 `scripts/Get-PronunciationScorerModel.ps1`（UTF-8 BOM），拉取并校验 `wav2vec2-lv-60-espeak-cv-ft` INT8 ONNX 声学模型及 `manifest.json`。
- [x] 在 `ClassroomAi.Onnx` 中实现 `LocalAcousticPronunciationService`、`EnglishPronunciationG2p` 与 `CtcGopScorer`：声学 ONNX 推理 → CTC Forced Alignment → GOP 音素/词级打分 → 准确度/完整度/流利度/总分计算。
- [x] 在 `ClassroomAi.Core` 中实现可选 `AzurePronunciationAssessmentService`，并在 `Whiteboard.App` 设置抽屉增加可选配置入口（`PronunciationApiSettingsStore` DPAPI 加密持久化）。
- [x] 修改 `Whiteboard.App/MainWindow.Tutor.cs`：将 `UnavailablePronunciationAssessmentService` 替换为 `FallbackPronunciationAssessmentService`（在线优先、离线兜底）。
- [x] 新增 `Whiteboard.App/TutorWindow.Practice.cs` 并更新 `TutorWindow.xaml` / `.xaml.cs`：升级跟读结果卡片为总分徽章 + 三维进度条 + 红黄绿单词得分块 + 点击 0.78x 慢速示范读与音素发音提示 + 动态能量星奖励。
- [x] 补充合成测试 logits、Azure JSON 解析、回退容错及本机真实 ONNX 语音的自动化评分测试（区分标准读音、错读、漏读、静音四类输入）。

### 阶段 3：一键实时中英互译（语音实时翻译 + 白板联动）— ✅ 已完成
- [x] 修改 `Whiteboard.App/MainWindow.Translation.cs` 并新增 `TranslationWindowServices.cs`：向 `TranslationWindow` 注入共享的 ASR（SenseVoice/Vosk）、双引擎 TTS（Kokoro/SystemSpeech）、音频播放、录音采集、低延迟 Marian 预览服务及「插入白板」双语富文本卡片回调。
- [x] 修改 `Whiteboard.App/TranslationWindow.xaml`、`.xaml.cs` 并新增 `TranslationWindow.Voice.cs`：新增「🎤 说话实时翻译」（录音中每 1.2s 快照识别 + Latest-Wins 离线快速预览 + 停止定稿高精度翻译）、「自动识别 / 中→英 / 英→中」分段切换、「⇄ 互换方向」、「🔊 朗读译文」、「📌 插入白板」与「译后自动朗读」开关。
- [x] 在 `MainWindow.xaml` / `MainWindow.xaml.cs` / `MainWindow.Translation.cs` 为选中文本对象右键菜单及属性栏新增「🌐 一键中英互译」与双语浮卡（支持朗读、复制及可撤销的「➕ 译文追加到下方」）。

### 阶段 4：转写导出/导入、白板汇总、双模式入口与全量编译验收 — ✅ 已完成
- [x] 对标科大讯飞智慧黑板/畅言智慧课堂，新增 `TutorTranscriptDocument.cs` 与 `TutorWindow.Transcript.cs`：支持导出标准 Word（`.docx`，默认首选，含学情概览表、角色着色对话、语法/发音汇总及内嵌无损 JSON 归档）、纯文本（`.txt`）、结构化归档（`.json`）与 Markdown（`.md`）。
- [x] 实现「📂 导入记录或英语教案素材（`.docx` / `.txt` / `.json` / `.md`）」：支持无损恢复导出存档，也支持导入外部 Word/TXT 英语教案自动结构化为可点读、可跟读打分的互动卡片。
- [x] 在 `TutorWindow` 与 `MainWindow.Tutor.cs` 实现「📌 汇总重点对话到白板页」（带撤销富文本学情卡片），并在备课模式「学科工具」开放 `AI 英语外教` 与 `中英实时互译` 快捷入口。
- [x] 执行 `Debug` + `Release` 全量编译（0 警告 0 错误），通过 `ClassroomAi.Tests`、`SolidGeometry.Core.Tests`、`Whiteboard.Core.Tests`、`Whiteboard.App.Tests` 全部自动化测试。

---

## 7. 完整演示与验收标准

| 验收环节 | 操作步骤 | 通过标准 |
| :--- | :--- | :--- |
| **环节 1：入口与英语对话转写** | 启动白板进入授课模式 →「更多工具」打开「AI 英语外教」→ 分别用「学生对话」与「教师记录」开口说英语 | 虚拟人卡通界面正常弹出；师生语音实时预览并准确转写为英语文本气泡；外教流式英文回复、口型同步、24kHz 自然朗读；支持录音中取消、回复中撤回重说、对话导出 |
| **环节 2：发音准确性打分** | 点击外教气泡的「🎯 跟读」→ 用麦克风朗读目标句（分别测标准朗读与故意读错/漏读 1 个词） | 展示 0–100 总分与准确度/完整度/流利度分项分；标准朗读得分显著高于错读/漏读；红黄绿单词分色准确；点击红/黄词可慢速范读 |
| **环节 3：语法纠错（三类专项）** | 依次说出/输入：<br>① `I have three book.`（单复数）<br>② `I go to the park yesterday.`（时态）<br>③ `She is good in English and listen music.`（介词） | 每句均在学生气泡下方弹出「✨ 魔法润色」，准确标注 `[单复数]`、`[时态]`、`[介词]` 徽章、红绿对照与中文解析，并可一键朗读和跟读地道版 |
| **环节 4：一键实时中英互译** | 打开「中英互译」窗口：① 按住说话说中文“请翻到课本第十二页”；② 按住说话说英文“What is your favorite subject?”；③ 键盘输入并点击「⇄ 互换」「🔊 朗读」「📌 插入白板」 | 边说边实时显示原文与对应目标语种译文，无需手动切换方向；译文准确流畅、可一键朗读并插入当前白板页 |

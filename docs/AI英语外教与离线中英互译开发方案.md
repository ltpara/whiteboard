# AI 英语外教与离线中英互译开发方案

2026-12-15 · 设计稿，供开发、测试和发布使用。已完成双向文本翻译的独立 CPU 试验，白板集成、语音链路和教室设备验收待开发。

**首个可交付功能是白板内的离线中英互译。** 教师在断网状态下打开任意课件，进入“授课 → 更多工具 → 中英互译”，输入中文或英文即可得到双语对照。随后接入本地语音识别，支持师生轮流说话、按句显示译文。虚拟外教沿用同一套字幕和翻译服务。

翻译模型随 Windows x64 软件分发，首次使用也能断网运行，翻译按本机算力执行，按次接口费为零。初版的翻译路径仅访问本地文件，模型损坏时提示修复。整套外教的硬件要求与授权成本还取决于对话、语音和发音评测的选型。

## 1. 交付顺序与原始需求

| 阶段 | 教师能完成的操作 | 交付依据 |
| --- | --- | --- |
| A　离线文字互译 | 在白板中输入或粘贴句子，自动判断方向，查看、修订、重新翻译 | 断网首次启动，两个方向均有真实译文。完成需求④的文字部分 |
| B　离线语音互译 | 开启“中英互译”，教师和学生依次说话，查看按角色排列的原文及译文 | 录音经本地识别后按句翻译。完成需求④的语音部分及需求①的真人转写部分 |
| C　虚拟外教对话 | 从白板打开虚拟教师，进行连续英语问答，随时切换双语字幕 | 虚拟人能听取问题、根据上文回答、发声和同步口型。完成需求① |
| D　发音和语法反馈 | 在一条学生发言下查看发音分、问题单词、语法修订与解释 | 用真实录音评分，保留英语原句，分别验证单复数、时态、介词。完成需求②③ |

“实时”按两个时间点验收。说话期间尽快更新原文，停顿形成完整短句或松开说话键后产出稳定译文。连续长句按语义停顿分段。若验收要求说话途中持续更新译文，需另测临时译文的延迟和反复改写次数，单句耗时只能衡量翻译环节。

## 2. 课堂操作与界面行为

### 2.1 先做可独立使用的翻译窗口

1. 在授课“更多工具”添加“中英互译”。入口适用于所有页面，包括没有英语词卡的页面。打开后收起弹窗，结束当前画布手势，保留页码、动画进度和课堂批注。
2. 窗口顶部提供“自动识别 / 中译英 / 英译中”。中间按上方原文、下方译文排版，字号适配投影和触控。底部提供“翻译、清空、关闭”。模型准备期间允许输入，显示“正在准备离线翻译”。
3. 中文输入法候选词上屏后再计时。最后一次编辑后 400 毫秒自动提交，点击“翻译”或按 `Ctrl+Enter` 立即提交。换行保留为分段边界。清空同时取消本轮任务、清除译文。
4. 自动模式先用明确的语音语种或外教回复语言，再判断文字。纯汉字及中文标点走中译英，纯英文走英译中。忽略数字、标点和表情对方向的干扰。混合句按主要语言处理，难以判断时保留原句，请教师选方向。纯数字等原样显示。
5. 允许教师修改识别稿后重译。会话保留原始转写和修改稿，显示“已编辑”。手动翻译方向优先于自动判断。切换方向重新翻译当前原文，避免把上一条译文当作本次输入。
6. 首版沿用英语练习的从属窗口模式。按 `Esc` 关闭工具并返回原页，输入框和录音控件的按键由工具处理。关闭工具、结束授课或切换课件时取消任务并释放会话资源。

### 2.2 增加师生语音和外教对话

| 操作 | 窗口反馈与数据处理 |
| --- | --- |
| 点一次“中英互译” | 在对话中展开当前句和后续发言的译文，原文始终可见。再次点击收起译文并取消尚未开始的翻译，保留问答进度 |
| 教师或学生按住说话 | 选中“教师”或“学生”后开始录音，显示角色、录音状态、音量和已识别内容。初版以按钮确定角色，支持单麦克风轮流发言 |
| 松开或检测到句末 | 固定该句原文，自动提交翻译。短暂停顿先等待语音识别器完成断句。触控丢失捕获、切换窗口时停止采集并提示重试 |
| 虚拟教师回复 | 直接显示对话模型生成的英文，按同一文本合成语音并翻译。播放时暂停麦克风采集，避免把外教声音识别成学生发言 |
| 翻译失败或关闭翻译 | 原文、对话和评分独立可用。提供该句的重试按钮，禁止重复新增对话行 |
| 重新开始 | 停止录音和播放，取消后台任务，清除本次对话、分数、订正和内存缓存，回到等待输入状态 |

## 3. 已实测的离线模型

### 3.1 选型与分发体积

采用 OPUS-MT / Marian 两个单向模型，试验使用 Xenova 转换的量化 ONNX 文件，推理后端为 ONNX Runtime CPU。每个方向各有一份编码器、合并解码器、分词器及两份配置。两套资源共 **238,990,861 字节，约 239 MB 或 228 MiB**。程序、原生运行库、许可证、语音识别模型及其他外教资源另计。安装包压缩体积以实际构建为准。

| 方向 | 原始模型与模型卡许可 | 试验所用的 ONNX 转换包 |
| --- | --- | --- |
| 英译简体中文 | [Helsinki-NLP/opus-mt-en-zh](https://modelscope.cn/models/Helsinki-NLP/opus-mt-en-zh) · Apache-2.0 | [Xenova/opus-mt-en-zh](https://modelscope.cn/models/Xenova/opus-mt-en-zh) |
| 中文译英文 | [Helsinki-NLP/opus-mt-zh-en](https://modelscope.cn/models/Helsinki-NLP/opus-mt-zh-en) · CC BY 4.0 | [Xenova/opus-mt-zh-en](https://modelscope.cn/models/Xenova/opus-mt-zh-en) |

### 3.2 CPU 试验与预算

使用 Windows x64、Intel Core i5-12600H、约 16 GiB 内存。独立 Python 3.14.4 进程，ONNX Runtime 1.32.0、NumPy 2.5.5、tokenizers 0.22.2。每方向预热 1 句，另用 12 句测 3 轮，共 36 次。计时含分词、编码、逐词解码和拼接。两个方向先后加载，测完英译中后保留该模型，再测中译英。

| 运行设置 | 英译中加载 / 中译英加载 | 英译中中位数 / P95 | 中译英中位数 / P95 | 双向加载后进程工作集 / 峰值 |
| --- | --- | --- | --- | --- |
| 使用默认内存池 | 1.37 / 1.63 秒 | 307 / 490 毫秒 | 360 / 499 毫秒 | 1,128 / 1,128 MiB |
| 关闭 CPU 内存池与内存模式优化 | 1.24 / 1.54 秒 | 516 / 844 毫秒 | 544 / 891 毫秒 | 598 / 725 MiB |

两组均用 4 个算子内线程、1 个算子间线程，关闭算子内线程自旋。P95 表示约 95% 的样本耗时在该值以内。表中工作集为整个试验进程的读数。白板增量内存需在同一课件、同一操作下对比启用前后。首次校验文件、麦克风采集、语音识别、输入防抖和屏幕绘制另行计时。

**建议先用低内存设置做 WPF 原型**，当前方向按需加载。等真实设备测过再决定是否常驻两个方向。如果每句切换方向都要重新加载，优先保留双向会话并在关闭窗口后释放。启动白板首页时延迟创建翻译服务。

### 3.3 质量样本与修复顺序

| 实际输入 | 试验输出 | 教学判断 |
| --- | --- | --- |
| Please turn to page twelve. | 请翻到第12页 | 页码与动作正确 |
| 我最喜欢的科目是英语。 | My favorite subject is English. | 符合课堂语境 |
| There are thirteen students in the classroom, not thirty. | 教室里有13名学生,不是30名学生。 | 两个数字与否定关系正确 |
| What is your favorite subject? | 你最喜欢的话题是什么? | 课堂常指“你最喜欢的科目是什么？” |
| Do not open your books yet. | 还没打开你的书呢 | 禁止指令丢失。期望“先别打开课本。” |
| 请两人一组，轮流提问。 | Two people are invited to take turns and ask questions. | 分组要求丢失。期望“Work in pairs and take turns asking questions.” |
| I have two apple. | 我有两个苹果。 | 译文已掩盖复数错误，纠错模块应读取学生原始英语 |

先确认分词和推理与参考实现一致，再处理质量问题。给高频课堂指令建立教师审核的双向短语表，按语言方向和完整句子匹配，可容忍首尾空格、英文大小写和句末标点差异。保留否定词、数字和时态。避免在所有句子中机械替换 `subject`。记录短语表命中率，另用未命中的新句检验模型本身。

数字、时间或否定关系出现明显冲突时，保留原文并提示“请核对译文”。对英文数字词和中文数字做语义归一后再比较。翻译链路不改写识别原文。若新句中仍频繁出错，在同一盲测集上对比小规模束搜索或其他可离线分发的模型，再决定发布版本。

## 4. 白板工程接入

### 4.1 现有代码和建议改动

| 位置 | 开发工作 |
| --- | --- |
| [MainWindow.xaml](../Whiteboard.App/MainWindow.xaml) | 在 `TeachingToolsPopup` 的三列工具区添加入口。新增一行后检查低分辨率、高 DPI 和思维导图工具同时显示时的可见范围 |
| [MainWindow.TeachingTools.cs](../Whiteboard.App/MainWindow.TeachingTools.cs) | 沿用 `CanUseTeachingTools`、`FinishCanvasInteraction()` 和弹窗收起逻辑。将释放动作接到工具关闭及 `ResetTeachingTools()` |
| [MainWindow.EnglishPractice.cs](../Whiteboard.App/MainWindow.EnglishPractice.cs) | 参考 `RunEnglishPractice_Click` 的 `Owner` 与 `ShowDialog()` 处理。翻译入口只要求存在授课会话 |
| [EnglishWordPracticeWindow.xaml.cs](../Whiteboard.App/EnglishWordPracticeWindow.xaml.cs) | 参考本机 `System.Speech` 语音选择、停止与释放逻辑。现有听写计分只判断拼写 |
| [Whiteboard.App.csproj](../Whiteboard.App/Whiteboard.App.csproj) | 在 `net48`、Release x64 下验证 `Microsoft.ML.OnnxRuntime`、分词器和 Windows 原生依赖，固定通过测试的包版本 |
| [Whiteboard.App.Tests/Program.cs](../Whiteboard.App.Tests/Program.cs) | 参照 `--english-only` 增加翻译专项入口。默认回归覆盖方向、取消和 UI 状态，带模型的打包验证另跑真实推理 |

建议把窗口放在 `Whiteboard.App/TranslationWindow.xaml` 及其代码后置文件，推理与调度放在 `Whiteboard.App/Translation/`。会话期数据由窗口持有，`.wboard`、撤销栈、自动恢复、课堂另存和缩略图均沿用现有数据结构。阶段 C 在“更多工具”增加“AI 英语外教”入口，在外教窗口复用双语字幕控件和会话逻辑。

### 4.2 任务与结果如何对应

```text
键盘输入 ──┐
语音定稿 ──┼─→ 原文和角色 → 确定方向 → 课堂短语表 → 未命中时运行本地翻译 → 同一行显示译文
外教回复 ──┘        │
                    ├─→ 学生英语原句 → 对话与语法分析
                    └─→ 关联的学生原始录音 → 发音评测
```

| 建议组件 | 输入、输出与生命周期 |
| --- | --- |
| `TranslationWindow` | 处理输入、方向选择、角色及显示。通过 WPF `Dispatcher` 更新界面。界面线程只负责轻量操作 |
| `TranslationSession` | 为窗口生成 `SessionId`，给每句分配 `TurnId`，每次修改递增 `Revision`。调度后台任务，处理取消和结果归属 |
| `OfflineTranslator` | 接收原文副本、明确的语言方向和 `CancellationToken`，返回译文、来源、耗时或错误。先查询短语表，再调用模型 |
| `MarianModel` | 每个方向一组分词器、编码器和解码器。复用推理会话，每条输入单独初始化解码缓存，任务结束后释放张量 |

建议调用边界为 `Task<TranslationResult> TranslateAsync(string text, TranslationDirection direction, CancellationToken cancellationToken)`。`TranslationSession` 保存此次调用的会话、句子、版本和方向，回写前同时核对四项。临时输入只保留最新一次，已经确认的多条发言按顺序排队。新发言不能挤掉上一条已经定稿的字幕。

首版串行运行推理，避免多句同时抢占 CPU。加载、编码和每次解码前检查取消。关闭时先标记会话失效，停止收新任务，等待正在使用的本地调用退出，再释放推理会话。失败重试只更新对应行。窗口连续打开或快速切换方向时，先前会话的迟到结果直接丢弃。

### 4.3 C# 推理移植要点

1. **分词。** 两套 `tokenizer.json` 都采用 Unigram。试验中 `normalizer.precompiled_charsmap` 为 `null`，直接加载会失败。试验仅在内存中替换为 NFKC 规范化，原始文件哈希保持可核验。C# 端需选用支持该词表与 Metaspace 的实现，并对照原始 Marian 的 `source.spm` 和词表验证全角符号、引号、缩写、未知字符及中英混排。若使用原始 SentencePiece，按词片映射至模型词表 ID。
2. **输入。** 只规范化送给模型的副本。英译中在分词结果前加入目标标记 `>>cmn_Hans<<` 的 ID，中文译英文直接使用分词结果。末尾仅保留一个 `</s>`。输入 `input_ids` 与 `attention_mask` 均为 `Int64[1,序列长度]`。按标点和停顿拆句，达到模型位置上限前继续切分超长段，保留顺序和换行。
3. **编码。** 每段只运行一次 `encoder_model_quantized.onnx`。保存 `encoder_hidden_states` 及原始掩码，供后续每一步复用。启动时检查实际图中的输入名、类型和形状，防止更换模型后静默错配。
4. **解码。** `decoder_model_merged_quantized.onnx` 的首步使用 `decoder_start_token_id = 65000`、`use_cache_branch = false` 和空键值缓存。当前模型有 6 层、8 个注意力头，单个空缓存形状为 `[1,8,0,64]`，类型为 `float32`。后续传入上一步生成的 ID 和 `true`，复用首步的编码器缓存，逐步更新解码器缓存。按名称把 `present.*` 对应到 `past_key_values.*`。
5. **结束。** 试验使用贪心解码，屏蔽填充 ID `65000`，遇 `eos_token_id = 0` 结束。试验步数上限为 `min(64, 输入标记数 × 3 + 10)`。正式版达到上限仍未结束时先尝试按更短分句重译，仍失败则显示原文并提示拆句，避免把截断结果当成完整译文。
6. **还原。** 移除控制标记，按分词规则还原空格与标点，保留数字、人名及句子边界。分词器、规范化方式和解码配置均随模型版本记录。更改其中任何一项都需重跑质量与性能测试。

以下序列来自本次 NFKC 试验，用于快速定位移植问题。改用原始分词流程时，应同时保留旧结果和新参考结果，逐句解释差异。

| 输入 | 含目标标记和结束符的编码器输入 ID |
| --- | --- |
| `Please turn to page twelve.` | `[5, 1878, 3173, 9, 7747, 25182, 6, 0]` |
| `请翻到第十二页。` | `[1307, 10902, 268, 37840, 2806, 9, 0]` |

## 5. 语音、虚拟人和反馈的后续接口

| 能力 | 接入方案 | 单独验证项 |
| --- | --- | --- |
| 麦克风与离线识别 | Windows 音频采集，统一为 16 kHz、单声道、16 位 PCM。首个候选为 [SenseVoiceSmall](https://modelscope.cn/models/iic/SenseVoiceSmall)，先按住说话、松开定稿，再验证分段预览 | 中文和英文切换、儿童口音、教室远场噪声、静音、拔麦、延迟。核对模型和 Windows 推理实现的分发许可 |
| 对话与形象 | 本地对话模型接收最近几轮已确认原文和课堂主题。先用简短问答验证上下文，再接原创 2D 形象的待机、倾听、思考、说话状态 | 同一主题连续三轮，第三轮能引用上文。单独测算模型体积、响应时间和与翻译同时运行时的内存 |
| 语音合成 | 优先复用 Windows 已安装的英语语音。按实际播放进度驱动嘴型，结束或取消立即复位。缺少语音包时保留英文字幕并提示安装 | 语音与文字一致，外教声音不会产生新的学生转写。无英语语音的设备单列待补条件 |
| 发音评测 | 保存本轮短时音频缓冲，按 `TurnId` 交给支持本地处理的专业评测引擎。自由说与指定文本跟读分开测，记录整体和单词发音准确度、评分范围及引擎版本 | 先验证自由说支持、授权及实际评分。无声、多人重叠或音质太差时提示重录。识别置信度和听写正确率均不能作为发音分 |
| 语法纠错 | 输入学生未经纠正的英文转写及上下文，输出错误类别、原文区间、建议句和中文解释。区间按 C# UTF-16 索引核对，原文不匹配时取消高亮 | 分别测 `two apple → two apples`、`I go there yesterday → I went there yesterday`、`good in English → good at English`，同时加入正确句防止误改 |

识别器对 `I have two apple.` 的自动修正会直接影响纠错。对同一组保留错误的录音，分别记录“实际说法、识别稿、纠错结果”。若错误在识别阶段消失，优先调节识别器的文本规整策略，并允许教师修订转写。录音仅保留在内存中，识别与评测都完成或取消后即释放。识别稿、译文和纠正句在会话结束后清除。诊断日志只记录版本、方向、耗时、长度和错误类别。

## 6. 离线资源与打包

### 6.1 资源准备和版本控制

开发机或构建机一次性取得附录指定的文件，校验后存入本机资源缓存。建议利用已忽略的 `.build/` 存放大文件，把清单、获取脚本、课堂短语表及许可说明纳入版本控制。安装包和便携包直接携带已验证的资源。教室电脑从应用目录读取，支持离线首次启动和只读安装目录。

建议 Release 输出采用下列结构，两个方向保留各自的词表、配置及 `onnx/` 子目录。

```text
Whiteboard.App.exe
Models/Translation/
  manifest.json
  classroom-phrases.json
  licenses/
  en-zh/
    config.json
    generation_config.json
    tokenizer.json
    onnx/encoder_model_quantized.onnx
    onnx/decoder_model_merged_quantized.onnx
  zh-en/                     同样的五个文件，取自中译英仓库
```

清单记录版本、方向、来源仓库、固定提交、相对路径、字节数、SHA-256、分词方式、推理库版本和授权文件。先把整套资源放入临时目录，逐个核验成功后再发布同一版本。升级失败时保留上一套完整资源，避免混用两个版本的词表和权重。离线修复通过重新安装对应版本完成。

### 6.2 与现有发布链路衔接

- 将资源复制到 `Whiteboard.App/bin/Release/net48/Models/Translation/`。确认托管程序集、x64 原生 DLL 和运行库在无开发环境的 Windows 上可加载。试验使用的 Python 仅用于建立参考结果，交付目标为 C# 调用本地推理库。
- 便携包和 Inno Setup 当前均递归收集 Release 目录并排除 `.pdb`、`.xml`。清单使用 JSON，许可采用 TXT 或 Markdown。打包前检查完整清单，压缩和安装后再次检查两个方向的文件及实际加载结果。[便携包脚本](../scripts/Build-PortableRelease.ps1) · [安装包脚本](../scripts/Build-Installer.ps1) · [安装配置](../installer/Whiteboard.iss) · [安装验证](../scripts/Test-Installer.ps1)
- 记录 Helsinki-NLP、转换者、来源链接、权重版本、许可证和具体改动。随包保留 Apache-2.0 许可及适用的 NOTICE，按 CC BY 4.0 提供署名、许可链接及变更说明。另核对转换包、运行库和分词器的许可。按现有格式补入[素材来源](素材来源.md)。[Apache-2.0](https://www.apache.org/licenses/LICENSE-2.0) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)
- 仅在打开翻译功能时检查所需资源。某个方向缺件或校验失败时，提示具体方向及修复办法，可用方向继续工作。缺失公共运行库时显示“离线翻译组件无法加载”，保留原文和返回授课操作。发布包含翻译功能的成品前，对缺件或校验失败的包停止出包。

## 7. 测试与验收

### 7.1 建议目标

以下为首轮工程目标，须在目标教学一体机上记录实测值。课堂质量样本应由英语教师复核，单独列出模型直译和启用短语表后的结果。

| 项目 | 方法与建议通过条件 |
| --- | --- |
| 离线运行 | 干净的 Windows 10/11 x64 电脑断网安装，首次打开即双向翻译。便携包再测一次，检查运行过程中无网络请求 |
| 文本时延 | 每方向至少 100 条课堂短句，记录硬件、线程数、模型版本和内存配置。单方向首次就绪目标 ≤ 3 秒，预热后从提交至显示稳定译文的 P95 ≤ 1 秒。另报输入防抖耗时 |
| 语音时延 | 阶段 B 从说完或松键至稳定译文 P95 目标 ≤ 2 秒。分别记录断句、识别、排队、翻译、绘制。测试连续讲话和中英文轮换 |
| 课堂语义 | 每方向至少 100 条，覆盖问候、指令、数字时间、否定、语法错句、专名及混合输入。至少一半用未收入短语表的句子。建议语义可用率 ≥ 95%，指定关键指令集的动作、否定和数字全部正确 |
| 质量评判 | 保留原意、角色、关键事实及指令语气即可通过，允许同义表达。按“通过句数 ÷ 总句数”计算，空译和超时计失败。单列关键误译和修复记录 |
| 稳定性 | 连续授课 45 分钟，反复打开关闭 20 次，记录进程工作集、峰值、句柄、CPU。窗口关闭后占用趋于稳定，无持续增长、跨班字幕或残留录音 |
| 界面与数据 | 低分辨率、投影、高 DPI、中文输入法和触屏下可操作。翻译前后页码、动画步骤、撤销历史和课件修改状态一致。保存后重开无临时对话内容 |

### 7.2 必测故障与回归

- [ ] **快速编辑**　输入 A 后立即改成 B，切换方向、清空或关闭。A 的迟到结果不能覆盖 B，也不能写入重开的窗口。
- [ ] **多条发言**　连续提交教师、学生、外教三句，模拟乱序返回和中间一条失败。每条译文、分数和订正跟随正确的原文，重试不重复添加。
- [ ] **文本边界**　测试空白、纯数字、姓名、缩写、多段换行、长句、全角字符和混合输入。模型超长时按段处理，显示内容完整。
- [ ] **离线故障**　分别模拟单方向缺文件、词表错版、运行库缺失、磁盘空间不足、升级中断和只读安装目录。白板仍能打开课件并正常授课。
- [ ] **声音故障**　测试无麦克风、拒绝权限、录制中拔出设备、外放回声、学生抢话和无英语语音包。停止采集后可立即恢复文字互动。
- [ ] **原有功能**　回归词卡、听写、课堂批注、翻页、关闭授课、另存课堂记录与旧课件打开。

仓库现有构建和回归命令如下。开发时在应用测试程序中新增 `--translation-only` 后，再将该专项加入含模型的发布验证。

```powershell
dotnet build .\Whiteboard.sln --configuration Release
dotnet run --project .\Whiteboard.Core.Tests\Whiteboard.Core.Tests.csproj --configuration Release --no-build
dotnet run --project .\Whiteboard.App.Tests\Whiteboard.App.Tests.csproj --configuration Release --no-build
dotnet run --project .\Whiteboard.App.Tests\Whiteboard.App.Tests.csproj --configuration Release --no-build -- --english-only
```

### 7.3 完整课堂演示脚本

1. 断网启动白板，打开普通课件并进入授课。从“更多工具”打开“中英互译”，先用 `Please turn to page twelve.` 和“我有两个苹果。”验证双向文字翻译。
2. 开启语音互译，教师说“请两人一组，轮流提问。”，学生用英语提问 `What did you do yesterday?`。观察角色、原文、译文及出现时间。
3. 打开“AI 英语外教”。学生先说 `I visited the zoo yesterday.`，再问 `Can you guess what I saw there?`，根据回答继续第三轮。检查上下文、英文字幕、口型和播放期间的麦克风状态。
4. 学生实际说出含单复数、时态和介词错误的三句话。逐条核对转写、发音评分、问题单词和中文解释，再跟读订正句，显示第二次的真实评测结果。
5. 收起和展开双语字幕，结束对话，返回原页继续授课。重新开课检查上一班的记录已释放。阶段 A 可独立验收第 1 步，阶段 B 增加第 2 步，完整演示需四阶段全部通过。

## 8. 开发任务清单

| 顺序 | 任务 | 完成标志 |
| --- | --- | --- |
| A1 | 固定模型版本，建立资源清单和离线缓存，归档许可 | 10 个文件逐一通过校验，干净构建机能复现资源目录 |
| A2 | 在 `net48` x64 上验证分词器、ONNX 推理和本地依赖 | 两组输入 ID 可复核，24 条原型样本逐句记录差异，两方向能取消与重试 |
| A3 | 加入授课入口、双语窗口、自动方向和异步调度 | 无英语词卡的课件也能打开，快速修改、关闭与回到授课通过 |
| A4 | 建立课堂短语表、盲测集和质量记录 | 修复已知课堂误译，报告短语表命中率和未命中句质量 |
| A5 | 完成真实模型测试、离线打包与设备回归 | 便携包和安装包均能断网首次双向翻译，登记时延、内存和体积 |
| B1–B2 | 接入本地录音、语音识别、角色与连续分句 | 通过真人师生轮流说话及双向语音时延测试 |
| C1–C2 | 评估本地对话模型，接入虚拟教师、合成与口型 | 在教室设备上连续多轮英文互动，字幕与声音同步 |
| D1–D2 | 验证自由说评测引擎，接入原句纠错和反馈 | 真实语音产生评分，三类错误及正确对照句均经过人工复核 |

优先完成 A1 和 A2。最早需要解决的技术问题是分词等价性、Windows x64 原生依赖和课堂关键指令的准确性。将每阶段结果写入[开发进度](开发进度.md)与[验收记录](验收记录.md)，记录设备、构建版本、资源版本、样本量和未通过项。

## 附录 A　试验模型的固定版本与 SHA-256

2026-12-15 已逐项比对本机试验文件与 ModelScope 对应快照的文件清单。下表列出仓库内相对路径。不同方向的部分文件大小相同，校验时按方向和完整哈希识别。

| 方向 | ModelScope 仓库 | 固定提交 |
| --- | --- | --- |
| `en-zh` | `Xenova/opus-mt-en-zh` | [`67163e6dad4b713c7818f357874163fd8111fde3`](https://modelscope.cn/api/v1/models/Xenova/opus-mt-en-zh/repo/files?Revision=67163e6dad4b713c7818f357874163fd8111fde3&Recursive=true) |
| `zh-en` | `Xenova/opus-mt-zh-en` | [`76acd7de3bfc1209bdda1611f1dfef405222584b`](https://modelscope.cn/api/v1/models/Xenova/opus-mt-zh-en/repo/files?Revision=76acd7de3bfc1209bdda1611f1dfef405222584b&Recursive=true) |

| 方向 | 文件 | 字节 | SHA-256 |
| --- | --- | ---: | --- |
| en-zh | `config.json` | 1503 | `4727d1229a04f95bf6f39abf949d8080615433d99d6ebd85f81c09edd247d5fa` |
| en-zh | `generation_config.json` | 293 | `b743baabb7da4c1a2f19fe558bd6b4c0c7c3b0762fcb5ca7a48fe5a2c2219803` |
| en-zh | `tokenizer.json` | 6380952 | `d0c7da27056e8f42adce9e76d8e792e5daa64e15f5acd2e7aabf0121877dd4c1` |
| en-zh | `onnx/encoder_model_quantized.onnx` | 52899742 | `d3b7912bf6a9bd27e4c074c2df91d4ff3d5b4bc5f7f6c8d7cc9c805c98fbafee` |
| en-zh | `onnx/decoder_model_merged_quantized.onnx` | 60212804 | `023be4f841f4c47cd65fffcbaa81c0d99d7f7e0138f7ba0e03fa220a4e688aff` |
| zh-en | `config.json` | 1389 | `293d318fce41dbf04114eac45037bb88a32d7c4ee21011a75e24a8b98ca45ad1` |
| zh-en | `generation_config.json` | 293 | `8dc29fef0fe82109f94ef3c2e6ea6bded3215d357b226c34cf7b4630726766c9` |
| zh-en | `tokenizer.json` | 6381339 | `b306d0301cf280bfd647d7067b5ade2a97b987e6d678df110703c002433643ff` |
| zh-en | `onnx/encoder_model_quantized.onnx` | 52899742 | `84d5e171b626bc8b6b220d022ac58696e9528c25deeacca62b5cbf4364547a99` |
| zh-en | `onnx/decoder_model_merged_quantized.onnx` | 60212804 | `c6b7f04ff1ba0fbd1bf6852599b4c0cad6fe512d57cd887f44ef36cf705424cb` |

## 附录 B　双向复测输入

两列是独立输入集。先用 `Hello!` 预热英译中，依次翻译左列 3 轮。保留英译中会话，加载中译英，用“你好！”预热，再依次翻译右列 3 轮。基准测试关闭短语表和整句结果缓存，保留单句内的解码缓存。复测时逐条记录译文和耗时，质量评审另用未见过的新句。

| 英译中输入 | 中译英输入 |
| --- | --- |
| What did you do yesterday? | 你昨天做了什么？ |
| What is your favorite subject? | 我最喜欢的科目是英语。 |
| Please turn to page twelve. | 请翻到第十二页。 |
| Do not open your books yet. | 先别打开课本。 |
| Have you finished your homework? | 你做完作业了吗？ |
| I went to the park with two friends yesterday. | 我昨天和两个朋友一起去了公园。 |
| Please work in pairs and take turns asking questions. | 请两人一组，轮流提问。 |
| There are thirteen students in the classroom, not thirty. | 教室里有十三个学生，不是三十个。 |
| Could you say that again more slowly? | 你能再说一遍吗？ |
| How long have you been learning English? | 你学英语多久了？ |
| I have two apple. | 我有两个苹果。 |
| The class starts at 8:30 tomorrow morning. | 明天早上八点半开始上课。 |

本文件保留 AI 外教在 `8764520` 基准上的专项复核结果。当时六项新增问题和此前记录的两项 AI 问题均已复现。以下记录描述的是修复前行为，八项问题现已在工作区修复并加入回归覆盖。

1. **[P1 已修复] 导入全部被过滤的档案，会清空当前有效对话。**

   触发条件：当前已有学生与外教对话，导入一份没有任何可接受记录的 JSON 档案。LoadImportedTranscript 在筛选导入内容之前，先更换会话编号、清空历史和卡片；最终没有添加任何记录，返回 0。导入入口提示内容已全部跳过，但原对话已经丢失。

   独立复现使用实际“录音 → 识别 → 外教回复”生成两轮有效记录，再通过真实 Codec 导出并读取只有被过滤内容的 JSON。结果为 `OriginalTurns=2`、`IncomingTurns=1`、`Added=0`、`RemainingTurns=0`、`RemainingHistory=0`。问题发生在提交替换操作与校验顺序，内容过滤本身按预期工作。

   位置：[提前清空会话](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L556)、[之后才筛选记录](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L569)、[导入数为零时的处理](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L350)。需要先得到有效导入记录，确认能够导入后再替换当前会话。证据：`REJECTED_IMPORT_ERASES_CURRENT_CONVERSATION`。

2. **[P2 已修复] 识别期间导入记录，会使录音和文字输入控件一直禁用。**

   触发条件：停止录音后，语音识别尚未完成时导入课堂记录。“记录”入口仍可用，导入入口只检查对话处理、播放和校准，未拦截识别阶段。导入更换了会话编号，旧识别任务返回时被正确丢弃，但其 finally 仅为原会话恢复控件；导入方法也没有恢复控件。

   复现结果：导入成功一条记录，旧识别已完成，`Processing=false`、`CaptureRecording=false`，但 `RecordEnabled=false`、`SendEnabled=false`、`MicrophoneEnabled=false`，按钮状态仍为 Busy。窗口没有在进行任务，却无法继续录音或发送文字。测试绕过文件选择对话框，调用该入口使用的同一导入方法。

   位置：[导入入口检查](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L330)、[更换会话编号](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L556)、[识别结束的控件恢复条件](../ClassroomAi.Wpf/TutorWindow.xaml.cs#L2068)。需要完整处理导入与录音识别的互斥或交接。证据：`IMPORT_DURING_ASR_LOCKS_CONTROLS`。

3. **[P2 已修复] 后台发音评分会覆盖已经修订的学生发言。**

   触发条件：学生录音完成，外教回复结束后，学生发音评分仍在后台等待；此时点击“订正”，将原发言改成另一句话。订正为卡片生成了新的 TurnId，并清除旧录音和评分，但后台评分结果只检查会话是否有效、卡片是否还在列表，没有检查 TurnId 与评分文本是否改变。

   已通过完整“录音 → 外教回复 → 后台评分 → 点击订正 → 旧评分返回”流程确认。原评分目标为 `I have three books.`，修订后发言为 `I like apples.`；旧结果返回后卡片和导出档案出现 95 分，而 PracticeReference 仍为原句。复现还确认 TurnId 已改变、原录音已清空。

   位置：[评分返回校验](../ClassroomAi.Wpf/TutorWindow.Practice.cs#L416)、[写入旧参考句和分数](../ClassroomAi.Wpf/TutorWindow.Practice.cs#L447)、[订正生成新 TurnId](../ClassroomAi.Wpf/TutorWindow.xaml.cs#L3433)。需要保存评分开始时的 TurnId 和文本，并在返回时核对。证据：`OLD_CONVERSATION_SCORE_AFTER_EDIT`、`OLD_SCORE_FROM_REAL_RECORDING_PIPELINE`。

4. **[P2 已修复] TXT 和 Markdown 导入仍会丢失学生姓名、合并学生分组。**

   触发条件：将 Alice、Bob 两位学生的记录导出为 TXT 或 Markdown，再导入窗口。文件中的发言标签保留了姓名，但文本解析器只生成通用“学生”标签，没有恢复 StudentName。

   独立往返对照：JSON、DOCX 均恢复 Alice/Bob 两个姓名，排行榜分组数为 2；TXT、Markdown 两种格式的 ParsedNames 和 RestoredNames 均为两个空字符串，显示标签均为“学生”，排行榜分组数变为 1。此前姓名修复和新增回归覆盖的是 JSON、DOCX。

   位置：[文本解析器创建发言](../ClassroomAi.Wpf/TutorTranscriptDocument.cs#L374)、[学生标签归一化](../ClassroomAi.Wpf/TutorTranscriptDocument.cs#L444)、[窗口读取 StudentName](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L579)。需要从原学生标签提取姓名并保存在 StudentName。证据：`TRANSCRIPT_NAME_ROUNDTRIP`。

5. **[P2 已修复] 导入新对话档案后，旧课文领读仍保留，并继续提供错误的评分目标。**

   触发条件：先加载一份课文并开启逐句领读，再导入另一份普通课堂对话档案。导入退出了单句跟读，却没有清空旧 `_lessonReaderSentences` 或关闭旧领读栏；只有导入新教案时才重新启动领读。

   复现结果：新档案只有外教句 `The weather is sunny.`，领读栏仍显示旧句 `I have three books.`；离线 WAV 的目标解析仍返回旧句，点击当前句跟读也进入旧句。实际对话记录已经替换，但练习目标没有随之清理。

   位置：[导入初始化](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L543)、[只处理教案领读分支](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L689)、[领读按钮使用旧列表](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L120)、[离线目标解析](../ClassroomAi.Wpf/TutorWindow.Pk.cs#L272)。需要在档案替换时明确清理或恢复课文状态。证据：`IMPORT_ARCHIVE_RETAINS_OLD_LESSON`。

6. **[P2 已修复] 导入能量星为零的档案，会继承上一份记录的星数。**

   触发条件：当前窗口已有 10 颗能量星，导入 EnergyStars=0 的普通对话档案。导入只在 EnergyStars 大于零时恢复星数，零值被跳过。

   复现结果：导入值为 0，窗口实际值和再次导出的档案值均为 10。这会让已替换的课堂记录包含上一份记录的奖励统计。归档记录恢复应接受合法零值；教案导入是否保留当前课堂星数可按其独立语义处理。

   位置：[只恢复正星数](../ClassroomAi.Wpf/TutorWindow.Transcript.cs#L561)。证据：`IMPORT_ZERO_STARS_RETAINS_PREVIOUS_STARS`。

此前记录的两项问题也已修复。同句 PK 现在校验轮次标识，麦克风录音和识别期间会阻止档案或 WAV 导入。修复前的复核输出分别为 `PK_RESTART_DURING_ASSESSMENT` 与 `WAV_IMPORT_DURING_MIC_CAPTURE`，记录见 [三子模块功能复核问题](./三子模块功能复核问题.md)。

修复前测试结果：`Whiteboard.App.Tests --ai-only` 通过；`ClassroomAi.Tests` 通过，其中在线协议 44 个场景零失败、语法必查项 1,338 项零失败、语义检查 29 项零失败、发音边界 84 项零失败。补充的独立复现场景确认了当时自动化测试未覆盖的路径。

本轮检查了录音与识别交接、对话处理与后台评分、卡片订正、记录导入导出、课文与 PK 状态、播放和窗口生命周期，以及在线协议与离线宿主服务路径。AI 复现运行真实 WPF 窗口和业务代码，ASR、评分、采集与播放使用可控测试服务；真实 ONNX 发音模型、Marian、ASR/Alignment/Tutor 模型联测因缺少模型或音频参数跳过，本轮不评价真实模型效果和现场设备表现。

以下为实际复现输出。学生姓名、句子和分值均来自测试用例；异步服务由测试桩控制返回时序，窗口与业务方法使用产品代码。

```text
IMPORT_DURING_ASR_LOCKS_CONTROLS {"SessionChanged":true,"ButtonStateBefore":"Busy","Added":1,"RecognitionCompleted":true,"ImportButtonEnabled":true,"Processing":false,"CaptureRecording":false,"StudentTurns":0,"SendEnabled":false,"MicrophoneEnabled":false,"ButtonStateAfter":"Busy","RecordEnabled":false}
IMPORT_ARCHIVE_RETAINS_OLD_LESSON {"LessonBanner":"Visible","OldLessonCount":2,"PracticeReference":"I have three books.","ImportedTutorSentence":"The weather is sunny.","OfflineWavReference":"I have three books.","DisplayedLesson":"I have three books.","Added":1}
IMPORT_ZERO_STARS_RETAINS_PREVIOUS_STARS {"ImportedStars":0,"ActualStars":10,"ReexportedStars":10}
REJECTED_IMPORT_ERASES_CURRENT_CONVERSATION {"OriginalTurns":2,"RemainingHistory":0,"RemainingTurns":0,"IncomingTurns":1,"OriginalTexts":["I have three books.","Hello. How are you?"],"SessionChanged":true,"Added":0}
OLD_CONVERSATION_SCORE_AFTER_EDIT {"ExportedReference":"I have three books.","RestoredReference":"I have three books.","ExportedText":"I like apples.","HasScoreAfterOldResult":true,"AudioCleared":true,"HasScoreBeforeOldResult":false,"ExportedScore":95,"TurnChanged":true,"CurrentText":"I like apples."}
OLD_SCORE_FROM_REAL_RECORDING_PIPELINE {"ExportedText":"I like apples.","TurnChanged":true,"ExportedScore":95,"ExportedReference":"I have three books.","HasScore":true,"AudioCleared":true,"CurrentText":"I like apples.","ScoredReference":"I have three books."}
TRANSCRIPT_NAME_ROUNDTRIP {"ParsedNames":["Alice","Bob"],"RestoredNames":["Alice","Bob"],"RestoredSpeakers":["学生 · Alice","学生 · Bob"],"LeaderboardGroups":2,"Extension":".json","Added":2}
TRANSCRIPT_NAME_ROUNDTRIP {"ParsedNames":["Alice","Bob"],"RestoredNames":["Alice","Bob"],"RestoredSpeakers":["学生 · Alice","学生 · Bob"],"LeaderboardGroups":2,"Extension":".docx","Added":2}
TRANSCRIPT_NAME_ROUNDTRIP {"ParsedNames":["",""],"RestoredNames":["",""],"RestoredSpeakers":["学生","学生"],"LeaderboardGroups":1,"Extension":".txt","Added":2}
TRANSCRIPT_NAME_ROUNDTRIP {"ParsedNames":["",""],"RestoredNames":["",""],"RestoredSpeakers":["学生","学生"],"LeaderboardGroups":1,"Extension":".md","Added":2}

PK_RESTART_DURING_ASSESSMENT {"ActiveStudent":"Bob","RevisionBefore":1,"NewRoundScoresBeforeResult":0,"RevisionAfter":1,"ScoreStudents":["Alice"],"ToggleEnabledDuringAssessment":true,"NewRoundScoresAfterResult":1}
WAV_IMPORT_DURING_MIC_CAPTURE {"ButtonStateAfterImport":"Idle","ButtonStateDuringImport":"Busy","RecordingAfterLimitTick":true,"CaptureControlsEnabledAfterImport":true,"LimitTimerEnabledAfterTick":false,"LimitTimerEnabledBeforeTick":true,"ImportButtonEnabled":true,"RecordingDuringImport":true}
```

本次修复后的验证已重新构建 Release 解决方案，0 个警告、0 个错误。`Whiteboard.App.Tests --ai-only` 全部通过，新增回归覆盖档案导入事务性、ASR 期间导入拦截、改稿后的旧评分丢弃、学生姓名往返、PK 轮次隔离和录音期间 WAV 拦截。

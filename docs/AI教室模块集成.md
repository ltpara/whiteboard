# AI 教室 C# 模块集成

AI 教室拆分为可复用的 C# 类库。白板仅负责窗口、触控、授课状态和本机资源路径。其他宿主可按需引用同一组程序集或 NuGet 包，不需要引用 WPF 或 Whiteboard 项目。

## 模块与运行目标

| 项目 | 能力 | 目标与运行要求 |
| --- | --- | --- |
| ClassroomAi.Core | 翻译、音频、识别、对话、语法、强制对齐及发音评测契约，方向判断、短语表和资源清单校验 | .NET Standard 2.0，不加载平台原生库 |
| ClassroomAi.Onnx | 中英 Marian 离线文字翻译 | .NET Standard 2.0，当前原生运行时为 Windows x64 ONNX Runtime 与 Tokenizers |
| ClassroomAi.Sherpa | Vosk 离线识别、英文强制对齐、可选 Sherpa-ONNX TTS | .NET Standard 2.0，当前原生运行时为 Windows x64 |
| ClassroomAi.Llm | 本地英语对话和语法建议 | .NET Standard 2.0，LLamaSharp CPU 后端，Windows x64 使用对应 CPU 原生库 |
| ClassroomAi.Windows | 麦克风枚举、PCM 音频采集和本地播放 | .NET Standard 2.0，Windows 与 NAudio |
| ClassroomAi.SystemSpeech | 调用本机 Windows SAPI 语音 | .NET Framework 4.8 与 .NET 10 Windows，英文语音取决于系统安装内容 |

模块接口使用普通 .NET 数据类型、异步方法和 CancellationToken。模型通过显式目录传入。程序集不会下载模型，也不读取当前目录、白板课件或注册表来推断资源位置。当前已配置的原生后端以 Windows x64 为目标，其他架构需单独提供运行库并实测。

## 独立宿主引用

在解决方案中可直接引用 ClassroomAi.Core 和所需的实现项目。要分发为 NuGet 包，可分别打包模块项目。宿主通过 PackageReference 引用时，ONNX、Sherpa 和 LLM 包会带上传递构建目标，将 .NET Framework 4.8 x64 所需的本机 DLL 复制到输出目录。该宿主需设置 PlatformTarget=x64 和 Prefer32Bit=false。

每个包的依赖由 NuGet 还原。模型资源与程序集分开发布，因此只需给宿主安装实际启用的能力。白板宿主中的组合示例位于 MainWindow.Tutor.cs 和 MainWindow.Translation.cs。模块实现不引用 WPF，其他宿主可以替换 UI 和生命周期管理。

## API 组合

翻译边界是 ITranslationService.TranslateAsync。调用者提供模型目录、会话标识和取消令牌，TranslationResult 携带请求版本，可用于丢弃编辑后到达的旧结果。对话与语法使用 LocalEnglishTutorService，它分别实现 ILocalConversationService 和 IGrammarFeedbackService。识别和对齐使用 VoskSpeechRecognitionService 与 SherpaForcedAlignmentService。录音采用 WindowsAudioCaptureService。宿主可替换任何实现，只要遵循 ClassroomAi.Core 中的契约。

宿主应由自己持有授课会话标识和窗口任务，在关闭或重置时取消任务，再异步释放服务。模块服务内部串行管理推理和释放，UI 线程不需要同步等待原生调用。

## 资源目录与安装

文字翻译资源位于应用目录下的 Models/Translation。ASR、外教、对齐扩展包分别解压到指定模型根目录，保留压缩包内的目录层级和 manifest.json。白板默认模型根目录为 %LOCALAPPDATA%\\ltpara\\Whiteboard\\Models\\ClassroomAi。

    Models/ClassroomAi/
      ASR/en/          英文 Vosk 模型和清单
      ASR/zh/          中文 Vosk 模型和清单
      Alignment/       英文 MFA 对齐模型和清单
      Tutor/           Gemma 4 E2B IT GGUF 外教模型和清单

可使用模型准备脚本下载、校验并生成独立 ZIP 包。-Download 支持断点续传，-Proxy 可传入本机代理地址。打包脚本校验下载文件的预期大小与 SHA-256，并在替换模型目录前生成和核对新清单。

    ./scripts/Get-ClassroomAiOptionalModels.ps1 -Download -Proxy http://127.0.0.1:10808

输出中的 ASR、Tutor 和 Alignment 扩展包可分别安装，模型权重不会进入类库程序集。发布和安装前应保留压缩包内的许可文本、来源说明及清单。

## 单独验证 Gemma 英语纠错

在 Windows x64 上从仓库根目录运行以下 PowerShell 命令。`-TutorOnly` 只准备 Gemma 4 E2B IT Q4_K_M 和清单，跳过识别、对齐和 ZIP 打包。`-ModelDirectory` 指向外教目录的上一级。示例将文件放在独立测试目录，保留白板当前安装的模型。

    $root = '.build/grammar-models/Gemma'
    ./scripts/Get-ClassroomAiOptionalModels.ps1 -TutorOnly -Download -ModelDirectory $root
    ./scripts/Get-ClassroomAiOptionalModels.ps1 -TutorOnly -VerifyOnly -ModelDirectory $root
    dotnet run --project ClassroomAi.Tests -- --grammar-audit "$root/Tutor" .build/gemma-audit.csv

若已有对应的 GGUF 文件，可将第一条脚本命令的 `-Download` 改为 `-CacheDirectory <GGUF 所在目录>`。验证已安装的测试模型时可直接从 `-VerifyOnly` 开始。

审计先预热本地模型，再逐句记录原句的模型初判、两种规则模式的结果、实际纠错和耗时。36 条对照与本地样例要求整句一致，60 条 K12 样例对错句检查可接受的改写片段，对正确句要求原文不变。出现误报、漏报、改写不匹配或模型异常回退时，程序以非零退出码结束。原句初判独立运行，CSV 中的耗时只统计后续纠错调用。

还可通过白板构建输出中的外教进程复测 16 条带对话上下文的样例。脚本使用白板的 JSON 协议，检查改写范围和完整句子，将逐句结果和进程日志写入 `.build/gemma-host-audit.csv` 和同名的 `.log` 文件。建议等上一次审计结束再运行，避免多个本地模型进程竞争 CPU。

    dotnet build Whiteboard.App -c Debug
    ./scripts/Test-GemmaTutorGrammar.ps1 -TutorDirectory "$root/Tutor"

## 准确性、音频与数据边界

录音质量检查依麦克风标识和摆放方式校准，用于发现静音、削波、噪声、过短录音和未校准输入。它不会把响度、信噪估计或语音识别正确率转换成发音成绩。单通道录音不会假定能够检测多人重叠。

当前没有经过真实课堂设备与教师盲测验证的离线发音评分引擎。模块返回“评分不可用”或收音拒绝状态，不生成数字分数或好坏标签。强制对齐只返回给定参考文本的词和音素时间区间，不能判断发音是否正确。自由说评分需另行选择并验证引擎后再接入 IPronunciationAssessmentService。

模型推理在本机执行。录音、识别稿、对话和译文只由宿主保存在当前会话中。调用方应在取消或结束会话后释放音频缓冲、服务实例与 UI 卡片，不把临时对话写入课件格式。

## 授权与来源

随包保留各模型自己的许可证和 NOTICE。ASR 模型来源为 Vosk Models，外教模型来源为固定版本的 Gemma 4 E2B IT Q4_K_M（Unsloth 量化），英文强制对齐模型来源为 Sherpa-ONNX MFA release。授权及归档说明见 docs/素材来源.md 和每个资源包中的 licenses/。

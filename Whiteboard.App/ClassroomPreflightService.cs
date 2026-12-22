using ClassroomAi.Wpf;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using ClassroomAi.Sherpa;
using ClassroomAi.SystemSpeech;
using ClassroomAi.Windows;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Whiteboard.App
{
    internal enum PreflightSeverity
    {
        Ready = 0,
        Degraded = 1,
        Missing = 2
    }

    internal sealed class PreflightCheckItem
    {
        public string Name { get; }
        public PreflightSeverity Severity { get; }
        public string Summary { get; }
        public string ActionHint { get; }

        public PreflightCheckItem(string name, PreflightSeverity severity, string summary, string actionHint = "")
        {
            Name = name;
            Severity = severity;
            Summary = summary;
            ActionHint = actionHint ?? string.Empty;
        }
    }

    internal sealed class ClassroomPreflightReport
    {
        public DateTimeOffset CheckedAt { get; }
        public TimeSpan Elapsed { get; }
        public IReadOnlyList<PreflightCheckItem> Items { get; }

        public int ReadyCount => Items.Count(i => i.Severity == PreflightSeverity.Ready);
        public int DegradedCount => Items.Count(i => i.Severity == PreflightSeverity.Degraded);
        public int MissingCount => Items.Count(i => i.Severity == PreflightSeverity.Missing);

        public PreflightSeverity OverallSeverity =>
            MissingCount > 0 ? PreflightSeverity.Missing
            : (DegradedCount > 0 ? PreflightSeverity.Degraded : PreflightSeverity.Ready);

        public ClassroomPreflightReport(DateTimeOffset checkedAt, TimeSpan elapsed, IEnumerable<PreflightCheckItem> items)
        {
            CheckedAt = checkedAt;
            Elapsed = elapsed;
            Items = (items ?? Array.Empty<PreflightCheckItem>()).ToList().AsReadOnly();
        }

        public string FormatReportText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"AI 英语同窗一键课堂体检报告（{CheckedAt:yyyy-MM-dd HH:mm:ss} · 耗时 {Elapsed.TotalMilliseconds:F0} ms）");
            sb.AppendLine($"总体状态：就绪 {ReadyCount} 项 / 降级可用 {DegradedCount} 项 / 缺失 {MissingCount} 项");
            sb.AppendLine("------------------------------------------------------------");
            foreach (PreflightCheckItem item in Items)
            {
                string icon = item.Severity == PreflightSeverity.Ready ? "✅"
                    : (item.Severity == PreflightSeverity.Degraded ? "⚠️" : "❌");
                sb.AppendLine($"{icon} {item.Name}：{item.Summary}");
                if (!string.IsNullOrWhiteSpace(item.ActionHint))
                    sb.AppendLine($"   建议：{item.ActionHint}");
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Fast 1-click classroom readiness check inspecting microphone, ASR, TTS,
    /// LLM/Translation (local + online connectivity), Pronunciation Scorer, OCR, and sample lessons.
    /// </summary>
    internal static class ClassroomPreflightService
    {
        public static Task<ClassroomPreflightReport> RunAsync(
            string modelRoot,
            string appBaseDirectory,
            OpenAiCompatibleTranslationOptions onlineApiOptions,
            AzurePronunciationOptions azurePronunciationOptions,
            CancellationToken cancellationToken,
            bool skipNetworkProbe = false,
            bool useDedicatedHunyuanTranslator = false)
        {
            return Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                var items = new List<PreflightCheckItem>
                {
                    CheckMicrophone(),
                    CheckAsrModels(modelRoot),
                    CheckTtsEngines(modelRoot),
                    await CheckConversationAndTranslationAsync(modelRoot, appBaseDirectory, onlineApiOptions, skipNetworkProbe, useDedicatedHunyuanTranslator, cancellationToken).ConfigureAwait(false),
                    CheckPronunciationScorer(modelRoot, azurePronunciationOptions),
                    CheckOcrAndSampleLessons(appBaseDirectory)
                };
                sw.Stop();
                return new ClassroomPreflightReport(DateTimeOffset.Now, sw.Elapsed, items);
            }, cancellationToken);
        }

        private static PreflightCheckItem CheckMicrophone()
        {
            try
            {
                IReadOnlyList<AudioInputDevice> devices = WindowsAudioCaptureService.GetInputDevices();
                if (devices != null && devices.Count > 0)
                {
                    return new PreflightCheckItem(
                        "麦克风收音设备",
                        PreflightSeverity.Ready,
                        $"已检测到 {devices.Count} 个输入设备（默认：{devices[0].Name}）");
                }
                return new PreflightCheckItem(
                    "麦克风收音设备",
                    PreflightSeverity.Missing,
                    "未检测到任何可用麦克风设备",
                    "请接入教室阵列麦/USB 麦克风并检查 Windows 麦克风权限；当前仍可使用键盘输入演示。");
            }
            catch (Exception ex)
            {
                return new PreflightCheckItem("麦克风收音设备", PreflightSeverity.Missing,
                    "麦克风枚举失败：" + ex.Message, "请检查音频驱动及系统隐私设置。");
            }
        }

        private static PreflightCheckItem CheckAsrModels(string modelRoot)
        {
            string asrRoot = Path.Combine(modelRoot, "ASR");
            bool hasSenseVoice = SenseVoiceSpeechRecognitionOptions.IsModelAvailable(Path.Combine(asrRoot, "sensevoice"));
            bool hasVoskEn = HasVoskModel(Path.Combine(asrRoot, "en"));
            bool hasVoskZh = HasVoskModel(Path.Combine(asrRoot, "zh"));

            if (hasSenseVoice)
            {
                string extra = (hasVoskEn || hasVoskZh) ? "（含 Vosk 双保险回退）" : string.Empty;
                return new PreflightCheckItem("语音识别引擎 (ASR)", PreflightSeverity.Ready,
                    "SenseVoiceSmall 中英双语离线模型已就绪" + extra);
            }
            if (hasVoskEn && hasVoskZh)
            {
                return new PreflightCheckItem("语音识别引擎 (ASR)", PreflightSeverity.Degraded,
                    "Vosk 中英离线模型可用（未安装 SenseVoiceSmall）",
                    "建议运行 scripts/Get-SenseVoiceAsrModel.ps1 升级更高精度的中英自动识别。");
            }
            if (hasVoskEn || hasVoskZh)
            {
                return new PreflightCheckItem("语音识别引擎 (ASR)", PreflightSeverity.Degraded,
                    hasVoskEn ? "仅检测到 Vosk 英文模型" : "仅检测到 Vosk 中文模型",
                    "建议安装 SenseVoiceSmall 模型包以同时支持中英语音实时互译。");
            }
            return new PreflightCheckItem("语音识别引擎 (ASR)", PreflightSeverity.Missing,
                "未安装本地语音识别模型包",
                "请运行 scripts/Get-SenseVoiceAsrModel.ps1 下载 SenseVoiceSmall 离线语音模型。");
        }

        private static PreflightCheckItem CheckTtsEngines(string modelRoot)
        {
            string ttsRoot = Path.Combine(modelRoot, "TTS");
            bool hasKokoroEn = OfflineSpeechSynthesisOptions.IsModelAvailable(Path.Combine(ttsRoot, "en"));
            bool hasKokoroZh = OfflineSpeechSynthesisOptions.IsModelAvailable(Path.Combine(ttsRoot, "zh"));
            bool hasSystemEn = false;
            try
            {
                using (var sys = new SystemSpeechSynthesisService())
                    hasSystemEn = sys.GetAvailableEnglishVoices().Count > 0;
            }
            catch
            {
            }

            if (hasKokoroEn && hasKokoroZh)
            {
                return new PreflightCheckItem("语音合成引擎 (TTS)", PreflightSeverity.Ready,
                    "Kokoro 24kHz 中英双引擎自然神经语音已全部就绪");
            }
            if (hasKokoroEn)
            {
                return new PreflightCheckItem("语音合成引擎 (TTS)", PreflightSeverity.Ready,
                    "Kokoro 英文自然语音已就绪（中文走系统语音回退）",
                    "可选运行 Get-KokoroTtsModel.ps1 补齐中文专用 Kokoro 音色。");
            }
            if (hasSystemEn)
            {
                return new PreflightCheckItem("语音合成引擎 (TTS)", PreflightSeverity.Degraded,
                    "Windows 系统英文语音可用（未安装 Kokoro 神经语音）",
                    "建议运行 scripts/Get-KokoroTtsModel.ps1 获得真人级 24kHz 美音/英音外教音色。");
            }
            return new PreflightCheckItem("语音合成引擎 (TTS)", PreflightSeverity.Missing,
                "未检测到 Kokoro 或系统英文语音包",
                "请安装 Kokoro 语音模型或在 Windows 设置中安装英语语音包。");
        }

        private static async Task<PreflightCheckItem> CheckConversationAndTranslationAsync(
            string modelRoot,
            string appBaseDirectory,
            OpenAiCompatibleTranslationOptions onlineOptions,
            bool skipNetworkProbe,
            bool useDedicatedHunyuanTranslator,
            CancellationToken cancellationToken)
        {
            string tutorDir = Path.Combine(modelRoot, "Tutor");
            string tutorGgufPath = TutorProcessService.FindTutorModelFile(tutorDir);
            bool hasLocalTutor = !string.IsNullOrEmpty(tutorGgufPath);
            string translatorDir = Path.Combine(modelRoot, "Translator");
            bool hasHunyuan = Directory.Exists(translatorDir) &&
                              Directory.GetFiles(translatorDir, "*.gguf")
                                  .Any(p => new FileInfo(p).Length > 100L * 1024L * 1024L);
            string marianDir = Path.Combine(appBaseDirectory, "Models", "Translation");
            bool hasMarian = Directory.Exists(marianDir) &&
                             Directory.GetFiles(marianDir, "*.onnx", SearchOption.AllDirectories).Length > 0;
            bool hasOnline = onlineOptions != null && onlineOptions.IsConfigured;

            string onlineStatus = string.Empty;
            bool onlineReachable = false;
            if (hasOnline)
            {
                if (skipNetworkProbe)
                {
                    onlineReachable = true;
                    onlineStatus = $"在线 API ({onlineOptions.Model}) 已配置";
                }
                else
                {
                    onlineReachable = await ProbeEndpointReachableAsync(onlineOptions.ResolveChatCompletionsUri(), cancellationToken)
                        .ConfigureAwait(false);
                    onlineStatus = onlineReachable
                        ? $"在线 API ({onlineOptions.Model}) 网络连通正常"
                        : $"在线 API ({onlineOptions.Model}) 网络暂不可达";
                }
            }

            if ((hasOnline && onlineReachable) || hasLocalTutor || hasHunyuan)
            {
                var parts = new List<string>();
                if (hasOnline) parts.Add(onlineStatus);
                bool hunyuanActive = hasHunyuan && (useDedicatedHunyuanTranslator || !hasLocalTutor);
                if (hasLocalTutor)
                {
                    string tutorModelName = Path.GetFileNameWithoutExtension(tutorGgufPath);
                    parts.Add(hunyuanActive
                        ? $"本地外教 ({tutorModelName}) 就绪"
                        : $"本地外教与翻译 ({tutorModelName}) 就绪");
                }
                if (hunyuanActive)
                    parts.Add("独立混元 HY-MT1.5 翻译已启用");
                else if (hasHunyuan)
                    parts.Add("混元 HY-MT1.5 已安装（默认未启用，可在设置开启）");
                if (hasMarian && !hunyuanActive && !hasLocalTutor) parts.Add("离线 Marian 翻译就绪");
                PreflightSeverity sev = (hasOnline && !onlineReachable && !hasLocalTutor && !hasHunyuan)
                    ? PreflightSeverity.Degraded
                    : PreflightSeverity.Ready;
                return new PreflightCheckItem("外教对话与中英翻译引擎", sev, string.Join(" · ", parts));
            }

            if (hasOnline && !onlineReachable)
            {
                return new PreflightCheckItem("外教对话与中英翻译引擎", PreflightSeverity.Degraded,
                    onlineStatus + (hasMarian ? "；离线 Marian 翻译可用" : string.Empty),
                    "请检查教室网络连接，或安装本地 Gemma 4 E2B 模型包作为断网兜底。");
            }

            if (hasMarian)
            {
                return new PreflightCheckItem("外教对话与中英翻译引擎", PreflightSeverity.Degraded,
                    "离线 Marian 翻译可用，但未检测到本地 外教模型且未配置在线 API",
                    "请在设置中配置 DeepSeek/OpenAI API，或安装本地 Gemma 模型包以开启自由对话。");
            }

            return new PreflightCheckItem("外教对话与中英翻译引擎", PreflightSeverity.Missing,
                "未配置在线 API 且未安装本地 Gemma / Marian 模型",
                "点击「翻译引擎设置」配置在线 API，或运行模型脚本安装本地离线模型。");
        }

        private static PreflightCheckItem CheckPronunciationScorer(string modelRoot, AzurePronunciationOptions azure)
        {
            string pronDir = Path.Combine(modelRoot, "Pronunciation");
            bool hasLocal = LocalPronunciationOptions.IsModelAvailable(pronDir);
            bool hasAzure = azure != null && azure.IsConfigured;

            if (hasLocal && hasAzure)
                return new PreflightCheckItem("发音准确性打分引擎", PreflightSeverity.Ready,
                    $"在线 Azure ({azure.Region}) + 本地离线 Wav2Vec2-GOP 双引擎已就绪");
            if (hasLocal)
                return new PreflightCheckItem("发音准确性打分引擎", PreflightSeverity.Ready,
                    "本地离线 Wav2Vec2-GOP 声学评分模型已就绪（零联网依赖）");
            if (hasAzure)
                return new PreflightCheckItem("发音准确性打分引擎", PreflightSeverity.Degraded,
                    $"仅配置在线 Azure ({azure.Region})，未安装本地离线兜底模型",
                    "建议运行 scripts/Get-PronunciationScorerModel.ps1 安装本地离线 Wav2Vec2 模型。");
            return new PreflightCheckItem("发音准确性打分引擎", PreflightSeverity.Missing,
                "未安装本地发音评分模型且未配置 Azure Speech",
                "请运行 scripts/Get-PronunciationScorerModel.ps1 下载离线发音打分模型。");
        }

        private static PreflightCheckItem CheckOcrAndSampleLessons(string appBaseDirectory)
        {
            bool hasOcr = WindowsBuiltInOcrService.IsAvailable(out string ocrLangs);
            IReadOnlyList<SampleLessonDescriptor> lessons = SampleLessonCatalog.EnsureAndListLessons(appBaseDirectory);
            int readyLessons = lessons.Count(l => File.Exists(l.FilePath));

            if (hasOcr && readyLessons >= 3)
            {
                return new PreflightCheckItem("图片取词 OCR 与示范教案", PreflightSeverity.Ready,
                    $"Windows 内置 OCR 就绪（{ocrLangs}）· 已内置 {readyLessons} 份 K12 Word 示范教案");
            }
            if (hasOcr || readyLessons > 0)
            {
                return new PreflightCheckItem("图片取词 OCR 与示范教案", PreflightSeverity.Degraded,
                    $"OCR：{(hasOcr ? ocrLangs : "不可用")} · 内置示范教案：{readyLessons} 份",
                    hasOcr ? string.Empty : "请在 Windows 语言中保留简体中文或英语语言包以启用图片取词 OCR。");
            }
            return new PreflightCheckItem("图片取词 OCR 与示范教案", PreflightSeverity.Missing,
                "系统 OCR 语言包与示范教案均不可用");
        }

        private static bool HasVoskModel(string directory)
        {
            return File.Exists(Path.Combine(directory, "manifest.json")) &&
                   File.Exists(Path.Combine(directory, "am", "final.mdl")) &&
                   File.Exists(Path.Combine(directory, "conf", "model.conf"));
        }

        private static async Task<bool> ProbeEndpointReachableAsync(Uri endpoint, CancellationToken cancellationToken)
        {
            if (endpoint == null) return false;
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) })
                using (var req = new HttpRequestMessage(HttpMethod.Head, new Uri(endpoint.GetLeftPart(UriPartial.Authority))))
                using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}

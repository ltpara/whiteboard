using ClassroomAi.Core.Conversation;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ClassroomAi.Wpf
{
    public sealed class TutorTranscriptGrammarItem
    {
        public string Original { get; set; } = string.Empty;
        public string Suggestion { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Explanation { get; set; } = string.Empty;
    }

    public sealed class TutorTranscriptPhonemeScore
    {
        public string Phoneme { get; set; } = string.Empty;
        public double Score { get; set; }
        public string Tip { get; set; } = string.Empty;
    }

    public sealed class TutorTranscriptWordScore
    {
        public string Word { get; set; } = string.Empty;
        public double AccuracyScore { get; set; }
        public string Status { get; set; } = "Good";
        public List<TutorTranscriptPhonemeScore> Phonemes { get; set; } = new List<TutorTranscriptPhonemeScore>();
    }

    public sealed class TutorTranscriptTurn
    {
        public string Role { get; set; } = "Student";
        public string SpeakerLabel { get; set; } = "学生";
        public string StudentName { get; set; } = string.Empty;
        public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
        public string Text { get; set; } = string.Empty;
        public string Translation { get; set; } = string.Empty;
        public string GrammarCorrectedText { get; set; } = string.Empty;
        public List<TutorTranscriptGrammarItem> GrammarCorrections { get; set; } = new List<TutorTranscriptGrammarItem>();
        public string PracticeReference { get; set; } = string.Empty;
        public double? PronunciationOverallScore { get; set; }
        public double? PronunciationAccuracyScore { get; set; }
        public double? PronunciationCompletenessScore { get; set; }
        public double? PronunciationFluencyScore { get; set; }
        public string PronunciationEngineName { get; set; } = string.Empty;
        public List<string> PronunciationWeakWords { get; set; } = new List<string>();
        public List<TutorTranscriptWordScore> PronunciationWords { get; set; } = new List<TutorTranscriptWordScore>();

        public ClassroomRole ParseClassroomRole()
        {
            if (string.Equals(Role, "Tutor", StringComparison.OrdinalIgnoreCase))
                return ClassroomRole.Tutor;
            if (string.Equals(Role, "Teacher", StringComparison.OrdinalIgnoreCase))
                return ClassroomRole.Teacher;
            return ClassroomRole.Student;
        }
    }

    public sealed class TutorTranscriptDocument
    {
        public int SchemaVersion { get; set; } = 1;
        public string Title { get; set; } = "AI 英语外教课堂互动与评测记录";
        public string ScenarioLabel { get; set; } = "自由对话";
        public string Topic { get; set; } = string.Empty;
        public string TutorName { get; set; } = "Emma";
        public string DifficultyLabel { get; set; } = "进阶";
        public int EnergyStars { get; set; }
        public DateTimeOffset ExportedAt { get; set; } = DateTimeOffset.Now;
        public bool ImportedAsLessonMaterial { get; set; }
        public List<TutorTranscriptTurn> Turns { get; set; } = new List<TutorTranscriptTurn>();

        public int StudentTurnCount => Turns.Count(t => t.ParseClassroomRole() == ClassroomRole.Student);
        public int TutorTurnCount => Turns.Count(t => t.ParseClassroomRole() == ClassroomRole.Tutor);
        public int TeacherTurnCount => Turns.Count(t => t.ParseClassroomRole() == ClassroomRole.Teacher);
        public int GrammarCorrectionCount => Turns.Sum(t => t.GrammarCorrections?.Count ?? 0);

        public double? AveragePronunciationScore
        {
            get
            {
                var scores = Turns
                    .Where(t => t.PronunciationOverallScore.HasValue)
                    .Select(t => t.PronunciationOverallScore.Value)
                    .ToList();
                return scores.Count == 0 ? (double?)null : Math.Round(scores.Average(), 1);
            }
        }

        public List<string> CollectAllWeakWords()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (TutorTranscriptTurn turn in Turns)
            {
                if (turn.PronunciationWeakWords == null) continue;
                foreach (string w in turn.PronunciationWeakWords)
                {
                    if (!string.IsNullOrWhiteSpace(w) && seen.Add(w.Trim()))
                        list.Add(w.Trim());
                }
            }
            return list;
        }

        public Dictionary<string, int> BuildGrammarCategoryCounts()
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (TutorTranscriptTurn turn in Turns)
            {
                if (turn.GrammarCorrections == null) continue;
                foreach (TutorTranscriptGrammarItem item in turn.GrammarCorrections)
                {
                    string cat = string.IsNullOrWhiteSpace(item.Category) ? "语法" : item.Category.Trim();
                    counts[cat] = counts.TryGetValue(cat, out int prev) ? prev + 1 : 1;
                }
            }
            return counts;
        }

        public List<TutorStudentAnalytics> BuildStudentLeaderboard()
        {
            var groups = new Dictionary<string, List<TutorTranscriptTurn>>(StringComparer.OrdinalIgnoreCase);
            foreach (TutorTranscriptTurn turn in Turns)
            {
                if (turn.ParseClassroomRole() != ClassroomRole.Student) continue;
                string name = !string.IsNullOrWhiteSpace(turn.StudentName)
                    ? turn.StudentName.Trim()
                    : (string.IsNullOrWhiteSpace(turn.SpeakerLabel) ? "学生" : turn.SpeakerLabel.Trim());
                if (!groups.TryGetValue(name, out List<TutorTranscriptTurn> list))
                {
                    list = new List<TutorTranscriptTurn>();
                    groups[name] = list;
                }
                list.Add(turn);
            }

            return groups
                .Select(kvp =>
                {
                    var scores = kvp.Value
                        .Where(t => t.PronunciationOverallScore.HasValue)
                        .Select(t => t.PronunciationOverallScore.Value)
                        .ToList();
                    double? avg = scores.Count == 0 ? (double?)null : Math.Round(scores.Average(), 1);
                    int mistakes = kvp.Value.Sum(t => t.GrammarCorrections?.Count ?? 0);
                    return new TutorStudentAnalytics(kvp.Key, kvp.Value.Count, scores.Count, avg, mistakes);
                })
                .OrderByDescending(a => a.AveragePronunciationScore ?? -1.0)
                .ThenByDescending(a => a.TurnCount)
                .ToList();
        }
    }

    public sealed class TutorStudentAnalytics
    {
        public string StudentName { get; }
        public int TurnCount { get; }
        public int PracticeCount { get; }
        public double? AveragePronunciationScore { get; }
        public int GrammarMistakeCount { get; }

        public TutorStudentAnalytics(string studentName, int turnCount, int practiceCount,
            double? averagePronunciationScore, int grammarMistakeCount)
        {
            StudentName = studentName;
            TurnCount = turnCount;
            PracticeCount = practiceCount;
            AveragePronunciationScore = averagePronunciationScore;
            GrammarMistakeCount = grammarMistakeCount;
        }
    }

    /// <summary>
    /// iFlytek-compatible classroom transcript exporter and importer.
    /// Supports Word (.docx, primary default with embedded lossless JSON archive),
    /// plain text (.txt), structured JSON (.json), and Markdown (.md).
    /// Also imports teacher-prepared English lesson plans / reading scripts (.docx / .txt)
    /// into interactive follow-along / dialogue turns.
    /// </summary>
    public static class TutorTranscriptCodec
    {
        private const string EmbeddedJsonEntryPath = "customXml/tutor-transcript.json";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        // Matches speaker lines like:
        // [10:21:05] [学生] I have three books.
        // [外教 Emma] Hello!
        // Student: Hello! / Teacher: Please open your books. / 外教：Good morning!
        private static readonly Regex SpeakerLineRegex = new Regex(
            @"^\s*(?:\[\d{1,2}:\d{2}(?::\d{2})?\]\s*)?(?:\[(?<bracket>[^\]]{1,24})\]|(?<prefix>Student|Tutor|Teacher|AI|Emma|学生|外教(?:\s*[A-Za-z\u4e00-\u9fff]{0,12})?|教师|老师)\s*[:：])\s*(?<content>.+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TranslationSubLineRegex = new Regex(
            @"^\s*(?:中文(?:译文)?|译文|翻译)\s*[:：]\s*(?<text>.+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex SentenceSplitRegex = new Regex(
            @"(?<=[.!?])\s+(?=[A-Z""'0-9])",
            RegexOptions.Compiled);

        public static void ExportToFile(TutorTranscriptDocument document, string filePath)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("An export file path is required.", nameof(filePath));

            string directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string ext = (Path.GetExtension(filePath) ?? string.Empty).ToLowerInvariant();
            switch (ext)
            {
                case ".docx":
                    WriteDocx(document, filePath);
                    break;
                case ".json":
                    File.WriteAllText(filePath, JsonSerializer.Serialize(document, JsonOptions), new UTF8Encoding(false));
                    break;
                case ".md":
                    File.WriteAllText(filePath, FormatAsMarkdown(document), new UTF8Encoding(true));
                    break;
                default:
                    File.WriteAllText(filePath, FormatAsPlainText(document), new UTF8Encoding(true));
                    break;
            }
        }

        public static TutorTranscriptDocument ImportFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("找不到指定的记录或教案文件。", filePath);

            string ext = (Path.GetExtension(filePath) ?? string.Empty).ToLowerInvariant();
            switch (ext)
            {
                case ".json":
                    return ImportJson(File.ReadAllText(filePath, Encoding.UTF8));
                case ".docx":
                    return ImportDocx(filePath);
                case ".txt":
                case ".md":
                    return ParseStructuredOrLessonText(
                        File.ReadAllLines(filePath, Encoding.UTF8),
                        Path.GetFileNameWithoutExtension(filePath));
                default:
                    throw new NotSupportedException($"暂不支持导入「{ext}」格式，请选择 .docx、.txt、.json 或 .md 文件。");
            }
        }

        private static TutorTranscriptDocument ImportJson(string json)
        {
            try
            {
                TutorTranscriptDocument doc = JsonSerializer.Deserialize<TutorTranscriptDocument>(json, JsonOptions);
                if (doc == null || doc.Turns == null)
                    throw new InvalidDataException("JSON 档案缺少有效的对话数据。");
                return doc;
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("JSON 档案格式损坏，无法读取。", ex);
            }
        }

        private static TutorTranscriptDocument ImportDocx(string filePath)
        {
            using (FileStream fs = File.OpenRead(filePath))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                // 1. Prefer embedded lossless archive when re-importing a Whiteboard-exported .docx
                ZipArchiveEntry embeddedJson = zip.GetEntry(EmbeddedJsonEntryPath);
                if (embeddedJson != null)
                {
                    using (Stream entryStream = embeddedJson.Open())
                    using (var reader = new StreamReader(entryStream, Encoding.UTF8))
                    {
                        TutorTranscriptDocument restored = ImportJson(reader.ReadToEnd());
                        if (restored.Turns.Count > 0)
                            return restored;
                    }
                }

                // 2. Otherwise parse standard OOXML word/document.xml paragraphs (external Word lesson plan / dialogue script)
                ZipArchiveEntry docEntry = zip.GetEntry("word/document.xml");
                if (docEntry == null)
                    throw new InvalidDataException("该 .docx 文件缺少 word/document.xml 正文内容。");

                var paragraphs = new List<string>();
                using (Stream xmlStream = docEntry.Open())
                {
                    XDocument xdoc = XDocument.Load(xmlStream);
                    XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                    foreach (XElement p in xdoc.Descendants(w + "p"))
                    {
                        var sb = new StringBuilder();
                        foreach (XElement node in p.Descendants())
                        {
                            if (node.Name == w + "t") sb.Append(node.Value);
                            else if (node.Name == w + "tab") sb.Append(' ');
                            else if (node.Name == w + "br") sb.Append('\n');
                        }
                        string text = sb.ToString().Trim();
                        if (text.Length > 0)
                        {
                            foreach (string subLine in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                            {
                                string cleaned = subLine.Trim();
                                if (cleaned.Length > 0) paragraphs.Add(cleaned);
                            }
                        }
                    }
                }

                return ParseStructuredOrLessonText(paragraphs, Path.GetFileNameWithoutExtension(filePath));
            }
        }

        internal static TutorTranscriptDocument ParseStructuredOrLessonText(
            IEnumerable<string> rawLines, string fallbackTitle)
        {
            var lines = (rawLines ?? Enumerable.Empty<string>())
                .Select(l => (l ?? string.Empty).Trim())
                .Where(l => l.Length > 0)
                .ToList();

            var doc = new TutorTranscriptDocument
            {
                Title = string.IsNullOrWhiteSpace(fallbackTitle) ? "导入英语课堂素材" : fallbackTitle,
                ScenarioLabel = string.IsNullOrWhiteSpace(fallbackTitle) ? "导入素材" : fallbackTitle,
                ExportedAt = DateTimeOffset.Now
            };

            if (lines.Count == 0)
                return doc;

            // Pass 1: Detect whether this file contains speaker-tagged dialogue lines
            int speakerMatches = 0;
            foreach (string raw in lines)
            {
                string line = StripMarkdownPrefix(raw);
                Match m = SpeakerLineRegex.Match(line);
                if (m.Success && TryClassifySpeakerTag(GetSpeakerToken(m), out _, out _))
                    speakerMatches++;
            }

            if (speakerMatches >= 1)
            {
                TutorTranscriptTurn current = null;
                foreach (string raw in lines)
                {
                    string line = StripMarkdownPrefix(raw);
                    if (line.StartsWith("===") || line.StartsWith("---") || line.StartsWith("|"))
                        continue;

                    Match m = SpeakerLineRegex.Match(line);
                    if (m.Success && TryClassifySpeakerTag(GetSpeakerToken(m), out ClassroomRole role, out string label))
                    {
                        string content = m.Groups["content"].Value.Trim();
                        if (content.Length > 0)
                        {
                            current = new TutorTranscriptTurn
                            {
                                Role = role.ToString(),
                                SpeakerLabel = label,
                                StudentName = role == ClassroomRole.Student ? ExtractStudentName(GetSpeakerToken(m)) : string.Empty,
                                Timestamp = DateTimeOffset.Now,
                                Text = content
                            };
                            doc.Turns.Add(current);
                        }
                        continue;
                    }

                    Match transMatch = TranslationSubLineRegex.Match(line);
                    if (transMatch.Success && current != null)
                    {
                        current.Translation = transMatch.Groups["text"].Value.Trim();
                    }
                }
                doc.ImportedAsLessonMaterial = false;
                return doc;
            }

            // Pass 2: Plain English lesson plan / reading passage / sentence list -> split into interactive Tutor model cards
            doc.ImportedAsLessonMaterial = true;
            foreach (string raw in lines)
            {
                string line = StripMarkdownPrefix(raw);
                if (line.StartsWith("===") || line.StartsWith("---")) continue;
                // Skip pure numbering / short Chinese section headers if there are English sentences
                bool hasEnglish = line.Any(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'));
                if (!hasEnglish) continue;

                // Split long paragraphs into bite-sized sentences suitable for K12 follow-along practice
                string[] parts = line.Length > 140
                    ? SentenceSplitRegex.Split(line)
                    : new[] { line };

                foreach (string part in parts)
                {
                    string sentence = part.Trim();
                    if (sentence.Length < 2) continue;
                    doc.Turns.Add(new TutorTranscriptTurn
                    {
                        Role = ClassroomRole.Tutor.ToString(),
                        SpeakerLabel = "导入课文示范",
                        Timestamp = DateTimeOffset.Now,
                        Text = sentence
                    });
                    if (doc.Turns.Count >= 40) break;
                }
                if (doc.Turns.Count >= 40) break;
            }

            return doc;
        }

        private static string GetSpeakerToken(Match match)
        {
            string b = match.Groups["bracket"].Value;
            return !string.IsNullOrEmpty(b) ? b.Trim() : match.Groups["prefix"].Value.Trim();
        }

        private static string ExtractStudentName(string token)
        {
            Match match = Regex.Match(token ?? string.Empty,
                @"^(?:学生|Student)\s*[·•|:：\-—]\s*(?<name>.+?)\s*$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return match.Success ? match.Groups["name"].Value.Trim() : string.Empty;
        }

        private static bool TryClassifySpeakerTag(string token, out ClassroomRole role, out string label)
        {
            role = ClassroomRole.Student;
            label = "学生";
            if (string.IsNullOrWhiteSpace(token)) return false;

            string t = token.Trim();
            if (t.StartsWith("学生", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Student", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("S", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(t, @"^Student\s*[·•|:：\-—]\s*.+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                role = ClassroomRole.Student;
                label = "学生";
                return true;
            }
            if (t.StartsWith("外教", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("Tutor", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("AI", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Emma", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("导入课文示范", StringComparison.OrdinalIgnoreCase))
            {
                role = ClassroomRole.Tutor;
                label = t.StartsWith("外教", StringComparison.OrdinalIgnoreCase) ? t : "外教";
                return true;
            }
            if (t.StartsWith("教师", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("老师", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Teacher", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("T", StringComparison.OrdinalIgnoreCase))
            {
                role = ClassroomRole.Teacher;
                label = "教师";
                return true;
            }
            return false;
        }

        private static string StripMarkdownPrefix(string line)
        {
            string s = (line ?? string.Empty).Trim();
            s = Regex.Replace(s, @"^#+\s*", string.Empty);
            s = Regex.Replace(s, @"^[-*•]\s+", string.Empty);
            s = Regex.Replace(s, @"^\*\*(.+?)\*\*", "$1");
            return s.Trim();
        }

        // ==================== Plain Text & Markdown Formatting ====================

        public static string FormatAsPlainText(TutorTranscriptDocument doc)
        {
            var sb = new StringBuilder();
            sb.AppendLine("============================================================");
            sb.AppendLine(doc.Title);
            sb.AppendLine("============================================================");
            sb.AppendLine($"导出时间：{doc.ExportedAt:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"课堂场景：{doc.ScenarioLabel}　|　难度：{doc.DifficultyLabel}　|　外教：{doc.TutorName}");
            string avgScoreStr = doc.AveragePronunciationScore.HasValue
                ? $"{doc.AveragePronunciationScore.Value:F1} 分"
                : "暂无跟读评分";
            sb.AppendLine($"互动统计：共 {doc.Turns.Count} 轮（学生 {doc.StudentTurnCount} / 外教 {doc.TutorTurnCount} / 教师 {doc.TeacherTurnCount}）｜能量星：{doc.EnergyStars} ⭐｜平均发音分：{avgScoreStr}｜语法纠错：{doc.GrammarCorrectionCount} 处");
            sb.AppendLine();
            sb.AppendLine("一、师生与外教完整对话转写");
            sb.AppendLine("------------------------------------------------------------");

            foreach (TutorTranscriptTurn turn in doc.Turns)
            {
                sb.AppendLine($"[{turn.Timestamp:HH:mm:ss}] [{turn.SpeakerLabel}] {turn.Text}");
                if (!string.IsNullOrWhiteSpace(turn.Translation))
                    sb.AppendLine($"    译文：{turn.Translation}");
                if (turn.PronunciationOverallScore.HasValue)
                {
                    string engineTag = TutorK12Helpers.FormatEngineDisplayTag(turn.PronunciationEngineName);
                    string engineSuffix = string.IsNullOrEmpty(engineTag) ? string.Empty : $" [{engineTag}]";
                    sb.AppendLine($"    发音评测：总分 {turn.PronunciationOverallScore.Value:F0} 分（准确度 {turn.PronunciationAccuracyScore:F0} / 完整度 {turn.PronunciationCompletenessScore:F0} / 流利度 {turn.PronunciationFluencyScore:F0}）{engineSuffix}");
                    if (turn.PronunciationWeakWords != null && turn.PronunciationWeakWords.Count > 0)
                        sb.AppendLine($"    待加强单词：{string.Join("、", turn.PronunciationWeakWords)}");
                }
                if (turn.GrammarCorrections != null && turn.GrammarCorrections.Count > 0)
                {
                    sb.AppendLine($"    地道建议：{turn.GrammarCorrectedText}");
                    foreach (TutorTranscriptGrammarItem g in turn.GrammarCorrections)
                        sb.AppendLine($"      · [{g.Category}] {g.Original} → {g.Suggestion}：{g.Explanation}");
                }
                sb.AppendLine();
            }

            List<string> weakWords = doc.CollectAllWeakWords();
            if (doc.GrammarCorrectionCount > 0 || weakWords.Count > 0)
            {
                sb.AppendLine("二、课后复习与学情要点");
                sb.AppendLine("------------------------------------------------------------");
                if (weakWords.Count > 0)
                    sb.AppendLine($"发音薄弱词汇总：{string.Join("、", weakWords)}");
                foreach (TutorTranscriptTurn turn in doc.Turns)
                {
                    if (turn.GrammarCorrections == null) continue;
                    foreach (TutorTranscriptGrammarItem g in turn.GrammarCorrections)
                        sb.AppendLine($"· [{g.Category}] {g.Original} → {g.Suggestion}（{g.Explanation}）");
                }
            }

            return sb.ToString();
        }

        public static string FormatAsMarkdown(TutorTranscriptDocument doc)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# {doc.Title}");
            sb.AppendLine();
            sb.AppendLine($"- **导出时间**：{doc.ExportedAt:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"- **课堂场景**：{doc.ScenarioLabel} | **难度**：{doc.DifficultyLabel} | **外教**：{doc.TutorName}");
            string avgScoreStr = doc.AveragePronunciationScore.HasValue
                ? $"{doc.AveragePronunciationScore.Value:F1} 分"
                : "暂无";
            sb.AppendLine($"- **学情概览**：共 {doc.Turns.Count} 轮对话 · 能量星 {doc.EnergyStars} ⭐ · 平均发音分 {avgScoreStr} · 语法润色 {doc.GrammarCorrectionCount} 处");
            sb.AppendLine();
            sb.AppendLine("## 一、师生与外教完整对话转写");
            sb.AppendLine();

            foreach (TutorTranscriptTurn turn in doc.Turns)
            {
                sb.AppendLine($"- [{turn.Timestamp:HH:mm:ss}] [{turn.SpeakerLabel}] {turn.Text}");
                if (!string.IsNullOrWhiteSpace(turn.Translation))
                    sb.AppendLine($"  - 译文：{turn.Translation}");
                if (turn.PronunciationOverallScore.HasValue)
                    sb.AppendLine($"  - 发音评分：**{turn.PronunciationOverallScore.Value:F0} 分**（准确度 {turn.PronunciationAccuracyScore:F0} / 完整度 {turn.PronunciationCompletenessScore:F0} / 流利度 {turn.PronunciationFluencyScore:F0}）");
                if (turn.GrammarCorrections != null && turn.GrammarCorrections.Count > 0)
                {
                    sb.AppendLine($"  - 语法润色：`{turn.GrammarCorrectedText}`");
                    foreach (TutorTranscriptGrammarItem g in turn.GrammarCorrections)
                        sb.AppendLine($"    - `[{g.Category}]` ~~{g.Original}~~ → **{g.Suggestion}**：{g.Explanation}");
                }
            }

            return sb.ToString();
        }

        // ==================== Printable K12 Review Worksheet (.docx) ====================

        public static void ExportPrintableWorksheetDocx(TutorTranscriptDocument doc, string filePath)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("A worksheet file path is required.", nameof(filePath));

            string directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string tempPath = filePath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    WriteZipText(zip, "[Content_Types].xml", BuildContentTypesXml());
                    WriteZipText(zip, "_rels/.rels", BuildRootRelsXml());
                    WriteZipText(zip, "word/_rels/document.xml.rels", BuildDocumentRelsXml());
                    WriteZipText(zip, "word/styles.xml", BuildStylesXml());
                    WriteZipText(zip, "word/document.xml", BuildPrintableWorksheetXml(doc));
                }

                if (File.Exists(filePath))
                    File.Replace(tempPath, filePath, null);
                else
                    File.Move(tempPath, filePath);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); }
                    catch { }
                }
            }
        }

        private static string BuildPrintableWorksheetXml(TutorTranscriptDocument doc)
        {
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var body = new XElement(w + "body");

            body.Add(CreateWordParagraph(w, $"AI 英语课堂课后巩固练习单 · {doc.ScenarioLabel}",
                fontSizeHalfPt: 34, colorHex: "1E3A8A", bold: true, spaceAfter: 100));
            body.Add(CreateWordParagraph(w,
                $"姓名：____________    班级：____________    日期：{doc.ExportedAt:yyyy-MM-dd}    难度：{doc.DifficultyLabel}",
                fontSizeHalfPt: 21, colorHex: "334155", bold: false, spaceAfter: 160));

            // Section 1: Weak pronunciation words phonics & spelling practice
            body.Add(CreateWordParagraph(w, "一、重点发音薄弱词跟读与拼写巩固（每个单词大声读 3 遍并抄写 2 遍）",
                fontSizeHalfPt: 24, colorHex: "0F172A", bold: true, spaceBefore: 80, spaceAfter: 80));

            List<string> weakWords = doc.CollectAllWeakWords();
            if (weakWords.Count == 0)
            {
                body.Add(CreateWordParagraph(w, "（本节课暂无 60 分以下发音薄弱词记录；请结合课堂内容自主挑选 3 个生词抄写巩固。）",
                    fontSizeHalfPt: 20, colorHex: "64748B", bold: false, spaceAfter: 80));
            }
            else
            {
                int idx = 1;
                foreach (string rawWeak in weakWords.Take(10))
                {
                    string cleanWord = Regex.Replace(rawWeak, @"\(.*?\)", string.Empty).Trim();
                    body.Add(CreateWordParagraph(w,
                        $"{idx}.  {cleanWord}  （课堂得分提示：{rawWeak}）    拼写练习：__________________   __________________",
                        fontSizeHalfPt: 21, colorHex: "1E293B", bold: false, indentLeft: 200, spaceAfter: 70));
                    idx++;
                }
            }

            // Section 2: Grammar error correction exercises (student mistakes turned into rewrite prompts!)
            body.Add(CreateWordParagraph(w, "二、课堂高频语法改错挑战（找出错误并写出正确完整的英语句子）",
                fontSizeHalfPt: 24, colorHex: "0F172A", bold: true, spaceBefore: 180, spaceAfter: 80));

            var grammarTurns = doc.Turns
                .Where(t => t.GrammarCorrections != null && t.GrammarCorrections.Count > 0)
                .Take(10)
                .ToList();

            if (grammarTurns.Count == 0)
            {
                body.Add(CreateWordParagraph(w, "（本节课语法表达准确，无高频语法错句！）",
                    fontSizeHalfPt: 20, colorHex: "64748B", bold: false, spaceAfter: 80));
            }
            else
            {
                for (int i = 0; i < grammarTurns.Count; i++)
                {
                    TutorTranscriptTurn t = grammarTurns[i];
                    string cats = string.Join(" / ", t.GrammarCorrections.Select(c => c.Category).Distinct());
                    body.Add(CreateWordParagraph(w,
                        $"{i + 1}.  [考点：{cats}]  原句：{t.Text}",
                        fontSizeHalfPt: 21, colorHex: "1E293B", bold: true, indentLeft: 200, spaceAfter: 40));
                    body.Add(CreateWordParagraph(w,
                        "     改写：____________________________________________________________",
                        fontSizeHalfPt: 21, colorHex: "475569", bold: false, indentLeft: 200, spaceAfter: 90));
                }
            }

            // Section 3: Model speaking sentences for daily read-aloud check-in
            body.Add(CreateWordParagraph(w, "三、地道英语口语朗读打卡（回家大声朗读 3 遍，家长签字：__________）",
                fontSizeHalfPt: 24, colorHex: "0F172A", bold: true, spaceBefore: 180, spaceAfter: 80));

            var tutorSentences = doc.Turns
                .Where(t => t.ParseClassroomRole() == ClassroomRole.Tutor && !string.IsNullOrWhiteSpace(t.Text))
                .Take(6)
                .ToList();
            for (int i = 0; i < tutorSentences.Count; i++)
            {
                TutorTranscriptTurn t = tutorSentences[i];
                body.Add(CreateWordParagraph(w, $"☐  {i + 1}. {t.Text}",
                    fontSizeHalfPt: 21, colorHex: "0F766E", bold: false, indentLeft: 200, spaceAfter: 40));
                if (!string.IsNullOrWhiteSpace(t.Translation))
                {
                    body.Add(CreateWordParagraph(w, $"      {t.Translation}",
                        fontSizeHalfPt: 19, colorHex: "64748B", bold: false, indentLeft: 260, spaceAfter: 60));
                }
            }

            // Page Break + Teacher/Parent Answer Key Page
            if (grammarTurns.Count > 0)
            {
                body.Add(new XElement(w + "p",
                    new XElement(w + "r", new XElement(w + "br", new XAttribute(w + "type", "page")))));
                body.Add(CreateWordParagraph(w, "参考答案与中文解析（教师 / 家长核对页）",
                    fontSizeHalfPt: 28, colorHex: "1E3A8A", bold: true, spaceAfter: 120));

                for (int i = 0; i < grammarTurns.Count; i++)
                {
                    TutorTranscriptTurn t = grammarTurns[i];
                    body.Add(CreateWordParagraph(w,
                        $"{i + 1}. 正确答案：{t.GrammarCorrectedText}",
                        fontSizeHalfPt: 21, colorHex: "15803D", bold: true, spaceAfter: 35));
                    foreach (TutorTranscriptGrammarItem g in t.GrammarCorrections)
                    {
                        body.Add(CreateWordParagraph(w,
                            $"   • [{g.Category}] {g.Original} → {g.Suggestion}：{g.Explanation}",
                            fontSizeHalfPt: 19, colorHex: "475569", bold: false, indentLeft: 240, spaceAfter: 35));
                    }
                }
            }

            body.Add(new XElement(w + "sectPr",
                new XElement(w + "pgSz", new XAttribute(w + "w", "11906"), new XAttribute(w + "h", "16838")),
                new XElement(w + "pgMar",
                    new XAttribute(w + "top", "1134"), new XAttribute(w + "right", "1134"),
                    new XAttribute(w + "bottom", "1134"), new XAttribute(w + "left", "1134"))));

            var xdoc = new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(w + "document",
                    new XAttribute(XNamespace.Xmlns + "w", w.NamespaceName),
                    body));
            return xdoc.ToString(SaveOptions.DisableFormatting);
        }

        // ==================== Zero-Dependency OOXML Word (.docx) Writer ====================

        private static void WriteDocx(TutorTranscriptDocument doc, string filePath)
        {
            string tempPath = filePath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    WriteZipText(zip, "[Content_Types].xml", BuildContentTypesXml());
                    WriteZipText(zip, "_rels/.rels", BuildRootRelsXml());
                    WriteZipText(zip, "word/_rels/document.xml.rels", BuildDocumentRelsXml());
                    WriteZipText(zip, "word/styles.xml", BuildStylesXml());
                    WriteZipText(zip, "word/document.xml", BuildWordDocumentXml(doc));
                    // Lossless structured archive inside .docx so re-importing restores full fidelity
                    WriteZipText(zip, EmbeddedJsonEntryPath, JsonSerializer.Serialize(doc, JsonOptions));
                }

                if (File.Exists(filePath))
                    File.Replace(tempPath, filePath, null);
                else
                    File.Move(tempPath, filePath);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); }
                    catch { }
                }
            }
        }

        private static void WriteZipText(ZipArchive zip, string entryName, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (Stream stream = entry.Open())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(content);
            }
        }

        private static string BuildContentTypesXml()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Default Extension=\"json\" ContentType=\"application/json\"/>" +
                "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
                "<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>" +
                "</Types>";
        }

        private static string BuildRootRelsXml()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
                "</Relationships>";
        }

        private static string BuildDocumentRelsXml()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
                "</Relationships>";
        }

        private static string BuildStylesXml()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                "<w:docDefaults><w:rPrDefault><w:rPr>" +
                "<w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\" w:eastAsia=\"Microsoft YaHei\"/>" +
                "<w:sz w:val=\"22\"/><w:szCs w:val=\"22\"/><w:color w:val=\"1E293B\"/>" +
                "</w:rPr></w:rPrDefault></w:docDefaults>" +
                "</w:styles>";
        }

        private static string BuildWordDocumentXml(TutorTranscriptDocument doc)
        {
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var body = new XElement(w + "body");

            // Title
            body.Add(CreateWordParagraph(w, doc.Title, fontSizeHalfPt: 34, colorHex: "1E3A8A", bold: true, spaceAfter: 120));

            // Metadata subtitle
            string avgScore = doc.AveragePronunciationScore.HasValue
                ? $"{doc.AveragePronunciationScore.Value:F1} 分"
                : "暂无";
            body.Add(CreateWordParagraph(w,
                $"导出时间：{doc.ExportedAt:yyyy-MM-dd HH:mm:ss}   |   场景：{doc.ScenarioLabel}   |   难度：{doc.DifficultyLabel}   |   外教：{doc.TutorName}",
                fontSizeHalfPt: 19, colorHex: "64748B", bold: false, spaceAfter: 80));

            // Summary table (iFlytek-style 学情概览表)
            body.Add(CreateSummaryTable(w, new[]
            {
                ("互动总轮次", $"{doc.Turns.Count} 轮（学生 {doc.StudentTurnCount} / 外教 {doc.TutorTurnCount} / 教师 {doc.TeacherTurnCount}）"),
                ("课堂能量星", $"{doc.EnergyStars} 颗"),
                ("平均发音得分", avgScore),
                ("语法纠错汇总", $"{doc.GrammarCorrectionCount} 处")
            }));

            List<TutorStudentAnalytics> studentBoard = doc.BuildStudentLeaderboard();
            if (studentBoard.Count > 1)
            {
                body.Add(CreateWordParagraph(w, "分学生随堂口语测评汇总",
                    fontSizeHalfPt: 24, colorHex: "0F172A", bold: true, spaceBefore: 180, spaceAfter: 80));
                body.Add(CreateSummaryTable(w, studentBoard.Select(s =>
                {
                    string sAvg = s.AveragePronunciationScore.HasValue ? $"平均发音 {s.AveragePronunciationScore.Value:F1} 分（{s.PracticeCount} 次）" : "自由对话";
                    return (s.StudentName, $"发言 {s.TurnCount} 轮｜{sAvg}｜语法润色 {s.GrammarMistakeCount} 处");
                })));
            }

            body.Add(CreateWordParagraph(w, "一、师生与外教完整对话转写",
                fontSizeHalfPt: 26, colorHex: "0F172A", bold: true, spaceBefore: 220, spaceAfter: 100));

            foreach (TutorTranscriptTurn turn in doc.Turns)
            {
                ClassroomRole role = turn.ParseClassroomRole();
                string roleColor = role == ClassroomRole.Student
                    ? "1D4ED8"
                    : (role == ClassroomRole.Teacher ? "C2410C" : "0F766E");

                body.Add(CreateWordParagraph(w,
                    $"[{turn.Timestamp:HH:mm:ss}] [{turn.SpeakerLabel}] {turn.Text}",
                    fontSizeHalfPt: 22, colorHex: roleColor, bold: true, spaceBefore: 100, spaceAfter: 40));

                if (!string.IsNullOrWhiteSpace(turn.Translation))
                {
                    body.Add(CreateWordParagraph(w, "译文：" + turn.Translation,
                        fontSizeHalfPt: 20, colorHex: "475569", bold: false, indentLeft: 320, spaceAfter: 40));
                }

                if (turn.PronunciationOverallScore.HasValue)
                {
                    string weakInfo = turn.PronunciationWeakWords != null && turn.PronunciationWeakWords.Count > 0
                        ? $"｜待加强单词：{string.Join("、", turn.PronunciationWeakWords)}"
                        : string.Empty;
                    body.Add(CreateWordParagraph(w,
                        $"发音评测：总分 {turn.PronunciationOverallScore.Value:F0} 分（准确度 {turn.PronunciationAccuracyScore:F0} / 完整度 {turn.PronunciationCompletenessScore:F0} / 流利度 {turn.PronunciationFluencyScore:F0}）{weakInfo}",
                        fontSizeHalfPt: 19, colorHex: "15803D", bold: false, indentLeft: 320, spaceAfter: 40));
                }

                if (turn.GrammarCorrections != null && turn.GrammarCorrections.Count > 0)
                {
                    body.Add(CreateWordParagraph(w, "地道建议：" + turn.GrammarCorrectedText,
                        fontSizeHalfPt: 20, colorHex: "B45309", bold: true, indentLeft: 320, spaceAfter: 30));
                    foreach (TutorTranscriptGrammarItem g in turn.GrammarCorrections)
                    {
                        body.Add(CreateWordParagraph(w,
                            $"• [{g.Category}] {g.Original} → {g.Suggestion}：{g.Explanation}",
                            fontSizeHalfPt: 19, colorHex: "92400E", bold: false, indentLeft: 480, spaceAfter: 30));
                    }
                }
            }

            List<string> weakWords = doc.CollectAllWeakWords();
            if (doc.GrammarCorrectionCount > 0 || weakWords.Count > 0)
            {
                body.Add(CreateWordParagraph(w, "二、课后复习与学情要点",
                    fontSizeHalfPt: 26, colorHex: "0F172A", bold: true, spaceBefore: 240, spaceAfter: 100));

                if (weakWords.Count > 0)
                {
                    body.Add(CreateWordParagraph(w, "发音薄弱词汇总：" + string.Join("、", weakWords),
                        fontSizeHalfPt: 21, colorHex: "BE123C", bold: true, spaceAfter: 60));
                }

                foreach (TutorTranscriptTurn turn in doc.Turns)
                {
                    if (turn.GrammarCorrections == null) continue;
                    foreach (TutorTranscriptGrammarItem g in turn.GrammarCorrections)
                    {
                        body.Add(CreateWordParagraph(w,
                            $"• [{g.Category}] {g.Original} → {g.Suggestion}（{g.Explanation}）",
                            fontSizeHalfPt: 20, colorHex: "334155", bold: false, indentLeft: 240, spaceAfter: 40));
                    }
                }
            }

            body.Add(new XElement(w + "sectPr",
                new XElement(w + "pgSz", new XAttribute(w + "w", "11906"), new XAttribute(w + "h", "16838")),
                new XElement(w + "pgMar",
                    new XAttribute(w + "top", "1134"), new XAttribute(w + "right", "1134"),
                    new XAttribute(w + "bottom", "1134"), new XAttribute(w + "left", "1134"))));

            var xdoc = new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(w + "document",
                    new XAttribute(XNamespace.Xmlns + "w", w.NamespaceName),
                    body));
            return xdoc.ToString(SaveOptions.DisableFormatting);
        }

        private static XElement CreateWordParagraph(
            XNamespace w,
            string text,
            int fontSizeHalfPt = 22,
            string colorHex = "1E293B",
            bool bold = false,
            int indentLeft = 0,
            int spaceBefore = 0,
            int spaceAfter = 60)
        {
            var pPr = new XElement(w + "pPr",
                new XElement(w + "spacing",
                    new XAttribute(w + "before", spaceBefore),
                    new XAttribute(w + "after", spaceAfter),
                    new XAttribute(w + "line", "300"),
                    new XAttribute(w + "lineRule", "auto")));
            if (indentLeft > 0)
                pPr.Add(new XElement(w + "ind", new XAttribute(w + "left", indentLeft)));

            var rPr = new XElement(w + "rPr",
                new XElement(w + "rFonts",
                    new XAttribute(w + "ascii", "Calibri"),
                    new XAttribute(w + "hAnsi", "Calibri"),
                    new XAttribute(w + "eastAsia", "Microsoft YaHei")),
                new XElement(w + "color", new XAttribute(w + "val", colorHex)),
                new XElement(w + "sz", new XAttribute(w + "val", fontSizeHalfPt)),
                new XElement(w + "szCs", new XAttribute(w + "val", fontSizeHalfPt)));
            if (bold) rPr.Add(new XElement(w + "b"));

            return new XElement(w + "p",
                pPr,
                new XElement(w + "r",
                    rPr,
                    new XElement(w + "t",
                        new XAttribute(XNamespace.Xml + "space", "preserve"),
                        SanitizeXmlText(text))));
        }

        private static XElement CreateSummaryTable(XNamespace w, IEnumerable<(string Key, string Value)> rows)
        {
            var tblPr = new XElement(w + "tblPr",
                new XElement(w + "tblW", new XAttribute(w + "w", "9600"), new XAttribute(w + "type", "dxa")),
                new XElement(w + "tblBorders",
                    CreateBorder(w, "top"), CreateBorder(w, "left"), CreateBorder(w, "bottom"),
                    CreateBorder(w, "right"), CreateBorder(w, "insideH"), CreateBorder(w, "insideV")));

            var table = new XElement(w + "tbl", tblPr);
            foreach (var (key, val) in rows)
            {
                var cell1 = new XElement(w + "tc",
                    new XElement(w + "tcPr",
                        new XElement(w + "tcW", new XAttribute(w + "w", "2400"), new XAttribute(w + "type", "dxa")),
                        new XElement(w + "shd", new XAttribute(w + "val", "clear"), new XAttribute(w + "fill", "F1F5F9"))),
                    CreateWordParagraph(w, key, 20, "334155", bold: true, spaceAfter: 40));

                var cell2 = new XElement(w + "tc",
                    new XElement(w + "tcPr",
                        new XElement(w + "tcW", new XAttribute(w + "w", "7200"), new XAttribute(w + "type", "dxa"))),
                    CreateWordParagraph(w, val, 20, "0F172A", bold: false, spaceAfter: 40));

                table.Add(new XElement(w + "tr", cell1, cell2));
            }
            return table;
        }

        private static XElement CreateBorder(XNamespace w, string side)
        {
            return new XElement(w + side,
                new XAttribute(w + "val", "single"),
                new XAttribute(w + "sz", "4"),
                new XAttribute(w + "space", "0"),
                new XAttribute(w + "color", "CBD5E1"));
        }

        private static string SanitizeXmlText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\t' || c == '\n' || c == '\r' || c >= 0x20)
                    sb.Append(c);
            }
            return sb.ToString();
        }
    }
}

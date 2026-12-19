using ClassroomAi.Core.Safety;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class CoursewarePageSnapshot
    {
        public int PageNumber { get; }
        public string Title { get; }
        public string Text { get; }
        public string OutlineSummary { get; }
        public bool HasContent => !string.IsNullOrWhiteSpace(Text);

        public CoursewarePageSnapshot(int pageNumber, string title, string text, string outlineSummary)
        {
            PageNumber = pageNumber;
            Title = title ?? string.Empty;
            Text = text ?? string.Empty;
            OutlineSummary = outlineSummary ?? string.Empty;
        }
    }

    internal sealed class CoursewareSnapshot
    {
        public string DocumentTitle { get; }
        public int ActivePageIndex { get; }
        public IReadOnlyList<CoursewarePageSnapshot> Pages { get; }
        public int ActivePageNumber => Pages.Count == 0 ? 0 : ActivePageIndex + 1;

        public CoursewareSnapshot(string documentTitle, int activePageIndex, IReadOnlyList<CoursewarePageSnapshot> pages)
        {
            DocumentTitle = documentTitle ?? string.Empty;
            Pages = pages ?? Array.Empty<CoursewarePageSnapshot>();
            ActivePageIndex = Pages.Count == 0
                ? 0
                : Math.Max(0, Math.Min(Pages.Count - 1, activePageIndex));
        }
    }

    internal sealed class CoursewareContextResult
    {
        public string ContextText { get; }
        public bool IsOnlineFullDeck { get; }
        public int TotalPageCount { get; }
        public int ActivePageNumber { get; }
        public IReadOnlyList<int> IncludedPageNumbers { get; }
        public bool IncludedOutline { get; }

        public CoursewareContextResult(
            string contextText,
            bool isOnlineFullDeck,
            int totalPageCount,
            int activePageNumber,
            IReadOnlyList<int> includedPageNumbers,
            bool includedOutline)
        {
            ContextText = contextText ?? string.Empty;
            IsOnlineFullDeck = isOnlineFullDeck;
            TotalPageCount = totalPageCount;
            ActivePageNumber = activePageNumber;
            IncludedPageNumbers = includedPageNumbers ?? Array.Empty<int>();
            IncludedOutline = includedOutline;
        }
    }

    /// <summary>
    /// Extracts clean plain text from a whiteboard <see cref="BoardDocument"/> and builds
    /// dual-mode reference context for the AI English Tutor:
    /// - Online large-context LLMs (128K-200K+): full courseware text up to 120,000 characters.
    /// - Offline local LLMs (pure CPU): active slide + on-demand cross-page BM25 / page-number
    ///   retrieval (Top 1-2 pages) + outline only when overview intent is detected.
    /// </summary>
    internal static class CoursewareContextBuilder
    {
        public const int OnlineFullDeckCharacterLimit = 120000;
        public const int OfflineCharacterLimit = 3200;
        private const int OfflineCurrentPageCharLimit = 1400;
        private const int OfflineRelatedPageCharLimit = 900;
        private const int OfflineOutlineCharLimit = 1100;

        private static readonly Regex ExplicitChinesePageRegex = new Regex(
            @"第\s*(\d{1,3})(?:\s*[、,，和与到\-~]\s*(\d{1,3}))?\s*页",
            RegexOptions.Compiled);

        private static readonly Regex ExplicitEnglishPageRegex = new Regex(
            @"\b(?:pages?|slides?|p\.?)\s*(\d{1,3})(?:\s*(?:and|,|&|-|to)\s*(\d{1,3}))?\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly string[] ChineseOverviewKeywords =
        {
            "目录", "大纲", "总览", "概览", "概要", "一共", "几页", "多少页",
            "整份课件", "整个课件", "全课件", "所有页", "每页", "讲了什么", "主要内容", "总结课件", "课件总结"
        };

        private static readonly Regex EnglishOverviewRegex = new Regex(
            @"\b(?:outline|overview|table\s+of\s+contents|all\s+(?:pages|slides)|whole\s+(?:courseware|deck|presentation|lesson)|how\s+many\s+(?:pages|slides)|what\s+topics|summarize\s+the\s+(?:courseware|slides|deck|lesson))\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex EnglishWordRegex = new Regex(
            @"[A-Za-z][A-Za-z0-9'\-]{1,}",
            RegexOptions.Compiled);

        private static readonly HashSet<string> EnglishStopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "the", "and", "for", "are", "but", "not", "you", "all", "can", "had", "her", "was", "one",
            "our", "out", "day", "get", "has", "him", "his", "how", "man", "new", "now", "old", "see",
            "two", "way", "who", "did", "its", "let", "put", "say", "she", "too", "use", "that", "with",
            "have", "this", "will", "your", "from", "they", "know", "want", "been", "good", "much",
            "some", "time", "very", "when", "come", "here", "just", "like", "long", "make", "many",
            "more", "only", "over", "such", "take", "than", "them", "well", "were", "what", "about",
            "please", "help", "tell", "explain", "page", "pages", "slide", "slides", "courseware",
            "lesson", "english", "chinese", "emma", "teacher", "student", "class", "question"
        };

        public static CoursewareSnapshot ExtractSnapshot(
            BoardDocument document,
            int activePageIndex,
            IReadOnlyDictionary<string, string> imageOcrCache = null)
        {
            if (document == null || document.Pages == null || document.Pages.Count == 0)
                return new CoursewareSnapshot(document?.Title ?? string.Empty, 0, Array.Empty<CoursewarePageSnapshot>());

            string docTitle = K12ContentGuard.SanitizeSafeTopic(document.Title, "Classroom Courseware");
            var pageSnapshots = new List<CoursewarePageSnapshot>(document.Pages.Count);

            for (int i = 0; i < document.Pages.Count; i++)
            {
                BoardPage page = document.Pages[i];
                int pageNumber = i + 1;
                string rawPageTitle = (page?.Title ?? string.Empty).Trim();
                string safePageTitle = K12ContentGuard.ContainsSensitiveContent(rawPageTitle)
                    ? $"Page {pageNumber}"
                    : (rawPageTitle.Length > 0 ? rawPageTitle : $"Page {pageNumber}");

                List<string> lines = ExtractPageLines(page, imageOcrCache);
                string pageText = string.Join("\n", lines);
                string summary = BuildOutlineSummary(safePageTitle, lines);
                pageSnapshots.Add(new CoursewarePageSnapshot(pageNumber, safePageTitle, pageText, summary));
            }

            return new CoursewareSnapshot(docTitle, activePageIndex, pageSnapshots);
        }

        public static CoursewareContextResult BuildContext(
            CoursewareSnapshot snapshot,
            string studentQuery,
            bool isOnlineModel)
        {
            if (snapshot == null || snapshot.Pages == null || snapshot.Pages.Count == 0)
                return new CoursewareContextResult(string.Empty, isOnlineModel, 0, 0, Array.Empty<int>(), false);

            return isOnlineModel
                ? BuildOnlineFullDeckContext(snapshot, studentQuery)
                : BuildOfflineAdaptiveContext(snapshot, studentQuery);
        }

        private static CoursewareContextResult BuildOnlineFullDeckContext(
            CoursewareSnapshot snapshot,
            string studentQuery)
        {
            var sb = new StringBuilder();
            var includedPages = new List<int>(snapshot.Pages.Count);
            sb.Append("Courseware Title: ").Append(snapshot.DocumentTitle)
              .Append(" | Total Pages: ").Append(snapshot.Pages.Count)
              .Append(" | Current Active Slide: Page ").Append(snapshot.ActivePageNumber)
              .AppendLine();

            bool truncated = false;
            for (int i = 0; i < snapshot.Pages.Count; i++)
            {
                CoursewarePageSnapshot page = snapshot.Pages[i];
                if (!page.HasContent && i != snapshot.ActivePageIndex)
                    continue;

                string block = FormatPageBlock(page, isCurrent: i == snapshot.ActivePageIndex, maxChars: 0);
                if (sb.Length + block.Length + 2 > OnlineFullDeckCharacterLimit)
                {
                    truncated = true;
                    break;
                }

                sb.AppendLine().Append(block);
                includedPages.Add(page.PageNumber);
            }

            if (!truncated)
            {
                return new CoursewareContextResult(
                    sb.ToString().Trim(),
                    isOnlineFullDeck: true,
                    totalPageCount: snapshot.Pages.Count,
                    activePageNumber: snapshot.ActivePageNumber,
                    includedPageNumbers: includedPages,
                    includedOutline: false);
            }

            // Extreme mega-deck fallback (> 120,000 chars): outline + active page + Top 12 relevant pages
            return BuildRetrievedContext(
                snapshot,
                studentQuery,
                isOnlineFullDeck: false,
                totalCharLimit: OnlineFullDeckCharacterLimit,
                currentPageCharLimit: 12000,
                relatedPageCharLimit: 8000,
                outlineCharLimit: 12000,
                maxRelatedPages: 12,
                includeOutline: true,
                minRelevanceScore: 0.01);
        }

        private static CoursewareContextResult BuildOfflineAdaptiveContext(
            CoursewareSnapshot snapshot,
            string studentQuery)
        {
            CoursewarePageSnapshot activePage = snapshot.Pages[snapshot.ActivePageIndex];
            bool includeOutline = IsOverviewQuery(studentQuery) || !activePage.HasContent;

            return BuildRetrievedContext(
                snapshot,
                studentQuery,
                isOnlineFullDeck: false,
                totalCharLimit: OfflineCharacterLimit,
                currentPageCharLimit: OfflineCurrentPageCharLimit,
                relatedPageCharLimit: OfflineRelatedPageCharLimit,
                outlineCharLimit: OfflineOutlineCharLimit,
                maxRelatedPages: 2,
                includeOutline: includeOutline,
                minRelevanceScore: 1.5);
        }

        private static CoursewareContextResult BuildRetrievedContext(
            CoursewareSnapshot snapshot,
            string studentQuery,
            bool isOnlineFullDeck,
            int totalCharLimit,
            int currentPageCharLimit,
            int relatedPageCharLimit,
            int outlineCharLimit,
            int maxRelatedPages,
            bool includeOutline,
            double minRelevanceScore)
        {
            var sb = new StringBuilder();
            var includedPages = new List<int>();
            int activeIdx = snapshot.ActivePageIndex;
            CoursewarePageSnapshot activePage = snapshot.Pages[activeIdx];

            sb.Append("Courseware Title: ").Append(snapshot.DocumentTitle)
              .Append(" | Total Pages: ").Append(snapshot.Pages.Count)
              .Append(" | Current Active Slide: Page ").Append(activePage.PageNumber)
              .AppendLine();

            // 1. Always place Current Active Page first so it never gets cut off
            if (activePage.HasContent)
            {
                string currentBlock = FormatPageBlock(activePage, isCurrent: true, maxChars: currentPageCharLimit);
                sb.AppendLine().Append(currentBlock);
                includedPages.Add(activePage.PageNumber);
            }

            // 2. Explicit page references (e.g., "第18页", "page 18", "P18") + BM25 cross-page retrieval
            var selectedIndices = new List<int>();
            var explicitPages = ExtractExplicitPageNumbers(studentQuery, snapshot.Pages.Count);
            foreach (int pageNum in explicitPages)
            {
                int idx = pageNum - 1;
                if (idx != activeIdx && !selectedIndices.Contains(idx) && snapshot.Pages[idx].HasContent)
                {
                    selectedIndices.Add(idx);
                    if (selectedIndices.Count >= maxRelatedPages) break;
                }
            }

            if (selectedIndices.Count < maxRelatedPages)
            {
                List<(int Index, double Score)> ranked = RankPagesByQuery(snapshot, studentQuery, activeIdx, selectedIndices);
                foreach (var hit in ranked)
                {
                    if (hit.Score < minRelevanceScore) break;
                    selectedIndices.Add(hit.Index);
                    if (selectedIndices.Count >= maxRelatedPages) break;
                }
            }

            foreach (int idx in selectedIndices)
            {
                int remaining = totalCharLimit - sb.Length - 2;
                if (remaining < 120) break;
                int pageCap = Math.Min(relatedPageCharLimit, remaining);
                string block = FormatPageBlock(snapshot.Pages[idx], isCurrent: false, maxChars: pageCap);
                sb.AppendLine().Append(block);
                includedPages.Add(snapshot.Pages[idx].PageNumber);
            }

            // 3. Compact multi-page outline only when overview intent is detected (or active slide is blank)
            bool actuallyIncludedOutline = false;
            if (includeOutline && snapshot.Pages.Count > 1)
            {
                int remaining = totalCharLimit - sb.Length - 2;
                int budget = Math.Min(outlineCharLimit, remaining);
                if (budget >= 100)
                {
                    string outline = BuildOutlineBlock(snapshot, budget);
                    if (!string.IsNullOrWhiteSpace(outline))
                    {
                        sb.AppendLine().Append(outline);
                        actuallyIncludedOutline = true;
                    }
                }
            }

            return new CoursewareContextResult(
                sb.ToString().Trim(),
                isOnlineFullDeck,
                snapshot.Pages.Count,
                activePage.PageNumber,
                includedPages,
                actuallyIncludedOutline);
        }

        internal static bool IsOverviewQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return false;
            for (int i = 0; i < ChineseOverviewKeywords.Length; i++)
            {
                if (query.IndexOf(ChineseOverviewKeywords[i], StringComparison.Ordinal) >= 0)
                    return true;
            }
            return EnglishOverviewRegex.IsMatch(query);
        }

        internal static IReadOnlyList<int> ExtractExplicitPageNumbers(string query, int maxPageNumber)
        {
            var results = new List<int>();
            if (string.IsNullOrWhiteSpace(query) || maxPageNumber <= 0) return results;

            void TryAdd(string groupValue)
            {
                if (int.TryParse(groupValue, out int num) && num >= 1 && num <= maxPageNumber && !results.Contains(num))
                    results.Add(num);
            }

            foreach (Match m in ExplicitChinesePageRegex.Matches(query))
            {
                TryAdd(m.Groups[1].Value);
                if (m.Groups[2].Success) TryAdd(m.Groups[2].Value);
            }
            foreach (Match m in ExplicitEnglishPageRegex.Matches(query))
            {
                TryAdd(m.Groups[1].Value);
                if (m.Groups[2].Success) TryAdd(m.Groups[2].Value);
            }
            return results;
        }

        private static List<(int Index, double Score)> RankPagesByQuery(
            CoursewareSnapshot snapshot,
            string query,
            int activeIdx,
            List<int> alreadySelected)
        {
            var queryTerms = TokenizeForSearch(query);
            if (queryTerms.Count == 0)
                return new List<(int, double)>();

            int docCount = snapshot.Pages.Count;
            var docTermCounts = new Dictionary<string, int>[docCount];
            var docLengths = new int[docCount];
            var df = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            double totalLen = 0;
            int nonEmptyDocs = 0;

            for (int i = 0; i < docCount; i++)
            {
                CoursewarePageSnapshot page = snapshot.Pages[i];
                if (!page.HasContent) continue;
                var tokens = TokenizeForSearch(page.Title + " " + page.Text);
                var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (string t in tokens)
                {
                    counts.TryGetValue(t, out int c);
                    counts[t] = c + 1;
                }
                docTermCounts[i] = counts;
                docLengths[i] = tokens.Count;
                totalLen += tokens.Count;
                nonEmptyDocs++;

                foreach (string uniqueTerm in counts.Keys)
                {
                    df.TryGetValue(uniqueTerm, out int d);
                    df[uniqueTerm] = d + 1;
                }
            }

            if (nonEmptyDocs == 0)
                return new List<(int, double)>();

            double avgDocLen = Math.Max(1.0, totalLen / nonEmptyDocs);
            const double k1 = 1.2;
            const double b = 0.75;
            var uniqueQueryTerms = new HashSet<string>(queryTerms, StringComparer.OrdinalIgnoreCase);
            var scored = new List<(int Index, double Score)>();

            for (int i = 0; i < docCount; i++)
            {
                if (i == activeIdx || alreadySelected.Contains(i) || docTermCounts[i] == null)
                    continue;

                double score = 0.0;
                Dictionary<string, int> counts = docTermCounts[i];
                int dl = docLengths[i];

                foreach (string term in uniqueQueryTerms)
                {
                    if (!counts.TryGetValue(term, out int tf) || tf <= 0)
                        continue;
                    df.TryGetValue(term, out int termDf);
                    double idf = Math.Log(1.0 + (nonEmptyDocs - termDf + 0.5) / (termDf + 0.5));
                    double denom = tf + k1 * (1.0 - b + b * (dl / avgDocLen));
                    double weight = term.Length >= 2 ? 1.0 : 0.45;
                    score += weight * idf * ((tf * (k1 + 1.0)) / Math.Max(0.001, denom));
                }

                if (score > 0.0)
                    scored.Add((i, score));
            }

            scored.Sort((x, y) => y.Score.CompareTo(x.Score));
            return scored;
        }

        private static List<string> TokenizeForSearch(string text)
        {
            var tokens = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return tokens;

            foreach (Match m in EnglishWordRegex.Matches(text))
            {
                string word = m.Value.ToLowerInvariant();
                if (word.Length >= 2 && !EnglishStopWords.Contains(word))
                    tokens.Add(word);
            }

            // Chinese bigrams (high precision) + unigrams (recall for single-char concepts)
            var cjkRun = new StringBuilder();
            void FlushCjk()
            {
                if (cjkRun.Length == 0) return;
                string s = cjkRun.ToString();
                for (int i = 0; i < s.Length; i++)
                {
                    if (i + 1 < s.Length)
                        tokens.Add(s.Substring(i, 2));
                    else if (s.Length == 1)
                        tokens.Add(s);
                }
                cjkRun.Clear();
            }

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch >= '\u4E00' && ch <= '\u9FFF')
                    cjkRun.Append(ch);
                else
                    FlushCjk();
            }
            FlushCjk();
            return tokens;
        }

        private static string FormatPageBlock(CoursewarePageSnapshot page, bool isCurrent, int maxChars)
        {
            string header = isCurrent
                ? $"[Page {page.PageNumber} (Current Active Slide): {page.Title}]"
                : $"[Page {page.PageNumber}: {page.Title}]";

            string body = page.HasContent ? page.Text : "(No text content on this slide)";
            if (maxChars > 0)
            {
                int bodyBudget = Math.Max(40, maxChars - header.Length - 2);
                if (body.Length > bodyBudget)
                    body = body.Substring(0, bodyBudget).TrimEnd() + "...";
            }

            return header + "\n" + body;
        }

        private static string BuildOutlineBlock(CoursewareSnapshot snapshot, int maxChars)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[Courseware Outline ({snapshot.Pages.Count} pages)]");
            for (int i = 0; i < snapshot.Pages.Count; i++)
            {
                CoursewarePageSnapshot page = snapshot.Pages[i];
                string marker = i == snapshot.ActivePageIndex ? " *" : string.Empty;
                string entry = $"P{page.PageNumber}{marker}: {page.OutlineSummary}";
                if (sb.Length + entry.Length + 2 > maxChars)
                {
                    sb.Append($"... ({snapshot.Pages.Count - i} more pages)");
                    break;
                }
                sb.AppendLine(entry);
            }
            return sb.ToString().TrimEnd();
        }

        private static string BuildOutlineSummary(string pageTitle, List<string> lines)
        {
            string title = (pageTitle ?? string.Empty).Trim();
            string firstLine = lines.FirstOrDefault(l =>
                !string.IsNullOrWhiteSpace(l) &&
                !string.Equals(l.Trim(), title, StringComparison.OrdinalIgnoreCase));

            string combined = string.IsNullOrEmpty(firstLine)
                ? title
                : (string.IsNullOrEmpty(title) || title.StartsWith("Page ", StringComparison.OrdinalIgnoreCase) || title.StartsWith("页面 ", StringComparison.Ordinal)
                    ? firstLine
                    : $"{title} - {firstLine}");

            combined = NormalizeInline(combined);
            return combined.Length <= 64 ? combined : combined.Substring(0, 61).TrimEnd() + "...";
        }

        private static List<string> ExtractPageLines(BoardPage page, IReadOnlyDictionary<string, string> imageOcrCache)
        {
            var lines = new List<string>();
            if (page == null) return lines;

            void AddSafeLine(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                string[] subLines = raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                foreach (string sub in subLines)
                {
                    string cleaned = NormalizeInline(sub);
                    if (cleaned.Length == 0) continue;
                    if (K12ContentGuard.ContainsSensitiveContent(cleaned)) continue;
                    lines.Add(cleaned);
                }
            }

            if (page.Elements != null)
            {
                var ordered = page.Elements
                    .Where(e => e != null)
                    .OrderBy(e => Math.Round(e.Top / 24.0))
                    .ThenBy(e => e.Left);

                foreach (BoardElement el in ordered)
                {
                    switch (el.Type)
                    {
                        case BoardElementType.Text:
                        case BoardElementType.Rectangle:
                        case BoardElementType.Ellipse:
                        case BoardElementType.Vector:
                            AddSafeLine(el.RichText != null ? el.RichText.PlainText : el.Content);
                            break;

                        case BoardElementType.Table:
                            if (el.Table?.Cells != null && el.Table.Rows > 0 && el.Table.Columns > 0)
                            {
                                for (int r = 0; r < el.Table.Rows; r++)
                                {
                                    var rowVals = new List<string>();
                                    for (int c = 0; c < el.Table.Columns; c++)
                                    {
                                        int idx = r * el.Table.Columns + c;
                                        if (idx >= el.Table.Cells.Count) break;
                                        string cell = NormalizeInline(el.Table.Cells[idx]?.Text);
                                        if (cell.Length > 0) rowVals.Add(cell);
                                    }
                                    if (rowVals.Count > 0)
                                        AddSafeLine("Table: " + string.Join(" | ", rowVals));
                                }
                            }
                            break;

                        case BoardElementType.MindMap:
                            if (el.MindMap?.Nodes != null && el.MindMap.Nodes.Count > 0)
                            {
                                var nodeTexts = el.MindMap.Nodes
                                    .Select(n => NormalizeInline(n?.Text))
                                    .Where(t => t.Length > 0)
                                    .ToArray();
                                if (nodeTexts.Length > 0)
                                    AddSafeLine("MindMap: " + string.Join(" -> ", nodeTexts));
                            }
                            break;

                        case BoardElementType.Formula:
                            if (!string.IsNullOrWhiteSpace(el.Content))
                                AddSafeLine("Formula: " + el.Content);
                            break;

                        case BoardElementType.FunctionGraph:
                            if (!string.IsNullOrWhiteSpace(el.FunctionGraph?.Expression))
                                AddSafeLine("Function Graph: y = " + el.FunctionGraph.Expression);
                            break;

                        case BoardElementType.Image:
                            if (imageOcrCache != null && !string.IsNullOrWhiteSpace(el.AssetId))
                            {
                                PictureSettings pic = el.Picture;
                                string cropKey = pic == null
                                    ? "full"
                                    : $"{pic.X:F3},{pic.Y:F3},{pic.Width:F3},{pic.Height:F3}";
                                if (imageOcrCache.TryGetValue(el.AssetId + "|" + cropKey, out string ocr) &&
                                    !string.IsNullOrWhiteSpace(ocr))
                                {
                                    AddSafeLine("[Image OCR] " + ocr);
                                }
                            }
                            break;

                        default:
                            if (!string.IsNullOrWhiteSpace(el.Chart?.Title))
                                AddSafeLine("Chart: " + el.Chart.Title);
                            else if (!string.IsNullOrWhiteSpace(el.Content))
                                AddSafeLine(el.Content);
                            break;
                    }
                }
            }

            if (page.EnglishPractice?.Words != null && page.EnglishPractice.Words.Count > 0)
            {
                var vocab = page.EnglishPractice.Words
                    .Where(w => w != null && !string.IsNullOrWhiteSpace(w.Word))
                    .Select(w => string.IsNullOrWhiteSpace(w.Translation) ? w.Word : $"{w.Word} ({w.Translation})");
                AddSafeLine("Vocabulary: " + string.Join(", ", vocab));
            }

            if (page.PoemPractice?.Lines != null && page.PoemPractice.Lines.Count > 0)
            {
                AddSafeLine($"Poem: {page.PoemPractice.Title} ({page.PoemPractice.Author}) - " +
                            string.Join(" ", page.PoemPractice.Lines));
            }

            if (page.MatchActivity?.Pairs != null && page.MatchActivity.Pairs.Count > 0)
            {
                var pairs = page.MatchActivity.Pairs
                    .Where(p => p != null && (!string.IsNullOrWhiteSpace(p.Prompt) || !string.IsNullOrWhiteSpace(p.Answer)))
                    .Select(p => $"{p.Prompt} = {p.Answer}");
                AddSafeLine("Match Activity: " + string.Join("; ", pairs));
            }

            if (page.ChoiceActivity?.Questions != null && page.ChoiceActivity.Questions.Count > 0)
            {
                foreach (BoardChoiceQuestion q in page.ChoiceActivity.Questions)
                {
                    if (q == null || string.IsNullOrWhiteSpace(q.Prompt)) continue;
                    string opts = q.Options == null
                        ? string.Empty
                        : " [" + string.Join(" / ", q.Options.Where(o => o != null && !string.IsNullOrWhiteSpace(o.Text)).Select(o => o.Text)) + "]";
                    AddSafeLine("Quiz: " + q.Prompt + opts);
                }
            }

            if (page.Exercises != null)
            {
                foreach (BoardExercise ex in page.Exercises)
                {
                    if (ex == null || ex.Items == null || ex.Items.Count == 0) continue;
                    var items = ex.Items
                        .Where(it => it != null && !string.IsNullOrWhiteSpace(it.Prompt))
                        .Select(it => string.IsNullOrWhiteSpace(it.Answer) ? it.Prompt : $"{it.Prompt} ({it.Answer})");
                    AddSafeLine($"Exercise ({ex.Title}): " + string.Join("; ", items));
                }
            }

            return lines;
        }

        private static string NormalizeInline(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string s = text.Replace("\r", " ").Replace("\n", " ").Replace('\t', ' ').Trim();
            while (s.Contains("  "))
                s = s.Replace("  ", " ");
            return s;
        }
    }
}

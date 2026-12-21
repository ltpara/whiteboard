using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Translation;
using ClassroomAi.Llm;
using ClassroomAi.Onnx;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private sealed record TutorHistoryTurn(string Role, string Text);

    private sealed record TutorCase(string Id, string Group, string Source, string[] Answers,
        string Context = "", bool Exact = true, string Direction = null, string[] Forbidden = null,
        string Kind = null, string Difficulty = null, string Topic = null, string Reference = null,
        TutorHistoryTurn[] History = null, bool NoChinese = false, int MinChars = 0);

    private static async Task<int> EvaluateTutorAsync(string directory, string input, string output)
    {
        var cases = File.ReadLines(input).Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => JsonSerializer.Deserialize<TutorCase>(x)).ToArray();
        True(cases.Length > 0 && cases.Select(c => c.Id).Distinct().Count() == cases.Length, "Expected unique case IDs.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        using var writer = new StreamWriter(output, false, new UTF8Encoding(false)) { AutoFlush = true };
        using var tutor = new LocalEnglishTutorService(new LocalTutorOptions(directory, numberOfThreads: 4, contextSize: 4096));
        await tutor.WarmUpAsync(CancellationToken.None);
        using var trace = new StringWriter();
        using var listener = new TextWriterTraceListener(trace);
        Trace.Listeners.Add(listener);
        int failed = 0;
        try
        {
            foreach (var c in cases)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                string kind = string.IsNullOrWhiteSpace(c.Kind) ? (c.Direction == null ? "grammar" : "translation") : c.Kind.ToLowerInvariant();
                string actual = "", issue = "";
                GrammarFeedbackResult grammar = null;
                IReadOnlyList<string> hints = null;
                trace.GetStringBuilder().Clear();
                var sw = Stopwatch.StartNew();
                try
                {
                    if (kind == "grammar")
                    {
                        var req = new GrammarFeedbackRequest(c.Source, c.Context ?? "");
                        grammar = await tutor.ReviewAsync(req, timeout.Token);
                        actual = grammar.CorrectedText;
                        if (grammar.SessionId != req.SessionId || grammar.TurnId != req.TurnId || grammar.OriginalText != c.Source ||
                            GrammarCorrectionValidator.KeepMatchingRanges(c.Source, grammar.Corrections).Count != grammar.Corrections.Count ||
                            GrammarCorrectionValidator.Apply(c.Source, grammar.Corrections) != actual) issue = "RANGES_OR_ID";
                        else if (trace.ToString().Contains("Local grammar fallback:")) issue = "FALLBACK";
                        else if (!c.Answers.Any(a => c.Exact ? a == actual : actual.Contains(a, StringComparison.OrdinalIgnoreCase)))
                            issue = c.Answers.Contains(c.Source) ? "FALSE_POSITIVE" : actual == c.Source ? "MISS" : "WRONG_FIX";
                    }
                    else if (kind == "translation")
                    {
                        var req = new TranslationRequest(c.Source, Enum.Parse<TranslationDirection>(c.Direction), revision: 5);
                        var result = await tutor.TranslateAsync(req, timeout.Token);
                        actual = result.TranslatedText;
                        if (result.SessionId != req.SessionId || result.TurnId != req.TurnId || result.Revision != req.Revision) issue = "ID";
                        else if (!ValidateTranslationOutput(actual, req.Direction, out string reason)) issue = reason;
                        else if (c.Answers != null && c.Answers.Length > 0 && !HasKeyHints(actual, c.Answers)) issue = "MISSING_HINT";
                        else if (c.Forbidden?.Any(f => actual.Contains(f, StringComparison.OrdinalIgnoreCase)) == true) issue = "FORBIDDEN";
                        else if (!c.Source.Where(char.IsControl).SequenceEqual(actual.Where(char.IsControl))) issue = "LAYOUT";
                    }
                    else if (kind == "chat")
                    {
                        var diff = string.IsNullOrWhiteSpace(c.Difficulty) ? TutorDifficultyLevel.Intermediate : Enum.Parse<TutorDifficultyLevel>(c.Difficulty, true);
                        var now = DateTimeOffset.UtcNow;
                        var hist = (c.History ?? Array.Empty<TutorHistoryTurn>())
                            .Select((t, i) => new ConversationMessage(Enum.Parse<ClassroomRole>(t.Role, true), t.Text, now.AddMinutes(i - 10)))
                            .ToArray();
                        var req = new TutorRequest(c.Source, c.Topic ?? "K12 English Class", hist,
                            difficulty: diff, tutorName: "Emma", referenceContext: c.Reference);
                        var reply = await tutor.ReplyAsync(req, timeout.Token);
                        actual = reply.Text ?? "";
                        if (reply.SessionId != req.SessionId || reply.TurnId != req.TurnId) issue = "ID";
                        else if (string.IsNullOrWhiteSpace(actual)) issue = "EMPTY";
                        else if (c.MinChars > 0 && actual.Length < c.MinChars) issue = "TOO_SHORT";
                        else if (c.NoChinese && TranslationTextCleaner.ContainsCjkCharacters(actual)) issue = "CHINESE_LEAK";
                        else if (c.Answers != null && c.Answers.Length > 0 && !HasKeyHints(actual, c.Answers)) issue = "MISSING_HINT";
                        else if (c.Forbidden?.Any(f => actual.Contains(f, StringComparison.OrdinalIgnoreCase)) == true) issue = "FORBIDDEN";
                    }
                    else if (kind == "hints")
                    {
                        var diff = string.IsNullOrWhiteSpace(c.Difficulty) ? TutorDifficultyLevel.Intermediate : Enum.Parse<TutorDifficultyLevel>(c.Difficulty, true);
                        var req = new ReplyHintRequest(c.Source, c.Context ?? "", c.Topic ?? "K12 English Class", diff);
                        hints = await tutor.SuggestRepliesAsync(req, timeout.Token);
                        actual = string.Join(" || ", hints);
                        if (hints.Count != 3) issue = "HINT_COUNT_" + hints.Count;
                        else if (hints.Any(h => string.IsNullOrWhiteSpace(h) || h.Trim().EndsWith("?"))) issue = "HINT_QUESTION_OR_EMPTY";
                        else if (hints.Any(TranslationTextCleaner.ContainsCjkCharacters)) issue = "CHINESE_LEAK";
                        else if (hints.Select(h => h.Trim().ToLowerInvariant()).Distinct().Count() < 3) issue = "DUPLICATE_HINTS";
                        else if (c.Answers != null && c.Answers.Length > 0 && !HasKeyHints(actual, c.Answers)) issue = "MISSING_HINT";
                    }
                    else
                    {
                        issue = "UNKNOWN_KIND_" + kind;
                    }
                }
                catch (Exception e) { issue = e.GetType().Name + ": " + e.Message; }
                sw.Stop();
                bool pass = issue.Length == 0;
                if (!pass) failed++;
                writer.WriteLine(JsonSerializer.Serialize(new { c.Id, kind, c.Group, c.Source, c.Context, c.Direction, c.Answers, c.Reference, actual, pass, issue,
                    elapsedMs = sw.ElapsedMilliseconds, edits = grammar?.Corrections, hints, diagnostics = trace.ToString().Trim() }));
                string preview = actual.Replace("\r", " ").Replace("\n", " ");
                if (preview.Length > 120) preview = preview.Substring(0, 120) + "...";
                Console.WriteLine($"{c.Id} [{kind}] {(pass ? "PASS" : issue)} {sw.ElapsedMilliseconds}ms {preview}");
            }
        }
        finally { Trace.Listeners.Remove(listener); }
        Console.WriteLine($"Tutor evaluation: {cases.Length - failed}/{cases.Length}");
        return failed == 0 ? 0 : 1;
    }

    private static async Task<int> EvaluateTranslatorAsync(string directory, string input, string output, bool useMarian = false)
    {
        var cases = File.ReadLines(input).Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => JsonSerializer.Deserialize<TutorCase>(x)).ToArray();
        True(cases.Length > 0 && cases.Select(c => c.Id).Distinct().Count() == cases.Length, "Expected unique case IDs.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        using var writer = new StreamWriter(output, false, new UTF8Encoding(false)) { AutoFlush = true };

        ITranslationService service;
        IDisposable disposable;
        if (useMarian)
        {
            var marian = new MarianTranslationService(new MarianTranslationOptions(directory));
            service = marian;
            disposable = marian;
        }
        else
        {
            var hunyuan = new LocalHunyuanTranslationService(directory, numberOfThreads: 4);
            service = hunyuan;
            disposable = hunyuan;
        }

        int failed = 0;
        using (disposable)
        {
            foreach (var c in cases)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                string actual = "", issue = "";
                var sw = Stopwatch.StartNew();
                try
                {
                    var req = new TranslationRequest(c.Source, Enum.Parse<TranslationDirection>(c.Direction), revision: 5);
                    var result = await service.TranslateAsync(req, timeout.Token);
                    actual = result.TranslatedText;
                    if (result.SessionId != req.SessionId || result.TurnId != req.TurnId || result.Revision != req.Revision) issue = "ID";
                    else if (!ValidateTranslationOutput(actual, req.Direction, out string reason)) issue = reason;
                    else if (c.Answers != null && c.Answers.Length > 0 && !HasKeyHints(actual, c.Answers)) issue = "MISSING_HINT";
                    else if (c.Forbidden?.Any(f => actual.Contains(f, StringComparison.OrdinalIgnoreCase)) == true) issue = "FORBIDDEN";
                    else if (!c.Source.Where(char.IsControl).SequenceEqual(actual.Where(char.IsControl))) issue = "LAYOUT";
                }
                catch (Exception e) { issue = e.GetType().Name + ": " + e.Message; }
                sw.Stop();
                bool pass = issue.Length == 0;
                if (!pass) failed++;
                writer.WriteLine(JsonSerializer.Serialize(new { c.Id, kind = "translation", c.Group, c.Source, c.Direction, c.Answers, c.Reference, actual, pass, issue,
                    elapsedMs = sw.ElapsedMilliseconds }));
                string preview = actual.Replace("\r", " ").Replace("\n", " ");
                if (preview.Length > 120) preview = preview.Substring(0, 120) + "...";
                Console.WriteLine($"{c.Id} [{(useMarian ? "marian" : "hy-mt")}] {(pass ? "PASS" : issue)} {sw.ElapsedMilliseconds}ms {preview}");
            }
        }
        Console.WriteLine($"Translator evaluation ({(useMarian ? "Marian" : "HY-MT1.5")}): {cases.Length - failed}/{cases.Length}");
        return failed == 0 ? 0 : 1;
    }

    private static bool HasKeyHints(string text, string[] groups) => groups.All(group =>
        group.Split('|').Any(hint => text.Contains(hint, StringComparison.OrdinalIgnoreCase)));
}

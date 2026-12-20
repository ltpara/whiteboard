using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Llm;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static async Task RunGrammarAuditAsync(string modelDirectory, string reportPath)
    {
        var strict = new RuleBasedGrammarFeedbackService(GrammarRuleMode.StrictHighPrecision);
        var full = new RuleBasedGrammarFeedbackService(GrammarRuleMode.Full);
        using var tutor = new LocalEnglishTutorService(new LocalTutorOptions(modelDirectory, numberOfThreads: 4, contextSize: 2048));
        await tutor.WarmUpAsync(CancellationToken.None);
        string model = Path.GetFileName(LocalEnglishTutorService.FindModelFile(modelDirectory));
        Console.WriteLine("Loaded " + model);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
        using var writer = new StreamWriter(reportPath, false, new UTF8Encoding(true)) { AutoFlush = true };
        writer.WriteLine("Model,Suite,Source,ExpectError,Expected,Strict,Full,Probability,Token,Actual,Count,ElapsedMs,Result,Fallback,Diagnostics");
        using var trace = new StringWriter();
        using var listener = new TextWriterTraceListener(trace);
        Trace.Listeners.Add(listener);
        int total = 0, failed = 0, fallbacks = 0, misses = 0, falsePositives = 0;
        try
        {
            foreach (var sample in AuditSamples())
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                var request = new GrammarFeedbackRequest(sample.Source, "");
                var strictResult = await strict.ReviewAsync(request, timeout.Token);
                var fullResult = await full.ReviewAsync(request, timeout.Token);
                var probe = await tutor.ProbeSpokenGrammarLogitAsync(sample.Source, "", timeout.Token);
                trace.GetStringBuilder().Clear();
                var result = await tutor.ReviewAsync(request, timeout.Token);
                True(result.SessionId == request.SessionId && result.TurnId == request.TurnId &&
                    result.OriginalText == sample.Source && result.CorrectedText == GrammarCorrectionValidator.Apply(sample.Source, result.Corrections),
                    "The model returned inconsistent source ranges or turn identifiers.");
                string raw = trace.ToString().Trim();
                bool fallback = raw.Contains("Local grammar fallback:");
                if (fallback) fallbacks++;
                bool hit = result.Corrections.Count > 0 && result.CorrectedText != sample.Source;
                bool matches = sample.Stage is "local" or "pairs" ? result.CorrectedText == sample.AcceptableSubstrings[0] :
                    sample.AcceptableSubstrings.Any(x => result.CorrectedText.Contains(x, StringComparison.OrdinalIgnoreCase));
                string status = sample.ExpectError ? (!hit ? "MISS" : matches ? "PASS" : "WRONG_FIX") : hit ? "FALSE_POSITIVE" : "PASS";
                if (status == "FALSE_POSITIVE") falsePositives++;
                if (status == "MISS") misses++;
                if (status != "PASS") failed++;
                total++;
                writer.WriteLine(string.Join(",", new[] { model, sample.Stage, sample.Source, sample.ExpectError.ToString(),
                    string.Join(" | ", sample.AcceptableSubstrings), strictResult.CorrectedText, fullResult.CorrectedText,
                    probe.ErrorProbability.ToString("F6", CultureInfo.InvariantCulture), probe.TopToken, result.CorrectedText,
                    result.Corrections.Count.ToString(), result.Elapsed.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture),
                    status, fallback.ToString(), raw }.Select(s => "\"" + s.Replace("\"", "\"\"") + "\"")));
                Console.WriteLine($"{total} {status} {sample.Source} -> {result.CorrectedText} ({result.Elapsed.TotalMilliseconds:F0}ms)");
            }
        }
        finally { Trace.Listeners.Remove(listener); }
        Console.WriteLine($"Grammar audit total={total} failed={failed} misses={misses} false_positives={falsePositives} fallbacks={fallbacks}");
        True(fallbacks == 0 && failed == 0, "Review the grammar audit report for mismatches or inference failures.");
    }

    private static IEnumerable<K12GrammarAuditCase> AuditSamples()
    {
        foreach (var pair in new[] {
            ("There are a hundred children in our school.", "There are a hundred children in our school."),
            ("I need study time.", "I need study time."),
            ("There are a dozen eggs in the box.", "There are a dozen eggs in the box."),
            ("I need dance lessons.", "I need dance lessons."),
            ("There are a cat here.", "There is a cat here."),
            ("She needs buy a book.", "She needs to buy a book."),
            ("We need to study tonight.", "We need to study tonight."),
            ("They are used to make paper.", "They are used to make paper."),
            ("He doesn't like tea.", "He doesn't like tea."),
            ("My cousins lives in London.", "My cousins live in London."),
            ("She bought four pencil yesterday.", "She bought four pencils yesterday."),
            ("I have finished my homework yesterday.", "I finished my homework yesterday."),
            ("He can plays football and she can sings.", "He can play football and she can sing."),
            ("She has lived here for five years.", "She has lived here for five years.") })
            yield return new("pairs", "", pair.Item1, new[] { pair.Item2 }, pair.Item1 != pair.Item2);
        foreach (var pair in LocalGrammarSamples())
            yield return new("local", "", pair.Item1, new[] { pair.Item2 }, pair.Item1 != pair.Item2);
        foreach (var item in K12GrammarCases()) yield return item;
    }
}

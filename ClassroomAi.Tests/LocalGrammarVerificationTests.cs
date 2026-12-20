using System;
using System.Collections.Generic;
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
    private static (string, string)[] LocalGrammarSamples() => new[] {
            ("He are happy.", "He is happy."),
            ("She don't likes apples.", "She doesn't like apples."),
            ("I have two apple.", "I have two apples."),
            ("I have went home.", "I have gone home."),
            ("I am not agree with you.", "I do not agree with you."),
            ("Can you tell me where is the library?", "Can you tell me where the library is?"),
            ("She go to school every day.", "She goes to school every day."),
            ("I go to the park yesterday.", "I went to the park yesterday."),
            ("How many book do you have?", "How many books do you have?"),
            ("I enjoy to read books.", "I enjoy reading books."),
            ("This box is more bigger.", "This box is bigger."),
            ("He is a honest boy.", "He is an honest boy."),
            ("You should went home.", "You should go home."),
            ("We meet on July.", "We meet in July."),
            ("Can you tell me where the library is?", "Can you tell me where the library is?"),
            ("I have two book reviews.", "I have two book reviews."),
            ("There is a lot of progress.", "There is a lot of progress."),
            ("I see that she went yesterday.", "I see that she went yesterday."),
            ("My speaking English helps her learn.", "My speaking English helps her learn."),
            ("I appreciate his speaking English.", "I appreciate his speaking English."),
            ("I don't like apples.", "I don't like apples."),
            ("I have two apples.", "I have two apples.")
        };
    private static async Task RunLocalGrammarVerificationTests(string modelDirectory, string reportPath)
    {
        True(Directory.Exists(modelDirectory), "Local grammar model directory must exist");
        var samples = LocalGrammarSamples();
        var failures = new List<string>();
        var rows = new List<string> { "Source,Expected,Actual,CorrectionCount,StrictRuleCovered,ElapsedMilliseconds,Result" };
        var strictRuleOnly = new RuleBasedGrammarFeedbackService(GrammarRuleMode.StrictHighPrecision);
        int errorCount = 0;
        int correctCount = 0;
        int strictRuleCoveredErrors = 0;
        int modelOnlyErrors = 0;
        using var tutor = new LocalEnglishTutorService(new LocalTutorOptions(modelDirectory, numberOfThreads: 4, contextSize: 2048));
        await tutor.WarmUpAsync(CancellationToken.None);
        foreach (var sample in samples)
        {
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var request = new GrammarFeedbackRequest(sample.Item1, "", Guid.NewGuid(), Guid.NewGuid());
            bool isErrorSample = sample.Item1 != sample.Item2;
            GrammarFeedbackResult strictResult = await strictRuleOnly.ReviewAsync(request, cancellation.Token);
            bool strictRuleCovered = isErrorSample && strictResult.CorrectedText == sample.Item2;
            if (isErrorSample)
            {
                errorCount++;
                if (strictRuleCovered) strictRuleCoveredErrors++;
                else modelOnlyErrors++;
            }
            else
            {
                correctCount++;
            }

            GrammarFeedbackResult result = await tutor.ReviewAsync(request, cancellation.Token);
            bool valid = result.OriginalText == sample.Item1 && result.SessionId == request.SessionId && result.TurnId == request.TurnId &&
                result.CorrectedText == sample.Item2 && (sample.Item1 == sample.Item2 ? result.Corrections.Count == 0 : result.Corrections.Count > 0);
            rows.Add(string.Join(",", new[] { sample.Item1, sample.Item2, result.CorrectedText, result.Corrections.Count.ToString(),
                strictRuleCovered ? "YES" : "NO",
                result.Elapsed.TotalMilliseconds.ToString("F0", System.Globalization.CultureInfo.InvariantCulture), valid ? "PASS" : "FAIL" }.Select(value => "\"" + value.Replace("\"", "\"\"") + "\"")));
            Console.WriteLine("LOCAL_GRAMMAR_" + (valid ? "PASS " : "FAIL ") + sample.Item1 + " -> " + result.CorrectedText +
                " corrections=" + result.Corrections.Count + " strict_rule=" + (strictRuleCovered ? "yes" : "no"));
            if (!valid) failures.Add(sample.Item1 + " -> " + result.CorrectedText + " expected " + sample.Item2);
            if (!string.IsNullOrWhiteSpace(reportPath)) File.WriteAllLines(Path.GetFullPath(reportPath), rows, new UTF8Encoding(true));
        }
        Console.WriteLine("LOCAL_GRAMMAR samples=" + samples.Length + " errors=" + errorCount +
            " strict_rule_errors=" + strictRuleCoveredErrors + " model_only_errors=" + modelOnlyErrors +
            " correct=" + correctCount + " failures=" + failures.Count);
        True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}

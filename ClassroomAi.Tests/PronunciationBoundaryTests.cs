using System;
using System.Linq;
using ClassroomAi.Core.Feedback;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static void RunPronunciationScoreBoundaryTests()
    {
        int checks = 0;
        foreach (var sample in new[] { (74.9, false, 0), (75.0, true, 1), (79.9, true, 1),
            (80.0, true, 2), (89.9, true, 2), (90.0, true, 3) })
        {
            var summary = Score(sample.Item1, 100, 4, 0);
            Check(summary.IsPassing == sample.Item2 && summary.RewardStars == sample.Item3, "overall " + sample.Item1);
        }
        foreach (int count in new[] { 1, 3, 4, 5, 7, 8, 9, 20 })
        {
            var clean = Score(95, 100, count, 0);
            Check(clean.IsPassing && clean.RewardStars == 3, "clean sentence " + count);
            foreach (int weak in Enumerable.Range(1, count))
            {
                var summary = Score(95, 100, count, weak);
                Check(!summary.IsPassing && summary.RewardStars == 0, "weak words " + weak + " of " + count);
            }
        }
        foreach (double completeness in new[] { 0.0, 80.0, 99.0, 99.9 })
            Check(!Score(95, completeness, 4, 0).IsPassing && Score(95, completeness, 4, 0).RewardStars == 0,
                "incomplete " + completeness);
        foreach (var sample in new[] { (59.9, PronunciationWordStatus.NeedsPractice), (60.0, PronunciationWordStatus.Fair),
            (84.9, PronunciationWordStatus.Fair), (85.0, PronunciationWordStatus.Good) })
            Check(WordPronunciationScore.ClassifyScore(sample.Item1) == sample.Item2, "word boundary " + sample.Item1);
        Check(WordPronunciationScore.ClassifyScore(99, true) == PronunciationWordStatus.Omitted, "omission overrides score");
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1.0 })
        {
            var summary = Score(invalid, 100, 4, 0);
            Check(summary.OverallScore == 0 && !summary.IsPassing && summary.RewardStars == 0, "invalid overall " + invalid);
        }
        Console.WriteLine("PRONUNCIATION_BOUNDARIES checks=" + checks + " failures=0");

        void Check(bool condition, string message) { True(condition, "Pronunciation boundary " + message); checks++; }
        static PronunciationScoreSummary Score(double overall, double completeness, int count, int weak) =>
            new(overall, overall, completeness, 95, "Boundary test", Enumerable.Range(0, count).Select(index =>
                new WordPronunciationScore("word" + index, index < weak ? 55 : 95, TimeSpan.Zero, TimeSpan.FromSeconds(1),
                    index < weak ? PronunciationWordStatus.NeedsPractice : PronunciationWordStatus.Good)));
    }
}

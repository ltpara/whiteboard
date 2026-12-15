using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    public sealed class RuleBasedGrammarFeedbackService : IGrammarFeedbackService
    {
        private readonly GrammarRule[] _rules =
        {
            new GrammarRule("two apple", "two apples", "单复数", "数量词 two 后面的可数名词通常使用复数。"),
            new GrammarRule("I go there yesterday", "I went there yesterday", "一般过去时", "yesterday 表示过去时间，动词 go 通常改为 went。"),
            new GrammarRule("good in English", "good at English", "介词搭配", "表示擅长某项活动或学科时通常使用 good at。")
        };

        public Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();
            var stopwatch = Stopwatch.StartNew();
            var corrections = new List<GrammarCorrection>();

            foreach (GrammarRule rule in _rules)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int searchStart = 0;
                while (searchStart < request.OriginalText.Length)
                {
                    int index = request.OriginalText.IndexOf(rule.Source, searchStart, StringComparison.OrdinalIgnoreCase);
                    if (index < 0) break;
                    if (IsWholePhrase(request.OriginalText, index, rule.Source.Length))
                    {
                        string source = request.OriginalText.Substring(index, rule.Source.Length);
                        string suggested = PreserveInitialCase(source, rule.Suggestion);
                        corrections.Add(new GrammarCorrection(index, source.Length, source, suggested,
                            rule.Category, rule.Explanation));
                    }
                    searchStart = index + rule.Source.Length;
                }
            }

            string corrected = GrammarCorrectionValidator.Apply(request.OriginalText, corrections);
            stopwatch.Stop();
            return Task.FromResult(new GrammarFeedbackResult(request, corrections, corrected, stopwatch.Elapsed));
        }

        private static bool IsWholePhrase(string text, int start, int length)
        {
            int end = start + length;
            bool leftBoundary = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
            bool rightBoundary = end == text.Length || !char.IsLetterOrDigit(text[end]);
            return leftBoundary && rightBoundary;
        }

        private static string PreserveInitialCase(string source, string suggestion)
        {
            if (source.Length == 0 || !char.IsUpper(source[0])) return suggestion;
            return char.ToUpperInvariant(suggestion[0]) + suggestion.Substring(1);
        }

        private sealed class GrammarRule
        {
            public string Source { get; }
            public string Suggestion { get; }
            public string Category { get; }
            public string Explanation { get; }

            public GrammarRule(string source, string suggestion, string category, string explanation)
            {
                Source = source;
                Suggestion = suggestion;
                Category = category;
                Explanation = explanation;
            }
        }
    }
}

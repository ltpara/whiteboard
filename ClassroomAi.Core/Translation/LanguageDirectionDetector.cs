using System;
using System.Globalization;

namespace ClassroomAi.Core.Translation
{
    public static class LanguageDirectionDetector
    {
        public static TranslationDirection Detect(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return TranslationDirection.Unknown;

            int chineseLetters = 0;
            int latinLetters = 0;
            int latinWords = 0;
            int otherLetters = 0;
            bool inLatinWord = false;
            int firstScript = 0; // 1 = CJK, 2 = Latin

            for (int index = 0; index < text.Length;)
            {
                if (char.IsSurrogate(text[index]) &&
                    (!char.IsHighSurrogate(text[index]) || index + 1 >= text.Length || !char.IsLowSurrogate(text[index + 1])))
                {
                    inLatinWord = false;
                    index++;
                    continue;
                }

                int codePoint = char.ConvertToUtf32(text, index);
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, index);
                index += char.IsSurrogatePair(text, index) ? 2 : 1;
                if (!IsLetter(category))
                {
                    // Allow apostrophe inside English contractions (don't, I'm) to stay one word.
                    if (!(inLatinWord && (codePoint == '\'' || codePoint == '\u2019')))
                        inLatinWord = false;
                    continue;
                }

                if (IsCjkIdeograph(codePoint))
                {
                    inLatinWord = false;
                    chineseLetters++;
                    if (firstScript == 0) firstScript = 1;
                }
                else if (IsLatinLetter(codePoint))
                {
                    latinLetters++;
                    if (!inLatinWord)
                    {
                        latinWords++;
                        inLatinWord = true;
                    }
                    if (firstScript == 0) firstScript = 2;
                }
                else
                {
                    inLatinWord = false;
                    otherLetters++;
                }
            }

            int supportedLetters = chineseLetters + latinLetters + otherLetters;
            if (supportedLetters == 0) return TranslationDirection.Unknown;

            // Unsupported script dominates (e.g. Arabic/Cyrillic/Japanese Kana-only with no CJK/Latin)
            if (chineseLetters == 0 && latinLetters == 0)
                return TranslationDirection.Unknown;
            if (otherLetters > chineseLetters + latinWords &&
                (double)(chineseLetters + latinWords) / (chineseLetters + latinWords + otherLetters) < 0.40)
                return TranslationDirection.Unknown;

            if (latinWords == 0) return TranslationDirection.ChineseToEnglish;
            if (chineseLetters == 0) return TranslationDirection.EnglishToChinese;

            // Mixed Chinese-English text: compare CJK characters vs English word count (1:1 semantic units)
            // with zero Ambiguous/Unknown dead-zone. Break exact ties by which script leads the utterance
            // (e.g. "我想学 English and math" -> 3 CJK vs 3 English words, starts with CJK -> Zh->En;
            //  "I eat 苹果" -> 2 English words vs 2 CJK, starts with Latin -> En->Zh).
            if (chineseLetters > latinWords) return TranslationDirection.ChineseToEnglish;
            if (latinWords > chineseLetters) return TranslationDirection.EnglishToChinese;
            return firstScript == 2 ? TranslationDirection.EnglishToChinese : TranslationDirection.ChineseToEnglish;
        }

        public static bool IsNumericOrPunctuationOnly(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            for (int index = 0; index < text.Length;)
            {
                if (char.IsSurrogate(text[index]) &&
                    (!char.IsHighSurrogate(text[index]) || index + 1 >= text.Length || !char.IsLowSurrogate(text[index + 1])))
                {
                    return false;
                }

                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, index);
                index += char.IsSurrogatePair(text, index) ? 2 : 1;
                if (category == UnicodeCategory.DecimalDigitNumber ||
                    category == UnicodeCategory.LetterNumber ||
                    category == UnicodeCategory.OtherNumber ||
                    category == UnicodeCategory.SpaceSeparator ||
                    category == UnicodeCategory.LineSeparator ||
                    category == UnicodeCategory.ParagraphSeparator ||
                    category == UnicodeCategory.ConnectorPunctuation ||
                    category == UnicodeCategory.DashPunctuation ||
                    category == UnicodeCategory.OpenPunctuation ||
                    category == UnicodeCategory.ClosePunctuation ||
                    category == UnicodeCategory.InitialQuotePunctuation ||
                    category == UnicodeCategory.FinalQuotePunctuation ||
                    category == UnicodeCategory.OtherPunctuation ||
                    category == UnicodeCategory.MathSymbol ||
                    category == UnicodeCategory.CurrencySymbol ||
                    category == UnicodeCategory.ModifierSymbol ||
                    category == UnicodeCategory.OtherSymbol ||
                    category == UnicodeCategory.Format ||
                    category == UnicodeCategory.Control)
                    continue;

                return false;
            }

            return true;
        }

        private static bool IsLetter(UnicodeCategory category)
        {
            return category == UnicodeCategory.UppercaseLetter ||
                category == UnicodeCategory.LowercaseLetter ||
                category == UnicodeCategory.TitlecaseLetter ||
                category == UnicodeCategory.ModifierLetter ||
                category == UnicodeCategory.OtherLetter;
        }

        private static bool IsCjkIdeograph(int codePoint)
        {
            return (codePoint >= 0x3400 && codePoint <= 0x4DBF) ||
                (codePoint >= 0x4E00 && codePoint <= 0x9FFF) ||
                (codePoint >= 0xF900 && codePoint <= 0xFAFF) ||
                (codePoint >= 0x20000 && codePoint <= 0x2FA1F);
        }

        private static bool IsLatinLetter(int codePoint)
        {
            return (codePoint >= 0x0041 && codePoint <= 0x024F) ||
                (codePoint >= 0x1E00 && codePoint <= 0x1EFF) ||
                (codePoint >= 0xA720 && codePoint <= 0xA7FF) ||
                (codePoint >= 0xAB30 && codePoint <= 0xAB6F) ||
                (codePoint >= 0xFF21 && codePoint <= 0xFF3A) ||
                (codePoint >= 0xFF41 && codePoint <= 0xFF5A);
        }
    }
}

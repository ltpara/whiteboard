using System;
using System.Globalization;

namespace ClassroomAi.Core.Translation
{
    public static class LanguageDirectionDetector
    {
        private const double PrimaryLanguageThreshold = 0.60;

        public static TranslationDirection Detect(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return TranslationDirection.Unknown;

            int chineseLetters = 0;
            int latinLetters = 0;
            int weightedLatinUnits = 0;
            int otherLetters = 0;
            int currentLatinRun = 0;
            for (int index = 0; index < text.Length;)
            {
                if (char.IsSurrogate(text[index]) &&
                    (!char.IsHighSurrogate(text[index]) || index + 1 >= text.Length || !char.IsLowSurrogate(text[index + 1])))
                {
                    if (currentLatinRun > 0)
                    {
                        weightedLatinUnits += Math.Min(currentLatinRun, 2);
                        currentLatinRun = 0;
                    }
                    index++;
                    continue;
                }

                int codePoint = char.ConvertToUtf32(text, index);
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, index);
                index += char.IsSurrogatePair(text, index) ? 2 : 1;
                if (!IsLetter(category))
                {
                    if (currentLatinRun > 0)
                    {
                        weightedLatinUnits += Math.Min(currentLatinRun, 2);
                        currentLatinRun = 0;
                    }
                    continue;
                }

                if (IsCjkIdeograph(codePoint))
                {
                    if (currentLatinRun > 0)
                    {
                        weightedLatinUnits += Math.Min(currentLatinRun, 2);
                        currentLatinRun = 0;
                    }
                    chineseLetters++;
                }
                else if (IsLatinLetter(codePoint))
                {
                    latinLetters++;
                    currentLatinRun++;
                }
                else
                {
                    if (currentLatinRun > 0)
                    {
                        weightedLatinUnits += Math.Min(currentLatinRun, 2);
                        currentLatinRun = 0;
                    }
                    otherLetters++;
                }
            }
            if (currentLatinRun > 0)
                weightedLatinUnits += Math.Min(currentLatinRun, 2);

            int supportedLetters = chineseLetters + latinLetters + otherLetters;
            if (supportedLetters == 0) return TranslationDirection.Unknown;

            // Cap each contiguous Latin word at 2 semantic units when mixed with CJK so embedding
            // a single English word or math symbol (e.g. "我今天学习 English", "求 sin(x) 的最大值")
            // does not overwhelm a Chinese sentence on raw letter count alone.
            int weightedTotal = chineseLetters + weightedLatinUnits + otherLetters;
            double chineseShare = (double)chineseLetters / weightedTotal;
            if (chineseShare >= PrimaryLanguageThreshold) return TranslationDirection.ChineseToEnglish;
            double latinShare = (double)weightedLatinUnits / weightedTotal;
            if (latinShare >= PrimaryLanguageThreshold) return TranslationDirection.EnglishToChinese;
            return TranslationDirection.Unknown;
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Translation;

namespace ClassroomAi.Llm
{
    internal static class TranslationReview
    {
        private static readonly Regex Prefix = new Regex(@"^[ \t　]*(?:(?:[-*•▪]|\d+[.)、．]|[（(]\d+[）)]|[A-Za-z][.)]|[一二三四五六七八九十]+、)(?!\d)[ \t　]*)?");
        private static readonly Regex Number = new Regex(@"(?:零下\s*|(?<![正胜欺抱辜自背])负\s*(?=\d))?[+\-−]?(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?");
        private static readonly Regex Unit = new Regex(
            @"^(?:\s*|-)(千米每小时|公里每小时|千米/小时|公里/小时|千米/时|公里/时|米/秒²|米/秒\^2|米每秒|米/秒|平方千米|平方公里|平方厘米|立方厘米|平方米|立方米|千米|公里|毫米|厘米|毫升|毫克|千克|公斤|摄氏度|伏特|安培|分钟|小时|牛顿|焦耳|瓦特|赫兹|米|克|升|秒|伏|安|" +
            @"(?i:kilometers?|kilometres?|centimeters?|centimetres?|millimeters?|millimetres?|meters?|metres?|kilograms?|milligrams?|grams?|milliliters?|millilitres?|liters?|litres?|seconds?|minutes?|hours?|percent|degrees?\s*celsius|volts?|amperes?|amps?|watts?|newtons?|joules?|hertz)|" +
            @"km/h|m/s(?:²|\^2)?|[cmk]?m(?:²|³|\^[23])?|kg|mg|g|mL|ml|L|°C|℃|%|％|A|V|W|Hz|N|J|s|min|h)(?![a-zA-Z])",
            RegexOptions.Compiled);
        private static readonly Regex StrictPhysicalUnitSuffix = new Regex(
            @"(?:km/h|m/s(?:²)?|[cmk]?m[²³]?|kg|mg|g|mL|L|°C|A|V|W|Hz|N|J)$",
            RegexOptions.Compiled);
        private static readonly Dictionary<string, string> Symbols = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["千米每小时"]="km/h", ["公里每小时"]="km/h", ["千米/小时"]="km/h", ["公里/小时"]="km/h", ["千米/时"]="km/h", ["公里/时"]="km/h",
            ["米/秒²"]="m/s²", ["米/秒^2"]="m/s²", ["m/s^2"]="m/s²", ["米每秒"]="m/s", ["米/秒"]="m/s",
            ["平方千米"]="km²", ["平方公里"]="km²", ["km^2"]="km²", ["平方厘米"]="cm²", ["cm^2"]="cm²",
            ["立方厘米"]="cm³", ["cm^3"]="cm³", ["平方米"]="m²", ["m^2"]="m²", ["立方米"]="m³", ["m^3"]="m³",
            ["千米"]="km", ["公里"]="km", ["毫米"]="mm", ["厘米"]="cm", ["毫升"]="mL", ["ml"]="mL",
            ["毫克"]="mg", ["千克"]="kg", ["公斤"]="kg", ["摄氏度"]="°C", ["℃"]="°C",
            ["伏特"]="V", ["安培"]="A", ["分钟"]="min", ["小时"]="h",
            ["牛顿"]="N", ["焦耳"]="J", ["瓦特"]="W", ["赫兹"]="Hz",
            ["米"]="m", ["克"]="g", ["升"]="L", ["秒"]="s", ["伏"]="V", ["安"]="A", ["％"]="%"
        };
        private static readonly Dictionary<string, string> EnglishWordUnits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["kilometer"]="km", ["kilometers"]="km", ["kilometre"]="km", ["kilometres"]="km",
            ["centimeter"]="cm", ["centimeters"]="cm", ["centimetre"]="cm", ["centimetres"]="cm",
            ["millimeter"]="mm", ["millimeters"]="mm", ["millimetre"]="mm", ["millimetres"]="mm",
            ["meter"]="m", ["meters"]="m", ["metre"]="m", ["metres"]="m",
            ["kilogram"]="kg", ["kilograms"]="kg", ["milligram"]="mg", ["milligrams"]="mg", ["gram"]="g", ["grams"]="g",
            ["milliliter"]="mL", ["milliliters"]="mL", ["millilitre"]="mL", ["millilitres"]="mL",
            ["liter"]="L", ["liters"]="L", ["litre"]="L", ["litres"]="L",
            ["second"]="s", ["seconds"]="s", ["minute"]="min", ["minutes"]="min", ["hour"]="h", ["hours"]="h",
            ["percent"]="%", ["volt"]="V", ["volts"]="V", ["ampere"]="A", ["amperes"]="A", ["amp"]="A", ["amps"]="A",
            ["watt"]="W", ["watts"]="W", ["newton"]="N", ["newtons"]="N", ["joule"]="J", ["joules"]="J", ["hertz"]="Hz"
        };
        private static readonly Regex Equation = new Regex(@"(?<![a-zA-Z])(?:[a-zA-Z]|\d+)(?:\s*[+*/^×÷−-]\s*[a-zA-Z0-9.]+)*\s*[=<>≤≥≈]\s*[-+]?\s*[a-zA-Z0-9]+(?:\.\d+)?(?:\s*[+*/^×÷−-]\s*[a-zA-Z0-9]+(?:\.\d+)?)*");
        private static readonly Regex EnglishNegative = new Regex(@"\b(?:no|never|cannot|nothing|nobody|neither|without|not(?! only))\b|n['’]t\b", RegexOptions.IgnoreCase);
        private static readonly Regex ChineseNegative = new Regex(@"不(?!仅|但)|没|无|未|非|别|勿|禁|莫|拒|缺|免|止|绝|从来没有");
        private static readonly Regex EnglishNotUntil = new Regex(@"\bnot\s+until\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex EnglishCannotBeToo = new Regex(@"\b(?:cannot|can['’]t)\s+be\s+too\s+[a-z]+\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex EnglishMonthDay = new Regex(
            @"\b(January|Jan\.?|February|Feb\.?|March|Mar\.?|April|Apr\.?|May|June|Jun\.?|July|Jul\.?|August|Aug\.?|September|Sept?\.?|October|Oct\.?|November|Nov\.?|December|Dec\.?)\s+(\d{1,2})(?:st|nd|rd|th)?\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex EnglishMonthDayYear = new Regex(
            @"\b(January|Jan\.?|February|Feb\.?|March|Mar\.?|April|Apr\.?|May|June|Jun\.?|July|Jul\.?|August|Aug\.?|September|Sept?\.?|October|Oct\.?|November|Nov\.?|December|Dec\.?)\s+(\d{1,2})(?:st|nd|rd|th)?,\s*(\d{4})\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex EnglishDayMonthYear = new Regex(
            @"\b(\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(January|Jan\.?|February|Feb\.?|March|Mar\.?|April|Apr\.?|May|June|Jun\.?|July|Jul\.?|August|Aug\.?|September|Sept?\.?|October|Oct\.?|November|Nov\.?|December|Dec\.?),?\s+(\d{4})\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex EnglishDayOfMonth = new Regex(
            @"\b(\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(January|Jan\.?|February|Feb\.?|March|Mar\.?|April|Apr\.?|May|June|Jun\.?|July|Jul\.?|August|Aug\.?|September|Sept?\.?|October|Oct\.?|November|Nov\.?|December|Dec\.?)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ChineseYearMonthDay = new Regex(
            @"(\d{4})年(\d{1,2})月(\d{1,2})[日号]",
            RegexOptions.Compiled);
        private static readonly Regex ChineseHanziDate = new Regex(
            @"(十二|十一|十|[一二三四五六七八九])月(三十一|三十|二十[一二三四五六七八九]|二十|十[一二三四五六七八九]|十|[一二三四五六七八九])[日号]",
            RegexOptions.Compiled);
        private static readonly Regex EnglishDecade = new Regex(
            @"\b(1[0-9]|20)([0-9]0)s\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ChineseCenturyDecade = new Regex(
            @"(?:(上个?|二十一|二十|十九|十八|十七|\d{2})\s*世纪\s*)?(九十|八十|七十|六十|五十|四十|三十|二十|十|\d{2})\s*年代",
            RegexOptions.Compiled);
        private static readonly Regex ChineseYearDecade = new Regex(
            @"(1[0-9]|20)([0-9]0)\s*年代",
            RegexOptions.Compiled);
        private static readonly Regex CommonAbbreviationDots = new Regex(
            @"\b(?:a\.m|p\.m|e\.g|i\.e|U\.S|U\.K|Mr|Mrs|Ms|Dr|Prof|St|No|vs|etc)\.",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Dictionary<string, int> MonthNumbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["january"] = 1, ["jan"] = 1, ["february"] = 2, ["feb"] = 2, ["march"] = 3, ["mar"] = 3,
            ["april"] = 4, ["apr"] = 4, ["may"] = 5, ["june"] = 6, ["jun"] = 6, ["july"] = 7, ["jul"] = 7,
            ["august"] = 8, ["aug"] = 8, ["september"] = 9, ["sept"] = 9, ["sep"] = 9,
            ["october"] = 10, ["oct"] = 10, ["november"] = 11, ["nov"] = 11, ["december"] = 12, ["dec"] = 12
        };

        internal static async Task<string> TranslateAsync(string source, TranslationDirection direction,
            Func<string, string, string, CancellationToken, Task<string>> generate, CancellationToken token)
        {
            var result = new StringBuilder();
            string previous = "";
            foreach (string line in Regex.Split(source, @"(\r\n|\n|\r)"))
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(line))
                {
                    // Always reset previous-chunk context across explicit line breaks so 2B models
                    // never re-translate the previous line/paragraph into the next line.
                    previous = "";
                    result.Append(line);
                    continue;
                }
                string prefix = Prefix.Match(line).Value;
                string body = line.Substring(prefix.Length).TrimEnd();
                if (body.Length == 0) { result.Append(line); continue; }
                bool list = prefix.Trim().Length > 0;
                if (list) previous = "";
                result.Append(prefix);
                bool first = true;
                foreach (string segment in TutorTextSegments.Split(body, 280))
                {
                    token.ThrowIfCancellationRequested();
                    string chunk = segment.Trim();
                    if (chunk.Length == 0) continue;
                    string piece = chunk;
                    if (!LanguageDirectionDetector.IsNumericOrPunctuationOnly(chunk) && Equation.Match(chunk).Length != chunk.Length)
                    {
                        string issue = null;
                        bool hardIssue = false;
                        string bestSoftPiece = null;
                        for (int attempt = 0; attempt < 2; attempt++)
                        {
                            token.ThrowIfCancellationRequested();
                            string raw = await generate(chunk, attempt == 0 ? previous : "", issue, token).ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            piece = TranslationTextCleaner.CleanModelOutput(chunk, raw, direction);
                            if (direction == TranslationDirection.ChineseToEnglish)
                                piece = Regex.Replace(piece, @"\bvery\s+worth\b", m => char.IsUpper(m.Value[0]) ? "Well worth" : "well worth", RegexOptions.IgnoreCase);
                            issue = FindIssue(chunk, piece, direction, out hardIssue);
                            if (issue == null) break;
                            if (!hardIssue && bestSoftPiece == null) bestSoftPiece = piece;
                        }
                        if (issue != null && hardIssue)
                        {
                            if (bestSoftPiece != null) piece = bestSoftPiece;
                            else throw new TranslationIncompleteException("本地译文未通过完整性检查。" + issue);
                        }
                    }
                    if (!first && direction == TranslationDirection.ChineseToEnglish) result.Append(' ');
                    result.Append(piece);
                    first = false;
                    previous = chunk.Length <= 120 ? chunk : chunk.Substring(chunk.Length - 120);
                }
                if (list) previous = "";
                result.Append(line.Substring(prefix.Length + body.Length));
            }
            return result.ToString();
        }

        private static string NormalizeCalendarDates(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string s = EnglishMonthDayYear.Replace(text, m =>
            {
                string key = m.Groups[1].Value.TrimEnd('.');
                return MonthNumbers.TryGetValue(key, out int month)
                    ? $"{m.Groups[3].Value}年{month}月{int.Parse(m.Groups[2].Value)}日"
                    : m.Value;
            });
            s = EnglishDayMonthYear.Replace(s, m =>
            {
                string key = m.Groups[2].Value.TrimEnd('.');
                return MonthNumbers.TryGetValue(key, out int month)
                    ? $"{m.Groups[3].Value}年{month}月{int.Parse(m.Groups[1].Value)}日"
                    : m.Value;
            });
            s = ChineseYearMonthDay.Replace(s, m =>
                $"{m.Groups[1].Value}年{int.Parse(m.Groups[2].Value)}月{int.Parse(m.Groups[3].Value)}日");
            s = EnglishMonthDay.Replace(s, m =>
            {
                string key = m.Groups[1].Value.TrimEnd('.');
                return MonthNumbers.TryGetValue(key, out int month)
                    ? $"{month}月{int.Parse(m.Groups[2].Value)}日"
                    : m.Value;
            });
            s = EnglishDayOfMonth.Replace(s, m =>
            {
                string key = m.Groups[2].Value.TrimEnd('.');
                return MonthNumbers.TryGetValue(key, out int month)
                    ? $"{month}月{int.Parse(m.Groups[1].Value)}日"
                    : m.Value;
            });
            s = ChineseHanziDate.Replace(s, m =>
            {
                int month = ParseSmallChineseNumber(m.Groups[1].Value);
                int day = ParseSmallChineseNumber(m.Groups[2].Value);
                return month > 0 && day > 0 ? $"{month}月{day}日" : m.Value;
            });
            s = EnglishDecade.Replace(s, m => $"{m.Groups[1].Value}{m.Groups[2].Value}年代");
            s = ChineseYearDecade.Replace(s, m => $"{m.Groups[1].Value}{m.Groups[2].Value}年代");
            s = ChineseCenturyDecade.Replace(s, m =>
            {
                int decade = ParseDecadeNumber(m.Groups[2].Value);
                if (decade < 0) return m.Value;
                if (!m.Groups[1].Success) return $"{decade:D2}年代";
                int century = ParseCenturyNumber(m.Groups[1].Value);
                if (century <= 0) return m.Value;
                int year = (century - 1) * 100 + decade;
                return $"{year}年代";
            });
            return s;
        }

        private static int ParseCenturyNumber(string s)
        {
            if (int.TryParse(s, out int n)) return n;
            switch (s)
            {
                case "十七": return 17; case "十八": return 18; case "十九": return 19;
                case "二十": case "上": case "上个": return 20; case "二十一": return 21;
                default: return 0;
            }
        }

        private static int ParseDecadeNumber(string s)
        {
            if (int.TryParse(s, out int n)) return n;
            switch (s)
            {
                case "十": return 10; case "二十": return 20; case "三十": return 30;
                case "四十": return 40; case "五十": return 50; case "六十": return 60;
                case "七十": return 70; case "八十": return 80; case "九十": return 90;
                default: return -1;
            }
        }

        private static int CountSentences(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            string withoutAbbr = CommonAbbreviationDots.Replace(text, "abbr");
            return Regex.Matches(withoutAbbr, @"[。！？!?]|\.(?=\s|$)").Count;
        }

        private static int ParseSmallChineseNumber(string s)
        {
            switch (s)
            {
                case "一": return 1; case "二": return 2; case "三": return 3; case "四": return 4; case "五": return 5;
                case "六": return 6; case "七": return 7; case "八": return 8; case "九": return 9; case "十": return 10;
                case "十一": return 11; case "十二": return 12; case "十三": return 13; case "十四": return 14; case "十五": return 15;
                case "十六": return 16; case "十七": return 17; case "十八": return 18; case "十九": return 19; case "二十": return 20;
                case "二十一": return 21; case "二十二": return 22; case "二十三": return 23; case "二十四": return 24; case "二十五": return 25;
                case "二十六": return 26; case "二十七": return 27; case "二十八": return 28; case "二十九": return 29;
                case "三十": return 30; case "三十一": return 31;
                default: return 0;
            }
        }

        private static IEnumerable<string> Measurements(string text)
        {
            text = NormalizeCalendarDates(text);
            foreach (Match m in Number.Matches(text))
            {
                string after = text.Substring(m.Index + m.Length);
                string unit = Unit.Match(after).Groups[1].Value;
                if (Symbols.TryGetValue(unit, out string symbol)) unit = symbol;
                else if (EnglishWordUnits.TryGetValue(unit, out string enSymbol)) unit = enSymbol;
                else if (Regex.IsMatch(unit, @"^degrees?\s*celsius$", RegexOptions.IgnoreCase)) unit = "°C";
                string num = m.Value.Replace(",", "").Replace('−', '-');
                bool isBelowZero = num.StartsWith("零下", StringComparison.Ordinal);
                if (isBelowZero) num = "-" + num.Substring(2).TrimStart().TrimStart('-');
                else if (num.StartsWith("负", StringComparison.Ordinal)) num = "-" + num.Substring(1).TrimStart().TrimStart('-');
                // Normalize Chinese magnitude suffixes (e.g. "10万美元" == "$100,000") and running-distance "10K" == "10km".
                if (unit.Length == 0 && after.StartsWith("万", StringComparison.Ordinal) &&
                    decimal.TryParse(num, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out decimal wanVal))
                {
                    num = (wanVal * 10000m).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (unit.Length == 0 && Regex.IsMatch(after, @"^[Kk](?=\s+(?:race|run|marathon)\b)"))
                {
                    unit = "km";
                }
                if (unit.Length == 0 && (isBelowZero || num.StartsWith("-", StringComparison.Ordinal)) &&
                    Regex.IsMatch(after, @"^\s*度"))
                    unit = "°C";
                if (unit == "km" && Regex.IsMatch(text.Substring(0, m.Index), @"(?:每小时|时速)\s*$"))
                    unit = "km/h";
                else if (unit == "m" && Regex.IsMatch(text.Substring(0, m.Index), @"每秒\s*$"))
                    unit = "m/s";
                yield return num + unit;
            }
        }

        private static string NormalizeEquation(string text) =>
            Regex.Replace(text, @"\s", "").Replace('−', '-').Replace('＝', '=').Replace('＋', '+');

        private static bool MeasurementsMatchMultiset(string source, string piece)
        {
            var srcList = Measurements(source).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var dstList = Measurements(piece).OrderBy(x => x, StringComparer.Ordinal).ToList();
            return srcList.SequenceEqual(dstList);
        }

        private static bool HasStrictMeasurementOrFormula(string text) =>
            Equation.IsMatch(text) ||
            Measurements(text).Any(m =>
                StrictPhysicalUnitSuffix.IsMatch(m) ||
                m.Contains('.') ||
                m.StartsWith("-", StringComparison.Ordinal));

        internal static string FindIssue(string source, string piece, TranslationDirection direction) =>
            FindIssue(source, piece, direction, out _);

        internal static string FindIssue(string source, string piece, TranslationDirection direction, out bool isHardFailure)
        {
            isHardFailure = true;
            if (string.IsNullOrWhiteSpace(piece) || piece.IndexOfAny(new[] { '\r', '\n' }) >= 0 || Prefix.Match(piece).Value.Trim().Length != 0)
                return "Return one nonempty line without list markers.";
            if (TranslationTextCleaner.IsLikelyUntranslatedEcho(source, piece, direction) ||
                Regex.IsMatch(piece, @"^(?:翻译如下|译文[:：]|Here is the translation|Translation:)", RegexOptions.IgnoreCase))
                return "Return only the translation, without preamble or original text.";
            if (Number.IsMatch(source) && !MeasurementsMatchMultiset(source, piece))
            {
                // Only fail-closed on explicit measurements/decimals/negatives/equations; plain prose numbers
                // (e.g. "in the 1940s" -> "上世纪40年代", "3 apples" -> "三个苹果") retry once as a soft check.
                isHardFailure = HasStrictMeasurementOrFormula(source);
                return "Copy all numbers in order with their original unit symbols, including decimals and signs.";
            }
            string normPiece = NormalizeEquation(piece);
            foreach (Match match in Equation.Matches(source))
                if (!normPiece.Contains(NormalizeEquation(match.Value)))
                    return "Copy every formula exactly, including operators.";
            bool toChinese = direction == TranslationDirection.EnglishToChinese;
            string en = toChinese ? source : piece, zh = toChinese ? piece : source;
            if (Regex.IsMatch(en, @"\bnot all\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(zh, @"并非|并不|不全|不都|没有全部|不是所有|未必都|并没有全"))
            {
                isHardFailure = false;
                return "Preserve partial negation (not all), not total negation.";
            }
            bool hasLackOfNecessity = Regex.IsMatch(en, @"\b(?:need not|needn['’]t|don['’]t have to|do not have to)\b", RegexOptions.IgnoreCase);
            bool hasProhibition = Regex.IsMatch(en, @"\bmust(?: not|n['’]t)\b", RegexOptions.IgnoreCase);
            if (hasLackOfNecessity && !Regex.IsMatch(zh, "不必|不用|无需|不需要|没必要|用不着|可以不"))
            {
                isHardFailure = false;
                return "Express lack of necessity, not prohibition.";
            }
            if (hasProhibition && (!hasLackOfNecessity
                ? Regex.IsMatch(zh, "不必|不用|无需|不需要")
                : !Regex.IsMatch(zh, "不得|不能|不可|不许|不要|切勿|严禁|禁止|绝不|必须不")))
            {
                isHardFailure = false;
                return "Express prohibition, not lack of necessity.";
            }
            string enForNegCheck = toChinese && EnglishNotUntil.IsMatch(en) && zh.Contains("直到") && zh.Contains("才")
                ? EnglishNotUntil.Replace(en, "until")
                : en;
            if (toChinese && EnglishCannotBeToo.IsMatch(en) && Regex.IsMatch(zh, @"再.{1,8}(?:也不为过|都不过分|也不算过分)|越.{1,6}越好|怎么.{1,6}都不为过|千万要|务必"))
                enForNegCheck = EnglishCannotBeToo.Replace(enForNegCheck, "must be very");
            if (toChinese ? EnglishNegative.IsMatch(enForNegCheck) && !ChineseNegative.IsMatch(zh) :
                Regex.IsMatch(zh, "还没|尚未|不能|不得|不必|并非|并不是|禁止|不要|没有") && !EnglishNegative.IsMatch(en) &&
                !Regex.IsMatch(en, @"\b(?:forbidden|prohibited|avoid|yet to|fail(?:ed)? to|unnecessary|welcome|fine|ok|okay|nothing|free|hardly|seldom|rarely|never|without)\b", RegexOptions.IgnoreCase))
            {
                isHardFailure = false;
                return "Preserve the negative meaning explicitly.";
            }
            if (source.Length > 35 && (piece.Length * (toChinese ? 8 : 2) < source.Length ||
                CountSentences(source) >= 2 && CountSentences(piece) < 2))
            {
                isHardFailure = false;
                return "Translate every sentence separately without omissions.";
            }

            // Soft idiom / grammaticality retry checks (retry once with guidance, never fail-closed with blank output).
            if (toChinese && EnglishCannotBeToo.IsMatch(en) && Regex.IsMatch(zh, @"不能太|不可以太|不可太"))
            {
                isHardFailure = false;
                return "Note: 'cannot be too + adjective' means '再……也不为过' or '越……越好' (positive emphasis), NEVER '不能太'.";
            }
            if (!toChinese)
            {
                if (Regex.IsMatch(piece.TrimStart(), @"^(?:Must|Should|Need\s+to)\s+[a-z]", RegexOptions.Compiled))
                {
                    isHardFailure = false;
                    return "Start with a grammatical English subject or passive voice (e.g. 'Measures must be taken...'), never a bare modal verb.";
                }
                if (Regex.IsMatch(piece, @"\bvery\s+worth\b", RegexOptions.IgnoreCase))
                {
                    isHardFailure = false;
                    return "Use 'well worth' instead of ungrammatical 'very worth'.";
                }
            }
            isHardFailure = false;
            return null;
        }
    }
}

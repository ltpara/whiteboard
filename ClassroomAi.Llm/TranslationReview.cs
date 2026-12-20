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
            @"^\s*(千米每小时|公里每小时|千米/小时|公里/小时|千米/时|公里/时|米/秒²|米/秒\^2|米每秒|米/秒|平方千米|平方公里|平方厘米|立方厘米|平方米|立方米|千米|公里|毫米|厘米|毫升|毫克|千克|公斤|摄氏度|伏特|安培|分钟|小时|牛顿|焦耳|瓦特|赫兹|米|克|升|秒|伏|安|" +
            @"(?i:kilometers?|kilometres?|centimeters?|centimetres?|millimeters?|millimetres?|meters?|metres?|kilograms?|milligrams?|grams?|milliliters?|millilitres?|liters?|litres?|seconds?|minutes?|hours?|percent|degrees?\s*celsius|volts?|amperes?|amps?|watts?|newtons?|joules?|hertz)|" +
            @"km/h|m/s(?:²|\^2)?|[cmk]?m(?:²|³|\^[23])?|kg|mg|g|mL|ml|L|°C|℃|%|％|A|V|W|Hz|N|J|s|min|h)(?![a-zA-Z])",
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
                    if (line.Length == 0) previous = "";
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
                        for (int attempt = 0; attempt < 2; attempt++)
                        {
                            token.ThrowIfCancellationRequested();
                            string raw = await generate(chunk, attempt == 0 ? previous : "", issue, token).ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            piece = TranslationTextCleaner.CleanModelOutput(chunk, raw, direction);
                            issue = FindIssue(chunk, piece, direction);
                            if (issue == null) break;
                        }
                        if (issue != null) throw new TranslationIncompleteException("本地译文未通过完整性检查。" + issue);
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

        private static IEnumerable<string> Measurements(string text)
        {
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

        internal static string FindIssue(string source, string piece, TranslationDirection direction)
        {
            if (string.IsNullOrWhiteSpace(piece) || piece.IndexOfAny(new[] { '\r', '\n' }) >= 0 || Prefix.Match(piece).Value.Trim().Length != 0)
                return "Return one nonempty line without list markers.";
            if (TranslationTextCleaner.IsLikelyUntranslatedEcho(source, piece, direction) ||
                Regex.IsMatch(piece, @"^(?:翻译如下|译文[:：]|Here is the translation|Translation:)", RegexOptions.IgnoreCase))
                return "Return only the translation, without preamble or original text.";
            if (Number.IsMatch(source) && !Measurements(source).SequenceEqual(Measurements(piece)))
                return "Copy all numbers in order with their original unit symbols, including decimals and signs.";
            string normPiece = NormalizeEquation(piece);
            foreach (Match match in Equation.Matches(source))
                if (!normPiece.Contains(NormalizeEquation(match.Value)))
                    return "Copy every formula exactly, including operators.";
            bool toChinese = direction == TranslationDirection.EnglishToChinese;
            string en = toChinese ? source : piece, zh = toChinese ? piece : source;
            if (Regex.IsMatch(en, @"\bnot all\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(zh, @"并非|并不|不全|不都|没有全部|不是所有|未必都|并没有全"))
                return "Preserve partial negation (not all), not total negation.";
            bool hasLackOfNecessity = Regex.IsMatch(en, @"\b(?:need not|needn['’]t|don['’]t have to|do not have to)\b", RegexOptions.IgnoreCase);
            bool hasProhibition = Regex.IsMatch(en, @"\bmust(?: not|n['’]t)\b", RegexOptions.IgnoreCase);
            if (hasLackOfNecessity && !Regex.IsMatch(zh, "不必|不用|无需|不需要|没必要"))
                return "Express lack of necessity, not prohibition.";
            if (hasProhibition && (!hasLackOfNecessity
                ? Regex.IsMatch(zh, "不必|不用|无需|不需要")
                : !Regex.IsMatch(zh, "不得|不能|不可|不许|不要|切勿|严禁|禁止|绝不|必须不")))
                return "Express prohibition, not lack of necessity.";
            if (toChinese ? EnglishNegative.IsMatch(en) && !ChineseNegative.IsMatch(zh) :
                Regex.IsMatch(zh, "还没|尚未|不能|不得|不必|并非|并不是|禁止|不要|没有") && !EnglishNegative.IsMatch(en) &&
                !Regex.IsMatch(en, @"\b(?:forbidden|prohibited|avoid|yet to|fail(?:ed)? to|unnecessary)\b", RegexOptions.IgnoreCase))
                return "Preserve the negative meaning explicitly.";
            if (source.Length > 35 && (piece.Length * (toChinese ? 8 : 2) < source.Length ||
                Regex.Matches(source, @"[。！？!?]|\.(?=\s|$)").Count >= 2 && Regex.Matches(piece, @"[。！？!?]|\.(?=\s|$)").Count < 2))
                return "Translate every sentence separately without omissions.";
            return null;
        }
    }
}

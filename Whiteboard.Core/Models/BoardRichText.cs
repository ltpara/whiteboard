using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class BoardRichText
    {
        [DataMember(Order = 0)]
        public List<BoardTextParagraph> Paragraphs { get; set; } = new List<BoardTextParagraph>();

        public string PlainText => string.Join("\n", Paragraphs.Select(p => string.Concat(p.Runs.Select(r => r.Text))));

        public BoardRichText Clone() => new BoardRichText { Paragraphs = Paragraphs.Select(p => p.Clone()).ToList() };

        public static BoardRichText FromPlainText(BoardElement element)
        {
            return new BoardRichText
            {
                Paragraphs = (element.Content ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n')
                    .Split('\n').Select(text => new BoardTextParagraph
                    {
                        Runs = new List<BoardTextRun> { BoardTextRun.FromElement(element, text) }
                    }).ToList()
            };
        }

        public static bool AreEqual(BoardRichText left, BoardRichText right)
        {
            if (ReferenceEquals(left, right)) return true;
            return left != null && right != null && left.Paragraphs.Count == right.Paragraphs.Count &&
                left.Paragraphs.Zip(right.Paragraphs, (a, b) => a.SameAs(b)).All(value => value);
        }

        public void Validate()
        {
            if (Paragraphs == null || Paragraphs.Count == 0 || Paragraphs.Count > 10000)
                throw new InvalidOperationException("文字段落数量无效。");
            int runCount = 0;
            foreach (BoardTextParagraph paragraph in Paragraphs)
            {
                if (paragraph == null || paragraph.Runs == null || paragraph.Runs.Count == 0 ||
                    !Enum.IsDefined(typeof(BoardTextAlignment), paragraph.Alignment) ||
                    !Enum.IsDefined(typeof(BoardTextMarker), paragraph.Marker) ||
                    !InRange(paragraph.LineSpacing, 0.5, 4) || !InRange(paragraph.LeftIndent, 0, 2000) ||
                    !InRange(paragraph.FirstLineIndent, -2000, 2000))
                    throw new InvalidOperationException("文字段落格式无效。");
                runCount += paragraph.Runs.Count;
                if (runCount > 50000) throw new InvalidOperationException("文字格式数量超出限制。");
                foreach (BoardTextRun run in paragraph.Runs)
                {
                    if (run == null || run.Text == null || !BoardElement.IsValidFontFamily(run.FontFamily) ||
                        !InRange(run.FontSize, 1, 1000) || !ValidColor(run.Color) ||
                        !Enum.IsDefined(typeof(BoardTextScript), run.Script))
                        throw new InvalidOperationException("文字字符格式无效。");
                    run.Effects?.Validate();
                }
            }
        }

        internal static bool InRange(double value, double minimum, double maximum) =>
            !double.IsNaN(value) && !double.IsInfinity(value) && value >= minimum && value <= maximum;

        internal static bool ValidColor(string value) => value != null &&
            (value.Length == 7 || value.Length == 9) && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
    }

    [DataContract]
    public sealed class BoardTextParagraph
    {
        [DataMember(Order = 0)] public List<BoardTextRun> Runs { get; set; } = new List<BoardTextRun>();
        [DataMember(Order = 1)] public BoardTextAlignment Alignment { get; set; }
        [DataMember(Order = 2)] public double LineSpacing { get; set; } = 1;
        [DataMember(Order = 3)] public double LeftIndent { get; set; }
        [DataMember(Order = 4)] public double FirstLineIndent { get; set; }
        [DataMember(Order = 5)] public BoardTextMarker Marker { get; set; }

        public BoardTextParagraph Clone() => new BoardTextParagraph
        {
            Runs = Runs.Select(r => r.Clone()).ToList(), Alignment = Alignment, LineSpacing = LineSpacing,
            LeftIndent = LeftIndent, FirstLineIndent = FirstLineIndent, Marker = Marker
        };

        public bool SameAs(BoardTextParagraph other) => other != null && Alignment == other.Alignment &&
            LineSpacing == other.LineSpacing && LeftIndent == other.LeftIndent && FirstLineIndent == other.FirstLineIndent &&
            Marker == other.Marker && Runs.Count == other.Runs.Count &&
            Runs.Zip(other.Runs, (a, b) => a.Text == b.Text && a.SameStyle(b)).All(value => value);
    }

    [DataContract]
    public sealed class BoardTextRun
    {
        [DataMember(Order = 0)] public string Text { get; set; }
        [DataMember(Order = 1)] public string FontFamily { get; set; }
        [DataMember(Order = 2)] public double FontSize { get; set; }
        [DataMember(Order = 3)] public string Color { get; set; }
        [DataMember(Order = 4)] public bool Bold { get; set; }
        [DataMember(Order = 5)] public bool Italic { get; set; }
        [DataMember(Order = 6)] public bool Underline { get; set; }
        [DataMember(Order = 7)] public bool Strikethrough { get; set; }
        [DataMember(Order = 8)] public BoardTextScript Script { get; set; }
        [DataMember(Order = 9, EmitDefaultValue = false)] public BoardTextEffects Effects { get; set; }

        public BoardTextRun Clone()
        {
            var clone = (BoardTextRun)MemberwiseClone();
            clone.Effects = Effects?.Clone();
            return clone;
        }

        public static BoardTextRun FromElement(BoardElement element, string text) => new BoardTextRun
        {
            Text = text, FontFamily = element.FontFamily ?? BoardElement.DefaultFontFamily,
            FontSize = Math.Max(1, Math.Min(1000, element.FontSize)), Color = element.TextColor ?? "#FF202733",
            Bold = element.IsBold, Italic = element.IsItalic, Effects = element.TextEffects?.Clone()
        };

        public bool SameStyle(BoardTextRun other) => other != null && FontFamily == other.FontFamily &&
            FontSize == other.FontSize && Color == other.Color && Bold == other.Bold && Italic == other.Italic &&
            Underline == other.Underline && Strikethrough == other.Strikethrough && Script == other.Script &&
            Equals(Effects, other.Effects);
    }

    public enum BoardTextAlignment { Left = 0, Center = 2, Right = 1, Justify = 3 }
    public enum BoardTextVerticalAlignment { Center, Top, Bottom }
    public enum BoardTextScript { Normal, Superscript, Subscript }
    public enum BoardTextMarker { None, Disc, Triangle, Square, Check, Star, Decimal, Parenthesis, Circle, UpperLatin, LowerLatin }
}

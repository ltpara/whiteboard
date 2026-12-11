using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class SeewoRichTextClipboard
    {
        internal const string Format = "CVTEWindowsTextEditor";
        private const string BlueFillTextureSource = "id://3e13651305d90e70f936a3dbba8c2a53";
        private const string GreenFillTextureSource = "id://2b50742e13189ed94637f355541dcb13";
        private const string OrangeFillTextureSource = "id://e0744e3cfce9de8eba17a24761361f7e";

        public static BoardRichText Parse(string value)
        {
            if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) > RichTextClipboard.MaximumBytes) return null;
            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                    MaxCharactersInDocument = RichTextClipboard.MaximumBytes
                };
                XElement root;
                using (var reader = XmlReader.Create(new StringReader(value), settings)) root = XElement.Load(reader);
                if (root.Name != "RichText") return null;
                var result = new BoardRichText();
                var lines = root.Element("TextLines")?.Elements("TextLine").ToList();
                if (lines == null || lines.Count == 0 || lines.Count > 10000) return null;
                foreach (XElement line in lines)
                {
                    BoardTextRun defaults = ReadRun(line.Element("DefaultRunProperty")?.Element("TextRun"), null);
                    var paragraph = new BoardTextParagraph
                    {
                        Alignment = ReadEnum(line, "TextAlignment", BoardTextAlignment.Left),
                        LineSpacing = Number(line, "LineSpacing", 1),
                        LeftIndent = Number(line, "MarginLeft", 0), FirstLineIndent = Number(line, "Indent", 0),
                        Marker = ReadMarker(line)
                    };
                    foreach (XElement run in line.Element("TextRuns")?.Elements("TextRun") ?? Enumerable.Empty<XElement>())
                        paragraph.Runs.Add(ReadRun(run, defaults));
                    if (paragraph.Runs.Count == 0) paragraph.Runs.Add(defaults);
                    // Each native line includes its paragraph terminator in the final run.
                    if (result.Paragraphs.Count < lines.Count - 1)
                    {
                        BoardTextRun last = paragraph.Runs.Last();
                        if (last.Text.EndsWith("\n", StringComparison.Ordinal)) last.Text = last.Text.Substring(0, last.Text.Length - 1);
                    }
                    result.Paragraphs.Add(paragraph);
                }
                result.Validate();
                return result;
            }
            catch (Exception exception) when (exception is XmlException || exception is InvalidOperationException ||
                exception is FormatException || exception is ArgumentException || exception is OverflowException) { return null; }
        }

        private static BoardTextRun ReadRun(XElement node, BoardTextRun fallback)
        {
            var run = fallback?.Clone() ?? BoardTextRun.FromElement(BoardElement.CreateText(0, 0), string.Empty);
            run.Text = ((string)node?.Element("Text") ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            if (node == null) return run;
            run.FontFamily = (string)node.Element("FontFamily")?.Element("Source") ?? run.FontFamily;
            run.FontSize = Number(node, "FontSize", run.FontSize);
            run.Color = Color(node.Element("Foreground")) ?? run.Color;
            run.Bold = (string)node.Element("FontWeight") == "Bold";
            run.Italic = (string)node.Element("FontStyle") == "Italic" || (string)node.Element("FontStyle") == "Oblique";
            run.Script = ReadEnum(node, "FontVariants", BoardTextScript.Normal);
            string decoration = (string)node.Element("Decoration") ?? string.Empty;
            run.Underline = decoration.Split(',').Contains("Underline");
            run.Strikethrough = decoration.Split(',').Contains("Strikethrough");
            run.Effects = ReadEffects(node.Element("TextEffects"), Number(node, "Opacity", 1));
            return run;
        }

        private static BoardTextEffects ReadEffects(XElement node, double opacity)
        {
            if (node == null && opacity == 1) return null;
            var fx = new BoardTextEffects { Opacity = opacity };
            XElement shadow = node?.Element("TextShadow");
            if (shadow != null)
            {
                fx.ShadowColor = Color(shadow.Element("Brush"));
                fx.ShadowAngle = Number(shadow, "Direction", fx.ShadowAngle);
                fx.ShadowDistance = Number(shadow, "Distance", fx.ShadowDistance);
                fx.ShadowBlur = Number(shadow, "Blur", fx.ShadowBlur);
                fx.ShadowOpacity = Number(shadow, "Opacity", fx.ShadowOpacity);
            }
            XElement frame = node?.Element("TextFrame");
            if (frame != null)
            {
                fx.OutlineColor = WithOpacity(Color(frame.Element("FrameBrush")), Number(frame, "FrameOpacity", 1));
                fx.OutlineWidth = Number(frame, "FrameThinkness", 1);
            }
            XElement halo = node?.Element("TextHalo");
            if (halo != null)
            {
                fx.HaloColor = (string)halo.Element("Color");
                fx.HaloRadius = Number(halo, "Weight", 0);
                fx.HaloOpacity = Number(halo, "Opacity", 1);
            }
            XElement reflection = node?.Element("TextReflection");
            if (reflection != null)
            {
                fx.ReflectionOpacity = Number(reflection, "Opacity", 0);
                fx.ReflectionLength = Number(reflection, "Depth", 0);
                fx.ReflectionDistance = Number(reflection, "Distance", 0);
            }
            XElement perspective = node?.Element("TextPerspective");
            if (perspective != null)
            {
                fx.PerspectiveColor = Color(perspective.Element("Brush"));
                fx.PerspectiveAngle = Number(perspective, "Angle", 30);
                fx.PerspectiveDepth = Number(perspective, "Depth", 0);
                fx.PerspectiveBlur = Number(perspective, "Blur", 0);
                fx.PerspectiveOpacity = Number(perspective, "Opacity", 1);
            }
            XElement fill = node?.Element("TextFill")?.Element("FillBrush");
            fx.FillColor = Color(fill);
            string textureSource = (string)fill?.Element("ImageBrush")?.Element("Source");
            if (textureSource == BlueFillTextureSource)
            {
                fx.Texture = BoardTextTexture.Speckle;
                fx.FillColor = "#FFFFFFFF";
                fx.TextureColor = "#FF8FAADC";
            }
            else if (textureSource == GreenFillTextureSource)
            {
                fx.Texture = BoardTextTexture.CrossHatch;
                fx.FillColor = "#FFA9D18E";
                fx.TextureColor = "#FF548235";
            }
            else if (textureSource == OrangeFillTextureSource)
            {
                fx.Texture = BoardTextTexture.Diagonal;
                fx.FillColor = "#FFF8CBAD";
                fx.TextureColor = "#FFF4B183";
            }
            XElement gradient = fill?.Element("LinearGradientBrush");
            if (gradient != null)
            {
                string[] stops = ((string)gradient.Element("GradientStops") ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (stops.Length >= 2)
                {
                    fx.FillColor = stops[0].Split(',')[0];
                    fx.GradientColor = stops.Last().Split(',')[0];
                    if (stops.Length == 3) fx.GradientMiddleColor = stops[1].Split(',')[0];
                }
            }
            return fx;
        }

        public static string Serialize(BoardRichText text)
        {
            text.Validate();
            var lines = new XElement("TextLines");
            BoardTextMarker previousMarker = BoardTextMarker.None;
            int markerNumber = 0;
            foreach (BoardTextParagraph paragraph in text.Paragraphs)
            {
                markerNumber = paragraph.Marker == BoardTextMarker.None ? 0 :
                    paragraph.Marker == previousMarker ? markerNumber + 1 : 1;
                var runs = new XElement("TextRuns");
                for (int i = 0; i < paragraph.Runs.Count; i++)
                {
                    BoardTextRun run = paragraph.Runs[i];
                    string content = run.Text;
                    if (i == paragraph.Runs.Count - 1 && lines.Elements().Count() < text.Paragraphs.Count - 1) content += "\r\n";
                    runs.Add(WriteRun(run, content));
                }
                BoardTextRun markerRun = paragraph.Runs[0];
                var marker = WriteMarker(paragraph.Marker, markerRun.FontSize, markerNumber);
                double markerIndent = Math.Max(0, markerRun.FontSize * 1.2);
                double marginLeft = paragraph.Marker == BoardTextMarker.None ? paragraph.LeftIndent :
                    paragraph.LeftIndent > 0 ? paragraph.LeftIndent : markerIndent;
                double indent = paragraph.Marker == BoardTextMarker.None ? paragraph.FirstLineIndent :
                    paragraph.FirstLineIndent != 0 ? paragraph.FirstLineIndent : markerIndent;
                lines.Add(new XElement("TextLine", new XElement("LineSpacing", paragraph.LineSpacing),
                    new XElement("FixedLineSpacing", "NaN"), new XElement("TextAlignment", paragraph.Alignment), runs,
                    new XElement("DefaultRunProperty", WriteRun(paragraph.Runs.Last(), string.Empty)),
                    new XElement("MarginLeft", marginLeft), new XElement("Indent", indent), marker,
                    new XElement("SpaceBefore", 0), new XElement("SpaceAfter", 0),
                    new XElement("Direction", "LeftToRight"), new XElement("IndentLevel", 0),
                    new XElement("IndentType", paragraph.Marker == BoardTextMarker.None ? "FirstLine" : "Hanging")));
                previousMarker = paragraph.Marker;
            }
            var root = new XElement("RichText", new XElement("SizeToContent", "Height"),
                new XElement("ArrangingType", "Horizontal"), new XElement("VerticalTextAlignment", "Top"), lines);
            string value = root.ToString(SaveOptions.DisableFormatting);
            return Encoding.UTF8.GetByteCount(value) <= RichTextClipboard.MaximumBytes ? value : null;
        }

        private static XElement WriteRun(BoardTextRun run, string text)
        {
            var node = new XElement("TextRun", new XElement("Text", text), new XElement("FontSize", run.FontSize),
                new XElement("FontVariants", run.Script), new XElement("FontStyle", run.Italic ? "Italic" : "Normal"),
                new XElement("FontWeight", run.Bold ? "Bold" : "Normal"),
                new XElement("FontFamily", new XElement("Source", run.FontFamily)),
                Brush("Background", "#00FFFFFF"), Brush("Foreground", run.Color),
                new XElement("Opacity", run.Effects?.Opacity ?? 1));
            var decorations = new List<string>();
            if (run.Underline) decorations.Add("Underline");
            if (run.Strikethrough) decorations.Add("Strikethrough");
            if (decorations.Count > 0) node.Add(new XElement("Decoration", string.Join(",", decorations)));
            if (run.Effects != null) node.Add(WriteEffects(run.Effects, run.Color));
            node.Add(new XElement("DashStyle", new XElement("Offset", 0), new XElement("Dashes", string.Empty)));
            return node;
        }

        private static XElement WriteEffects(BoardTextEffects fx, string originalColor)
        {
            var node = new XElement("TextEffects");
            if (fx.ShadowColor != null)
                node.Add(new XElement("TextShadow", new XElement("Opacity", fx.ShadowOpacity),
                    new XElement("Direction", fx.ShadowAngle), new XElement("Distance", fx.ShadowDistance),
                    new XElement("Blur", fx.ShadowBlur), Brush("Brush", fx.ShadowColor)));
            if (fx.OutlineColor != null)
                node.Add(new XElement("TextFrame", new XElement("FrameOpacity", 1),
                    new XElement("FrameThinkness", fx.OutlineWidth), Brush("FrameBrush", fx.OutlineColor)));
            if (fx.HaloColor != null)
                node.Add(new XElement("TextHalo", new XElement("Opacity", fx.HaloOpacity),
                    new XElement("Weight", fx.HaloRadius), new XElement("Color", fx.HaloColor)));
            if (fx.PerspectiveColor != null)
                node.Add(new XElement("TextPerspective", new XElement("Opacity", fx.PerspectiveOpacity),
                    new XElement("Angle", fx.PerspectiveAngle), new XElement("Depth", fx.PerspectiveDepth),
                    new XElement("Blur", fx.PerspectiveBlur), Brush("Brush", fx.PerspectiveColor)));
            if (fx.ReflectionOpacity > 0)
                node.Add(new XElement("TextReflection", new XElement("Opacity", fx.ReflectionOpacity),
                    new XElement("Depth", fx.ReflectionLength), new XElement("Distance", fx.ReflectionDistance)));
            string textureSource = TextureSource(fx.Texture);
            if (textureSource != null)
            {
                node.Add(new XElement("TextFill", new XElement("FillBrush", new XElement("ImageBrush",
                    new XElement("Source", textureSource), new XElement("Stretch", "Fill"), new XElement("TileMode", "Tile"),
                    new XElement("Opacity", 1), new XElement("ViewboxUnits", "RelativeToBoundingBox"),
                    new XElement("ViewportUnits", "Absolute"), new XElement("Viewbox", "0,0,1,1"),
                    new XElement("Viewport", "0,0,86,50"),
                    new XElement("RelativeMatrixTransform", "1,0,0,1,0,0")))));
            }
            else if (fx.GradientColor != null)
            {
                string stops = (fx.FillColor ?? originalColor) + ",0 " + (fx.GradientMiddleColor == null ? string.Empty : fx.GradientMiddleColor + ",0.5 ") +
                    fx.GradientColor + ",1";
                node.Add(new XElement("TextFill", new XElement("FillBrush", new XElement("LinearGradientBrush",
                    new XElement("StartPoint", "0.5,0"), new XElement("EndPoint", "0.5,1"),
                    new XElement("GradientStops", stops), new XElement("Opacity", 1)))));
            }
            else if (fx.FillColor != null) node.Add(new XElement("TextFill", Brush("FillBrush", fx.FillColor)));
            return node;
        }

        private static string TextureSource(BoardTextTexture texture)
        {
            switch (texture)
            {
                case BoardTextTexture.Speckle: return BlueFillTextureSource;
                case BoardTextTexture.CrossHatch: return GreenFillTextureSource;
                case BoardTextTexture.Diagonal: return OrangeFillTextureSource;
                default: return null;
            }
        }

        private static BoardTextMarker ReadMarker(XElement line)
        {
            string marker = (string)line.Element("TextMarker");
            XElement style = line.Element("TextMarkerStyle");
            string family = (string)style?.Element("FontFamily")?.Element("Source");
            string character = (string)style?.Element("Char");
            string autoNumber = (string)style?.Element("AutoNumber")?.Element("AutoNumberType");

            if (marker == "Circle" && family == "Wingdings" && character == "l") return BoardTextMarker.Disc;
            if (marker == "Rect" && family == "Wingdings" && character == "n") return BoardTextMarker.Square;
            if (marker == "Tick" && family == "Wingdings" && character == "ü") return BoardTextMarker.Check;
            if (marker == "Square" && family == "Wingdings" && character == "«") return BoardTextMarker.Star;
            if (marker == "Circle") return BoardTextMarker.Circle;
            if (marker == "Box")
            {
                if (family == "Wingdings 3" && character == "u") return BoardTextMarker.Triangle;
                if (character == "▶") return BoardTextMarker.Triangle;
                if (character == "✓" || character == "√") return BoardTextMarker.Check;
                if (character == "★") return BoardTextMarker.Star;
                if (IsCircledNumber(character)) return BoardTextMarker.Circle;
            }
            if (marker == "Decimal")
            {
                if (autoNumber == "ArabicParentheses") return BoardTextMarker.Parenthesis;
                if (autoNumber == "UpperLatinPeriod") return BoardTextMarker.UpperLatin;
                if (autoNumber == "LowerLatinPeriod") return BoardTextMarker.LowerLatin;
                return BoardTextMarker.Decimal;
            }
            if (marker == "UpperLatin") return BoardTextMarker.UpperLatin;
            if (marker == "LowerLatin") return BoardTextMarker.LowerLatin;
            if (marker == "Square") return BoardTextMarker.Square;
            if (marker == "Disc") return BoardTextMarker.Disc;
            return BoardTextMarker.None;
        }

        private static bool IsCircledNumber(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            int codePoint = char.ConvertToUtf32(value, 0);
            return codePoint >= 0x2460 && codePoint <= 0x2473 ||
                codePoint >= 0x3251 && codePoint <= 0x325F ||
                codePoint >= 0x32B1 && codePoint <= 0x32BF;
        }

        private static IEnumerable<XElement> WriteMarker(BoardTextMarker marker, double fontSize, int number)
        {
            string markerType = "None";
            string fontFamily = "Microsoft YaHei";
            string character = string.Empty;
            string autoNumber = null;

            switch (marker)
            {
                case BoardTextMarker.Disc:
                    markerType = "Circle";
                    fontFamily = "Wingdings";
                    character = "l";
                    break;
                case BoardTextMarker.Square:
                    markerType = "Rect";
                    fontFamily = "Wingdings";
                    character = "n";
                    break;
                case BoardTextMarker.Triangle:
                    markerType = "Box";
                    character = "▶";
                    break;
                case BoardTextMarker.Check:
                    markerType = "Tick";
                    fontFamily = "Wingdings";
                    character = "ü";
                    break;
                case BoardTextMarker.Star:
                    markerType = "Square";
                    fontFamily = "Wingdings";
                    character = "«";
                    break;
                case BoardTextMarker.Decimal:
                    markerType = "Decimal";
                    autoNumber = "ArabicPeriod";
                    break;
                case BoardTextMarker.Parenthesis:
                    markerType = "Decimal";
                    autoNumber = "ArabicParentheses";
                    break;
                case BoardTextMarker.UpperLatin:
                    markerType = "Decimal";
                    autoNumber = "UpperLatinPeriod";
                    break;
                case BoardTextMarker.LowerLatin:
                    markerType = "Decimal";
                    autoNumber = "LowerLatinPeriod";
                    break;
                case BoardTextMarker.Circle:
                    markerType = "Box";
                    character = BoardRichTextBox.MarkerLabel(marker, number);
                    break;
            }

            var style = new XElement("TextMarkerStyle", new XElement("FontFamily", new XElement("Source", fontFamily)),
                new XElement("Char", character));
            if (autoNumber != null)
                style.Add(new XElement("AutoNumber", new XElement("AutoNumberType", autoNumber), new XElement("StartAt", 1)));
            style.Add(new XElement("FontSize", fontSize));
            return new[] { style, new XElement("TextMarker", markerType) };
        }

        private static XElement Brush(string name, string color) => new XElement(name, new XElement("ColorBrush", color));
        private static string Color(XElement brush) => (string)brush?.Element("ColorBrush");
        private static double Number(XElement node, string name, double fallback)
        {
            if (node?.Element(name) == null) return fallback;
            double value = double.Parse(node.Element(name).Value, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new FormatException("文字参数必须为有限数值。");
            return value;
        }
        private static T ReadEnum<T>(XElement node, string name, T fallback) where T : struct =>
            Enum.TryParse((string)node?.Element(name), out T value) && Enum.IsDefined(typeof(T), value) ? value : fallback;

        private static string WithOpacity(string color, double opacity)
        {
            if (color == null) return null;
            var parsed = ((System.Windows.Media.SolidColorBrush)RichTextAdapter.Brush(color)).Color;
            parsed.A = (byte)Math.Max(0, Math.Min(255, Math.Round(parsed.A * opacity)));
            return parsed.ToString();
        }
    }
}

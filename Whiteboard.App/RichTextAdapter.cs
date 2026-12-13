using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    // Persist only our text model. Documents are constructed from known WPF types.
    internal static class RichTextAdapter
    {
        public static readonly DependencyProperty LineSpacingProperty = DependencyProperty.RegisterAttached(
            "LineSpacing", typeof(double), typeof(RichTextAdapter), new FrameworkPropertyMetadata(1d));
        public static readonly DependencyProperty MarkerProperty = DependencyProperty.RegisterAttached(
            "Marker", typeof(BoardTextMarker), typeof(RichTextAdapter), new FrameworkPropertyMetadata(BoardTextMarker.None));
        public static readonly DependencyProperty EffectsProperty = DependencyProperty.RegisterAttached(
            "Effects", typeof(BoardTextEffects), typeof(RichTextAdapter), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));
        private static readonly DependencyProperty OriginalColorProperty = DependencyProperty.RegisterAttached(
            "OriginalColor", typeof(string), typeof(RichTextAdapter), new PropertyMetadata(null));
        private static readonly object TextureImageCacheLock = new object();
        private static readonly Dictionary<BoardTextTexture, BitmapSource> TextureImageCache =
            new Dictionary<BoardTextTexture, BitmapSource>();

        public static FlowDocument CreateDocument(BoardElement element, BoardTextEffects effectLayer = null)
        {
            var document = new FlowDocument
            {
                PagePadding = new Thickness(0), ColumnWidth = double.PositiveInfinity,
                FontFamily = TextAppearance.GetFontFamily(element), FontSize = Math.Max(1, element.FontSize),
                Foreground = Brush(element.TextColor), FontWeight = element.IsBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = element.IsItalic ? FontStyles.Italic : FontStyles.Normal
            };
            BoardRichText rich = element.RichText ?? BoardRichText.FromPlainText(element);
            System.Windows.Documents.List currentList = null;
            BoardTextMarker previousMarker = BoardTextMarker.None;
            foreach (BoardTextParagraph source in rich.Paragraphs)
            {
                var paragraph = new Paragraph { Margin = new Thickness(source.LeftIndent, 0, 0, 0),
                    TextIndent = source.FirstLineIndent, TextAlignment = (TextAlignment)source.Alignment };
                paragraph.SetValue(LineSpacingProperty, source.LineSpacing);
                paragraph.SetValue(MarkerProperty, source.Marker);
                foreach (BoardTextRun run in source.Runs)
                {
                    Run inline = CreateRun(run);
                    BoardTextEffects effects = run.Effects ?? element.TextEffects;
                    inline.SetValue(EffectsProperty, effects?.Clone());
                    inline.Foreground = RenderingBrush(run, effects, effectLayer);
                    if (effectLayer == null && effects?.HasDecoration == true)
                        inline.TextEffects = new TextEffectCollection { new TextEffect(null, Brushes.Transparent, null, 0, int.MaxValue) };
                    paragraph.Inlines.Add(inline);
                }
                if (effectLayer != null) paragraph.Foreground = Brushes.Transparent;
                UpdateLineHeight(paragraph);
                if (source.Marker == BoardTextMarker.None)
                {
                    document.Blocks.Add(paragraph);
                    currentList = null;
                }
                else
                {
                    if (currentList == null || previousMarker != source.Marker)
                    {
                        currentList = new System.Windows.Documents.List
                        {
                            MarkerStyle = ToMarkerStyle(source.Marker), Margin = new Thickness(0),
                            Padding = new Thickness(28, 0, 0, 0)
                        };
                        currentList.SetValue(MarkerProperty, source.Marker);
                        document.Blocks.Add(currentList);
                    }
                    currentList.ListItems.Add(new ListItem(paragraph) { Margin = new Thickness(0), Padding = new Thickness(0) });
                }
                previousMarker = source.Marker;
            }
            return document;
        }

        private static Run CreateRun(BoardTextRun source)
        {
            var run = new Run(source.Text)
            {
                FontFamily = new FontFamily(source.FontFamily),
                FontSize = source.FontSize * (source.Script == BoardTextScript.Normal ? 1 : 0.65),
                FontWeight = source.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = source.Italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = Brush(source.Color),
                BaselineAlignment = source.Script == BoardTextScript.Superscript ? BaselineAlignment.Superscript :
                    source.Script == BoardTextScript.Subscript ? BaselineAlignment.Subscript : BaselineAlignment.Baseline,
                TextDecorations = Decorations(source.Underline, source.Strikethrough)
            };
            return run;
        }

        public static TextDecorationCollection Decorations(bool underline, bool strike)
        {
            var result = new TextDecorationCollection();
            if (underline) result.Add(TextDecorations.Underline[0]);
            if (strike) result.Add(TextDecorations.Strikethrough[0]);
            return result;
        }

        public static BoardRichText Read(FlowDocument document)
        {
            var result = new BoardRichText();
            ReadBlocks(document.Blocks, result.Paragraphs, BoardTextMarker.None, 0);
            if (result.Paragraphs.Count == 0)
                result.Paragraphs.Add(new BoardTextParagraph { Runs = new List<BoardTextRun> { ReadStyle(document, string.Empty) } });
            return result;
        }

        private static void ReadBlocks(BlockCollection blocks, List<BoardTextParagraph> output, BoardTextMarker marker, double indent)
        {
            foreach (Block block in blocks)
            {
                var paragraph = block as Paragraph;
                if (paragraph != null)
                {
                    var item = new BoardTextParagraph
                    {
                        Alignment = (BoardTextAlignment)paragraph.TextAlignment,
                        LineSpacing = (double)paragraph.GetValue(LineSpacingProperty),
                        LeftIndent = Math.Max(0, Math.Min(2000, (double.IsNaN(paragraph.Margin.Left) ? 0 : paragraph.Margin.Left) + indent)),
                        FirstLineIndent = Math.Max(-2000, Math.Min(2000, paragraph.TextIndent)), Marker = marker
                    };
                    ReadInlines(paragraph.Inlines, item.Runs);
                    if (item.Runs.Count == 0)
                        item.Runs.Add(ReadStyle(paragraph.Inlines.FirstInline ?? (DependencyObject)paragraph, string.Empty));
                    output.Add(item);
                }
                var list = block as System.Windows.Documents.List;
                if (list != null)
                {
                    var listMarker = (BoardTextMarker)list.GetValue(MarkerProperty);
                    if (listMarker == BoardTextMarker.None) listMarker = FromMarkerStyle(list.MarkerStyle);
                    foreach (ListItem item in list.ListItems)
                        ReadBlocks(item.Blocks, output, listMarker, indent + (marker == BoardTextMarker.None ? 0 : 28));
                }
                var section = block as Section;
                if (section != null) ReadBlocks(section.Blocks, output, marker, indent);
                var table = block as Table;
                if (table != null)
                    foreach (TableRowGroup group in table.RowGroups)
                        foreach (TableRow row in group.Rows)
                            foreach (TableCell cell in row.Cells) ReadBlocks(cell.Blocks, output, marker, indent);
            }
        }

        private static void ReadInlines(InlineCollection inlines, List<BoardTextRun> output)
        {
            ReadInlines(inlines, output, null);
        }

        private static void ReadInlines(InlineCollection inlines, List<BoardTextRun> output, BoardTextRun inheritedStyle)
        {
            foreach (Inline inline in inlines)
            {
                var span = inline as Span;
                if (span != null)
                {
                    BoardTextRun spanStyle = ReadStyle(span, string.Empty);
                    if (span.ReadLocalValue(Inline.TextDecorationsProperty) == DependencyProperty.UnsetValue)
                    {
                        spanStyle.Underline = inheritedStyle?.Underline == true;
                        spanStyle.Strikethrough = inheritedStyle?.Strikethrough == true;
                    }
                    ReadInlines(span.Inlines, output, spanStyle);
                    continue;
                }
                var run = inline as Run;
                string text = run != null ? run.Text : inline is LineBreak ? "\n" : string.Empty;
                if (text.Length == 0) continue;
                BoardTextRun item = ReadStyle(inline, text);
                if (inheritedStyle != null && inline.ReadLocalValue(Inline.TextDecorationsProperty) == DependencyProperty.UnsetValue)
                {
                    item.Underline = inheritedStyle.Underline;
                    item.Strikethrough = inheritedStyle.Strikethrough;
                }
                if (output.Count > 0 && output[output.Count - 1].SameStyle(item)) output[output.Count - 1].Text += text;
                else output.Add(item);
            }
        }

        public static BoardTextRun ReadStyle(DependencyObject source, string text)
        {
            var baseline = (BaselineAlignment)source.GetValue(Inline.BaselineAlignmentProperty);
            var script = baseline == BaselineAlignment.Superscript ? BoardTextScript.Superscript :
                baseline == BaselineAlignment.Subscript ? BoardTextScript.Subscript : BoardTextScript.Normal;
            var decorations = source.GetValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            string family = ((FontFamily)source.GetValue(TextElement.FontFamilyProperty)).Source;
            return new BoardTextRun
            {
                Text = text, FontFamily = BoardElement.IsValidFontFamily(family) ? family : BoardElement.DefaultFontFamily,
                FontSize = Math.Max(1, Math.Min(1000, (double)source.GetValue(TextElement.FontSizeProperty) /
                    (script == BoardTextScript.Normal ? 1 : 0.65))),
                Color = ReadColor(source.GetValue(TextElement.ForegroundProperty) as Brush),
                Bold = (FontWeight)source.GetValue(TextElement.FontWeightProperty) >= FontWeights.SemiBold,
                Italic = (FontStyle)source.GetValue(TextElement.FontStyleProperty) != FontStyles.Normal,
                Underline = decorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true,
                Strikethrough = decorations?.Any(d => d.Location == TextDecorationLocation.Strikethrough) == true, Script = script,
                Effects = (source.GetValue(EffectsProperty) as BoardTextEffects)?.Clone()
            };
        }

        public static IEnumerable<Paragraph> Paragraphs(FlowDocument document)
        {
            return EnumerateParagraphs(document.Blocks);
        }

        private static IEnumerable<Paragraph> EnumerateParagraphs(BlockCollection blocks)
        {
            foreach (Block block in blocks)
            {
                if (block is Paragraph paragraph) yield return paragraph;
                if (block is System.Windows.Documents.List list)
                    foreach (ListItem item in list.ListItems)
                        foreach (Paragraph child in EnumerateParagraphs(item.Blocks)) yield return child;
                if (block is Section section)
                    foreach (Paragraph child in EnumerateParagraphs(section.Blocks)) yield return child;
            }
        }

        public static void UpdateLineHeight(Paragraph paragraph)
        {
            var runs = new List<BoardTextRun>();
            ReadInlines(paragraph.Inlines, runs);
            double size = runs.Count == 0 ? paragraph.Inlines.FirstInline?.FontSize ?? paragraph.FontSize : runs.Max(r => r.FontSize);
            paragraph.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            paragraph.LineHeight = size * 1.2 * (double)paragraph.GetValue(LineSpacingProperty);
        }

        public static RichTextBox CreateView(BoardElement element, BoardTextEffects effectLayer = null)
        {
            return new BoardRichTextBox(CreateDocument(element, effectLayer))
            {
                Model = element, EffectLayer = effectLayer,
                IsReadOnly = true, IsHitTestVisible = false, Focusable = false,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(6),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalAlignment = VerticalAlignment.Top, Width = Math.Max(1, element.Width),
                MaxHeight = Math.Max(1, element.Height)
            };
        }

        public static void AlignView(RichTextBox view, BoardElement element)
        {
            view.Margin = new Thickness(0);
            view.Width = Math.Max(1, element.Width);
            view.MaxHeight = Math.Max(1, element.Height);
            if (element.TextDirection != BoardTextDirection.Horizontal)
            {
                view.Height = Math.Max(1, element.Height);
                view.VerticalAlignment = VerticalAlignment.Top;
                return;
            }
            view.Height = double.NaN;
            view.VerticalAlignment = element.TextVerticalAlignment == BoardTextVerticalAlignment.Top ? VerticalAlignment.Top :
                element.TextVerticalAlignment == BoardTextVerticalAlignment.Bottom ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        }

        public static Brush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color ?? "#FF202733"));

        public static Brush RenderingBrush(BoardTextRun run, BoardTextEffects effects, BoardTextEffects layer)
        {
            if (layer != null && !layer.Equals(effects)) return Brushes.Transparent;
            string color = effects?.FillColor ?? run.Color;
            Brush brush = effects?.GradientColor == null ? Brush(color) : new LinearGradientBrush(
                ((SolidColorBrush)Brush(color)).Color, ((SolidColorBrush)Brush(effects.GradientColor)).Color, 90);
            if (brush is GradientBrush gradient && effects.GradientMiddleColor != null)
                gradient.GradientStops.Add(new GradientStop(((SolidColorBrush)Brush(effects.GradientMiddleColor)).Color, 0.5));
            if (effects != null && effects.Texture != BoardTextTexture.None)
                brush = TextureBrush(effects.Texture);
            if (layer == null && effects != null && !effects.HasDecoration) brush.Opacity = effects.Opacity;
            // Preserve the source color through editor formatting and brush clones.
            brush.SetValue(OriginalColorProperty, run.Color);
            return brush;
        }

        private static Brush TextureBrush(BoardTextTexture texture)
        {
            BitmapSource image;
            lock (TextureImageCacheLock)
            {
                if (!TextureImageCache.TryGetValue(texture, out image))
                {
                    image = CreateTextureTile(texture);
                    image.Freeze();
                    TextureImageCache.Add(texture, image);
                }
            }

            return new ImageBrush(image)
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.Fill,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, image.PixelWidth, image.PixelHeight),
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect(0, 0, 1, 1)
            };
        }

        // Generate the three tiles locally at the dimensions used by the clipboard format.
        private static BitmapSource CreateTextureTile(BoardTextTexture texture)
        {
            const int width = 86, height = 50;
            var pixels = new int[width * height];
            var random = new Random(724);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                // Whole cycles in each direction keep both diagonals continuous at the tile edges.
                double u = 11.0 * x / width, v = 6.0 * y / height;
                int color;
                switch (texture)
                {
                    case BoardTextTexture.Speckle:
                        color = random.Next(5) == 0 ? 0x8FAADC : 0xFFFFFF;
                        break;
                    case BoardTextTexture.CrossHatch:
                        color = Math.Abs(u + v - Math.Round(u + v)) < 0.08 ||
                            Math.Abs(u - v - Math.Round(u - v)) < 0.08 ? 0x548235 : 0xA9D18E;
                        break;
                    case BoardTextTexture.Diagonal:
                        color = Math.Abs(u + v - Math.Round(u + v)) < 0.18 ? 0xF4B183 : 0xF8CBAD;
                        break;
                    default: throw new ArgumentOutOfRangeException(nameof(texture));
                }
                pixels[y * width + x] = color | unchecked((int)0xFF000000);
            }
            return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        }

        private static string ReadColor(Brush brush)
        {
            if (brush?.GetValue(OriginalColorProperty) is string original) return original;
            if (brush is SolidColorBrush solid) return solid.Color.ToString();
            if (brush is GradientBrush gradient && gradient.GradientStops.Count > 0) return gradient.GradientStops[0].Color.ToString();
            if (brush is DrawingBrush texture && texture.Drawing is DrawingGroup tile &&
                tile.Children.FirstOrDefault() is GeometryDrawing background)
                return ReadColor(background.Brush);
            return "#FF202733";
        }

        private static TextMarkerStyle ToMarkerStyle(BoardTextMarker marker)
        {
            switch (marker)
            {
                case BoardTextMarker.Decimal: return TextMarkerStyle.Decimal;
                case BoardTextMarker.UpperLatin: return TextMarkerStyle.UpperLatin;
                case BoardTextMarker.LowerLatin: return TextMarkerStyle.LowerLatin;
                case BoardTextMarker.Square: return TextMarkerStyle.Square;
                case BoardTextMarker.Circle: case BoardTextMarker.Parenthesis: case BoardTextMarker.Triangle:
                case BoardTextMarker.Check: case BoardTextMarker.Star: return TextMarkerStyle.None;
                default: return TextMarkerStyle.Disc;
            }
        }

        private static BoardTextMarker FromMarkerStyle(TextMarkerStyle marker)
        {
            switch (marker)
            {
                case TextMarkerStyle.Decimal: return BoardTextMarker.Decimal;
                case TextMarkerStyle.UpperLatin: return BoardTextMarker.UpperLatin;
                case TextMarkerStyle.LowerLatin: return BoardTextMarker.LowerLatin;
                case TextMarkerStyle.Square: case TextMarkerStyle.Box: return BoardTextMarker.Square;
                case TextMarkerStyle.Circle: return BoardTextMarker.Circle;
                case TextMarkerStyle.None: return BoardTextMarker.None;
                default: return BoardTextMarker.Disc;
            }
        }
    }
}

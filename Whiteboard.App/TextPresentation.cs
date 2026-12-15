using System;
using System.Collections.Generic;
using System.Windows;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class TextPresentationView : Grid
    {
        private readonly BoardElement _element;
        private readonly RichTextBox _text;
        private readonly bool _showMask;
        private readonly Grid _content = new Grid();
        private Geometry _maskReveal;

        public TextPresentationView(BoardElement element, RichTextBox text, bool showMask)
        {
            _element = element;
            _text = text;
            _showMask = showMask;
            Width = Math.Max(1, element.Width);
            Height = Math.Max(1, element.Height);
            Children.Add(_content);
            _content.Children.Add(_text);
            Refresh();
        }

        public void SetMaskReveal(Geometry revealed)
        {
            _maskReveal = revealed;
            UpdateMask();
        }

        public void SetAnimatedColors(string textColor, string fillColor)
        {
            if (!string.IsNullOrWhiteSpace(textColor))
                new TextRange(_text.Document.ContentStart, _text.Document.ContentEnd)
                    .ApplyPropertyValue(TextElement.ForegroundProperty, RichTextAdapter.Brush(textColor));
            _content.Background = string.IsNullOrWhiteSpace(fillColor)
                ? string.IsNullOrWhiteSpace(_element.FillColor) ? Brushes.Transparent : RichTextAdapter.Brush(_element.FillColor)
                : RichTextAdapter.Brush(fillColor);
        }

        private void UpdateMask()
        {
            bool masked = _showMask && _element.TextEffects?.Masked == true;
            _content.Clip = masked ? _maskReveal ?? Geometry.Empty : null;
            if (Children.Count > 1) Children.RemoveAt(1);
            if (masked && _maskReveal == null)
                Children.Add(new Rectangle { Stroke = new SolidColorBrush(Color.FromRgb(226, 230, 234)),
                    StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 5, 4 }, IsHitTestVisible = false });
        }

        public void Refresh()
        {
            Width = Math.Max(1, _element.Width);
            Height = Math.Max(1, _element.Height);
            _content.Background = string.IsNullOrWhiteSpace(_element.FillColor)
                ? Brushes.Transparent : RichTextAdapter.Brush(_element.FillColor);
            _text.Width = Width;
            _text.MaxHeight = Height;
            RichTextAdapter.AlignView(_text, _element);
            // Keep the active editor attached while refreshing effects so IME composition retains focus.
            while (_content.Children.Count > 1) _content.Children.RemoveAt(0);
            var rich = _element.RichText ?? BoardRichText.FromPlainText(_element);
            foreach (BoardTextEffects effect in rich.Paragraphs.SelectMany(p => p.Runs).Select(r => r.Effects ?? _element.TextEffects)
                .Where(fx => fx?.HasDecoration == true).Distinct())
            {
                RichTextBox layer = RichTextAdapter.CreateView(_element, effect);
                RichTextAdapter.AlignView(layer, _element);
                FrameworkElement decorated = TextPresentation.Decorate(_element, layer, effect);
                decorated.IsHitTestVisible = false;
                _content.Children.Insert(_content.Children.Count - 1, decorated);
            }
            UpdateMask();
        }
    }

    internal static class TextPresentation
    {
        public static FrameworkElement Create(BoardElement element, RichTextBox text, bool showMask = true)
        {
            return new TextPresentationView(element, text, showMask);
        }

        public static TextPresentationView FindView(FrameworkElement text)
        {
            for (FrameworkElement current = text; current != null; current = current.Parent as FrameworkElement)
                if (current is TextPresentationView view) return view;
            return null;
        }

        internal static FrameworkElement Decorate(BoardElement element, RichTextBox text, BoardTextEffects effects)
        {
            var panel = new Grid { Width = Math.Max(1, element.Width), Height = Math.Max(1, element.Height), ClipToBounds = false };
            var glyphs = new Grid { Width = panel.Width, Height = panel.Height };
            glyphs.Children.Add(text);
            glyphs.Measure(new Size(panel.Width, panel.Height));
            glyphs.Arrange(new Rect(0, 0, panel.Width, panel.Height));
            glyphs.UpdateLayout();
            Rect textBounds = effects.ReflectionOpacity > 0 || effects.PerspectiveOpacity > 0
                ? TextBounds(element, text, glyphs, effects) : Rect.Empty;
            var content = new Grid { Width = panel.Width, Height = panel.Height };
            if (effects.HaloColor != null && effects.HaloRadius > 0 && effects.HaloOpacity > 0)
            {
                content.Children.Add(new Rectangle
                {
                    Fill = RichTextAdapter.Brush(effects.HaloColor), IsHitTestVisible = false,
                    Opacity = effects.HaloOpacity,
                    OpacityMask = new VisualBrush(glyphs) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = new Rect(0, 0, panel.Width, panel.Height) },
                    Effect = new BlurEffect { Radius = effects.HaloRadius, RenderingBias = RenderingBias.Quality }
                });
            }
            if (effects.OutlineColor != null && effects.OutlineWidth > 0)
            {
                Color outlineColor = ((SolidColorBrush)RichTextAdapter.Brush(effects.OutlineColor)).Color;
                var outline = new Grid { Opacity = outlineColor.A / 255d };
                Brush outlineBrush = new SolidColorBrush(Color.FromRgb(outlineColor.R, outlineColor.G, outlineColor.B));
                foreach (Vector offset in OutlineOffsets())
                {
                    outline.Children.Add(new Rectangle
                    {
                        Fill = outlineBrush, IsHitTestVisible = false,
                        OpacityMask = new VisualBrush(glyphs) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                            Viewbox = new Rect(0, 0, panel.Width, panel.Height) },
                        RenderTransform = new TranslateTransform(offset.X * effects.OutlineWidth / 2, offset.Y * effects.OutlineWidth / 2)
                    });
                }
                content.Children.Add(outline);
            }
            content.Children.Add(glyphs);
            if (effects.ShadowColor != null)
                content.Effect = new DropShadowEffect
                {
                    Color = ((SolidColorBrush)RichTextAdapter.Brush(effects.ShadowColor)).Color,
                    Direction = effects.ShadowAngle, BlurRadius = effects.ShadowBlur,
                    ShadowDepth = effects.ShadowDistance, Opacity = effects.ShadowOpacity,
                    RenderingBias = RenderingBias.Quality
                };
            content.Opacity = effects.Opacity;
            if (effects.Skew != 0) content.RenderTransform = new SkewTransform(effects.Skew, 0, 0, panel.Height / 2);
            if (!textBounds.IsEmpty && effects.PerspectiveColor != null && effects.PerspectiveDepth > 0 && effects.PerspectiveOpacity > 0)
            {
                double angle = Math.Max(1, Math.Min(179, effects.PerspectiveAngle)) * Math.PI / 180;
                double shear = effects.PerspectiveDepth / Math.Tan(angle);
                panel.Children.Add(new Rectangle
                {
                    Width = textBounds.Width, Height = textBounds.Height,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Fill = RichTextAdapter.Brush(effects.PerspectiveColor),
                    OpacityMask = new VisualBrush(glyphs) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = textBounds },
                    Opacity = effects.PerspectiveOpacity * effects.Opacity,
                    Effect = new BlurEffect { Radius = effects.PerspectiveBlur, RenderingBias = RenderingBias.Quality },
                    RenderTransform = new MatrixTransform(1, 0, shear, -effects.PerspectiveDepth,
                        textBounds.Left - shear * textBounds.Height,
                        textBounds.Bottom + effects.PerspectiveDepth * textBounds.Height),
                    IsHitTestVisible = false
                });
            }
            panel.Children.Add(content);
            if (!textBounds.IsEmpty && effects.ReflectionOpacity > 0 && effects.ReflectionLength > 0)
            {
                var reflection = new Rectangle
                {
                    Width = textBounds.Width, Height = textBounds.Height,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Fill = new VisualBrush(content) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = textBounds }, IsHitTestVisible = false,
                    RenderTransform = new TransformGroup
                    {
                        Children = new TransformCollection { new ScaleTransform(1, -1),
                            new TranslateTransform(textBounds.Left, textBounds.Bottom + textBounds.Height + effects.ReflectionDistance) }
                    },
                    OpacityMask = new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Colors.Transparent, 0),
                        new GradientStop(Colors.Transparent, 1 - effects.ReflectionLength),
                        new GradientStop(Color.FromArgb((byte)(effects.ReflectionOpacity * 255), 0, 0, 0), 1)
                    }, new Point(0, 0), new Point(0, 1))
                };
                panel.Children.Add(reflection);
            }
            return panel;
        }

        private static Rect TextBounds(BoardElement element, RichTextBox text, FrameworkElement target, BoardTextEffects effects)
        {
            Rect bounds = Rect.Empty;
            if (element.TextDirection != BoardTextDirection.Horizontal)
            {
                var layout = new VerticalTextLayout(element.RichText ?? BoardRichText.FromPlainText(element),
                    element.Width, element.Height, element.TextDirection, element.TextVerticalAlignment,
                    VisualTreeHelper.GetDpi(text).PixelsPerDip, element.TextEffects, effects);
                foreach (VerticalTextLayout.Cell cell in layout.Cells.Where(cell => cell.MatchesEffectLayer)) bounds.Union(cell.Bounds);
                return bounds;
            }
            Vector origin = (Vector)text.TranslatePoint(new Point(), target);
            foreach (Run run in RichTextAdapter.Paragraphs(text.Document).SelectMany(paragraph => paragraph.Inlines.OfType<Run>()))
            {
                if (!effects.Equals(run.GetValue(RichTextAdapter.EffectsProperty)) || string.IsNullOrWhiteSpace(run.Text)) continue;
                for (TextPointer position = run.ContentStart; position != null && position.CompareTo(run.ContentEnd) < 0;
                    position = position.GetNextInsertionPosition(LogicalDirection.Forward))
                {
                    Rect first = position.GetCharacterRect(LogicalDirection.Forward);
                    TextPointer next = position.GetNextInsertionPosition(LogicalDirection.Forward);
                    if (next != null) first.Union(next.GetCharacterRect(LogicalDirection.Backward));
                    if (first.IsEmpty) continue;
                    first.Offset(origin);
                    bounds.Union(first);
                }
            }
            return bounds;
        }

        private static IEnumerable<Vector> OutlineOffsets()
        {
            const int steps = 24;
            for (int i = 0; i < steps; i++)
            {
                double angle = 2 * Math.PI * i / steps;
                yield return new Vector(Math.Cos(angle), Math.Sin(angle));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Windows;
using System.Linq;
using System.Windows.Controls;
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
            Refresh();
        }

        public void SetMaskReveal(Geometry revealed)
        {
            _maskReveal = revealed;
            UpdateMask();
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
            _text.Width = Width;
            _text.MaxHeight = Height;
            RichTextAdapter.AlignView(_text, _element);
            Children.Clear();
            _content.Children.Clear();
            Children.Add(_content);
            var rich = _element.RichText ?? BoardRichText.FromPlainText(_element);
            foreach (BoardTextEffects effect in rich.Paragraphs.SelectMany(p => p.Runs).Select(r => r.Effects ?? _element.TextEffects)
                .Where(fx => fx?.HasDecoration == true).Distinct())
            {
                RichTextBox layer = RichTextAdapter.CreateView(_element, effect);
                RichTextAdapter.AlignView(layer, _element);
                FrameworkElement decorated = TextPresentation.Decorate(_element, layer, effect);
                decorated.IsHitTestVisible = false;
                _content.Children.Add(decorated);
            }
            _content.Children.Add(_text);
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
            var content = new Grid { Width = panel.Width, Height = panel.Height };
            if (effects.OutlineColor != null && effects.OutlineWidth > 0)
            {
                Brush outlineBrush = RichTextAdapter.Brush(effects.OutlineColor);
                foreach (Vector offset in OutlineOffsets())
                {
                    content.Children.Add(new Rectangle
                    {
                        Fill = outlineBrush, IsHitTestVisible = false,
                        OpacityMask = new VisualBrush(glyphs) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                            Viewbox = new Rect(0, 0, panel.Width, panel.Height) },
                        RenderTransform = new TranslateTransform(offset.X * effects.OutlineWidth, offset.Y * effects.OutlineWidth)
                    });
                }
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
            panel.Children.Add(content);
            if (effects.ReflectionOpacity > 0 && effects.ReflectionLength > 0)
            {
                var reflection = new Rectangle
                {
                    Width = panel.Width, Height = panel.Height, VerticalAlignment = VerticalAlignment.Top,
                    Fill = new VisualBrush(content) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = new Rect(0, 0, panel.Width, panel.Height) }, IsHitTestVisible = false,
                    RenderTransform = new TransformGroup
                    {
                        Children = new TransformCollection { new ScaleTransform(1, -1),
                            new TranslateTransform(0, panel.Height * 2 + effects.ReflectionDistance) }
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

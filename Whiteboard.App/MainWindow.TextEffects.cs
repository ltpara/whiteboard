using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;
using Whiteboard.Core.Commands;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, Geometry> _textMaskReveals = new Dictionary<string, Geometry>();
        private Dictionary<string, Geometry> _gestureMaskBefore;
        private int _textMaskSession;

        private readonly Dictionary<string, ObjectMaskView> _objectMasks = new Dictionary<string, ObjectMaskView>();

        private void ObjectMask_Click(object sender, RoutedEventArgs e)
        {
            var element = SingleTarget;
            if (_isTeachingMode || element?.SupportsObjectMask != true || element.IsLocked) return;
            bool before = element.ObjectMask, after = ObjectMaskCheckBox.IsChecked == true;
            if (before != after) _history.Execute(new UndoableCommand("设置对象蒙层",
                () => element.ObjectMask = after, () => element.ObjectMask = before));
        }

        private void EraseTextMasks(Point start, Point end, double radius)
        {
            if (!_isTeachingMode || _isPreviewMode) return;
            foreach (BoardElement element in _gesturePage.Elements)
            {
                if (!element.IsMasked || element.Opacity <= 0) continue;
                var pose = _playback?.Pose(element.Id) ?? PlaybackPose.Initial;
                if (pose.Hidden || pose.Opacity <= 0 || pose.Scale <= 0 || pose.Reveal <= 0) continue;
                var center = new Point(element.Width * element.PivotX, element.Height * element.PivotY);
                var inverse = new RotateTransform(-element.Rotation - pose.Rotation);
                var offset = new Point(element.Left + center.X + pose.X, element.Top + center.Y + pose.Y);
                Point first = center + inverse.Value.Transform(start - offset) / pose.Scale;
                Point last = center + inverse.Value.Transform(end - offset) / pose.Scale;
                double localRadius = radius / pose.Scale;
                var stroke = new GeometryGroup { FillRule = FillRule.Nonzero };
                stroke.Children.Add(new EllipseGeometry(first, localRadius, localRadius));
                stroke.Children.Add(new EllipseGeometry(last, localRadius, localRadius));
                if (first != last)
                    stroke.Children.Add(new LineGeometry(first, last).GetWidenedPathGeometry(new Pen(Brushes.Black, localRadius * 2)));
                var visible = new Rect(0, 0, element.Width * pose.Reveal, element.Height);
                if (!stroke.Bounds.IntersectsWith(visible)) continue;
                Geometry swept = Geometry.Combine(stroke, new RectangleGeometry(visible), GeometryCombineMode.Intersect, null);
                if (swept.IsEmpty()) continue;
                _textMaskReveals.TryGetValue(element.Id, out Geometry previous);
                if (!_gestureMaskBefore.ContainsKey(element.Id)) _gestureMaskBefore[element.Id] = previous;
                Geometry revealed = previous == null ? swept : Geometry.Combine(previous, swept, GeometryCombineMode.Union, null);
                revealed.Freeze();
                _textMaskReveals[element.Id] = revealed;
                RefreshTextMask(element.Id);
            }
        }

        private void RestoreTextMasks(Dictionary<string, Geometry> masks, int session)
        {
            if (session != _textMaskSession) return;
            foreach (var pair in masks)
            {
                if (pair.Value == null) _textMaskReveals.Remove(pair.Key);
                else _textMaskReveals[pair.Key] = pair.Value;
                RefreshTextMask(pair.Key);
            }
        }

        private void RefreshTextMask(string id)
        {
            _textMaskReveals.TryGetValue(id, out Geometry revealed);
            if (!_isTeachingMode) revealed = null;
            if (_objectMasks.TryGetValue(id, out var mask)) mask.Reveal(revealed);
            if (_textVisuals.TryGetValue(id, out RichTextBox text)) TextPresentation.FindView(text)?.SetMaskReveal(revealed);
        }

        private void TextDirection_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || TextDirectionCombo.SelectedIndex < 0) return;
            BoardElement element = FindElement(_selectedElementId);
            var direction = (BoardTextDirection)TextDirectionCombo.SelectedIndex;
            if (element == null || element.TextDirection == direction) return;
            EndCanvasTextEdit();
            ChangeWholeText(element, copy => copy.TextDirection = direction);
        }

        private void ChangeTextEffects(Action<BoardTextEffects> change)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (element == null || element.Type != BoardElementType.Text || element.IsLocked || _isTeachingMode || _isPreviewMode) return;
            ApplySelectedRichStyle(run =>
            {
                run.Effects = run.Effects ?? element.TextEffects?.Clone() ?? new BoardTextEffects();
                change(run.Effects);
                run.Effects.Validate();
            });
        }

        private void TextEffectToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_synchronizingProperties) return;
            var control = (CheckBox)sender;
            bool value = control.IsChecked == true;
            if (control == TextMaskCheckBox)
            {
                BoardElement element = FindElement(_selectedElementId);
                if (element == null) return;
                EndCanvasTextEdit();
                ChangeWholeText(element, copy =>
                {
                    copy.TextEffects = copy.TextEffects ?? new BoardTextEffects();
                    copy.TextEffects.Masked = value;
                });
                return;
            }
            ChangeTextEffects(fx =>
            {
                if (control == TextShadowCheckBox) fx.ShadowColor = value ? fx.ShadowColor ?? "#FF000000" : null;
                else if (control == TextOutlineCheckBox) fx.OutlineColor = value ? fx.OutlineColor ?? "#FF000000" : null;
                else if (control == TextGradientCheckBox) fx.GradientColor = value ? fx.GradientColor ?? "#FFFFFFFF" : null;
            });
        }

        private void TextEffectColor_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true })
            {
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                string color = "#FF" + dialog.Color.R.ToString("X2") + dialog.Color.G.ToString("X2") + dialog.Color.B.ToString("X2");
                string property = (string)((Button)sender).Tag;
                ChangeTextEffects(fx =>
                {
                    if (property == "ShadowColor") fx.ShadowColor = color;
                    else if (property == "OutlineColor") fx.OutlineColor = color;
                    else if (property == "GradientColor") fx.GradientColor = color;
                });
            }
        }

        private void TextEffectNumber_Changed(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_synchronizingProperties) return;
            var input = (TextBox)sender;
            BoardElement element = FindElement(_selectedElementId);
            if (element == null || !double.TryParse(input.Text, out double value) || double.IsNaN(value) || double.IsInfinity(value)) return;
            string property = (string)input.Tag;
            double maximum = property == "ShadowAngle" ? 360 : property == "OutlineWidth" ? 10 : property == "Skew" ? 45 : 100;
            value = Math.Max(property == "Skew" ? -45 : 0, Math.Min(maximum, value));
            if (property.EndsWith("Opacity", StringComparison.Ordinal) || property == "ReflectionLength") value /= 100;
            if (property == "Opacity") value = 1 - value;
            BoardTextEffects old = CurrentTextEffects(element);
            double previous = ReadEffectNumber(old, property);
            if (Math.Abs(previous - value) < 0.00001 && CurrentTextRuns(element).All(run =>
                Math.Abs(ReadEffectNumber(run.Effects ?? element.TextEffects ?? new BoardTextEffects(), property) - value) < 0.00001)) return;
            ChangeTextEffects(fx =>
            {
                switch (property)
                {
                    case "Opacity": fx.Opacity = value; break;
                    case "ShadowAngle": fx.ShadowAngle = value; break;
                    case "ShadowBlur": fx.ShadowBlur = value; break;
                    case "ShadowDistance": fx.ShadowDistance = value; break;
                    case "ShadowOpacity": fx.ShadowOpacity = value; break;
                    case "ReflectionOpacity": fx.ReflectionOpacity = value; break;
                    case "ReflectionLength": fx.ReflectionLength = value; break;
                    case "ReflectionDistance": fx.ReflectionDistance = value; break;
                    case "OutlineWidth": fx.OutlineWidth = value; break;
                    case "Skew": fx.Skew = value; break;
                }
            });
        }

        private static double ReadEffectNumber(BoardTextEffects fx, string property)
        {
            switch (property)
            {
                case "Opacity": return fx.Opacity;
                case "ShadowAngle": return fx.ShadowAngle;
                case "ShadowBlur": return fx.ShadowBlur;
                case "ShadowDistance": return fx.ShadowDistance;
                case "ShadowOpacity": return fx.ShadowOpacity;
                case "ReflectionOpacity": return fx.ReflectionOpacity;
                case "ReflectionLength": return fx.ReflectionLength;
                case "ReflectionDistance": return fx.ReflectionDistance;
                case "OutlineWidth": return fx.OutlineWidth;
                case "Skew": return fx.Skew;
                default: throw new ArgumentException("未知文字效果参数。", nameof(property));
            }
        }

        private void TextPreset_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || !(TextPresetCombo.SelectedItem is ComboBoxItem item)) return;
            BoardElement element = FindElement(_selectedElementId);
            if (element == null || element.IsLocked) return;
            string preset = (string)item.Tag;
            ApplySelectedRichStyle(run =>
            {
                if (preset == "None")
                {
                    run.Effects = null;
                    return;
                }
                var fx = new BoardTextEffects();
                run.Effects = fx;
                if (preset.Contains("Shadow"))
                {
                    bool first = preset == "BlueShadow0";
                    fx.FillColor = first ? "#FF5B9BD5" : "#FF2E75B6";
                    fx.ShadowColor = first ? "#FF333333" : "#FF71AADC";
                    fx.ShadowAngle = first ? 225 : 315;
                    fx.ShadowDistance = 6;
                    fx.ShadowBlur = 1;
                    fx.ShadowOpacity = first ? 0.4 : 0.6;
                    if (preset == "BlackShadow")
                    {
                        fx.FillColor = "#FF333333";
                        fx.ShadowColor = "#FF333333";
                        fx.ShadowBlur = 3;
                        fx.ShadowOpacity = 0.4;
                    }
                }
                if (preset.Contains("Frame")) { fx.OutlineColor = "#FFED7D31"; fx.OutlineWidth = 5; fx.FillColor = "#FFFFFFFF"; }
                if (preset.Contains("Halo"))
                {
                    bool green = preset.StartsWith("Green", StringComparison.Ordinal);
                    fx.FillColor = "#FFFFFFFF";
                    fx.HaloColor = green ? "#FF04D321" : "#FF81C4FF";
                    fx.HaloRadius = green ? 8 : 10;
                    fx.HaloOpacity = 1;
                    if (!green)
                    {
                        fx.OutlineColor = "#802E75B6";
                        fx.OutlineWidth = 2.5;
                    }
                }
                if (preset == "GreenFill" || preset == "OrangeFill")
                {
                    bool green = preset == "GreenFill";
                    fx.FillColor = green ? "#FFA9D18E" : "#FFF8CBAD";
                    fx.Texture = green ? BoardTextTexture.CrossHatch : BoardTextTexture.Diagonal;
                    fx.TextureColor = green ? "#FF548235" : "#FFF4B183";
                    fx.OutlineColor = green ? "#FF548235" : "#FFED7D31";
                    fx.OutlineWidth = green ? 0.5 : 1.6;
                    fx.ShadowColor = fx.OutlineColor;
                    fx.ShadowDistance = 6;
                    fx.ShadowBlur = 1;
                    fx.ShadowOpacity = 0.8;
                }
                if (preset == "BlueFill")
                {
                    fx.FillColor = "#FFFFFFFF";
                    fx.Texture = BoardTextTexture.Speckle;
                    fx.TextureColor = "#FF8FAADC";
                    fx.OutlineColor = "#FF4472C4";
                    fx.OutlineWidth = 2;
                }
                if (preset.Contains("Perspective"))
                {
                    bool green = preset == "GreenPerspective";
                    fx.FillColor = green ? "#FF92D050" : "#FFFFFFFF";
                    fx.OutlineColor = green ? "#FF385723" : "#80236BAD";
                    fx.OutlineWidth = 2;
                    fx.PerspectiveColor = green ? "#FFA9D18E" : "#FF236BAD";
                    fx.PerspectiveAngle = green ? 150 : 30;
                    fx.PerspectiveDepth = 0.3;
                    fx.PerspectiveBlur = 1;
                    fx.PerspectiveOpacity = 1;
                    if (!green)
                    {
                        fx.HaloColor = "#FF81C4FF";
                        fx.HaloRadius = 8;
                        fx.HaloOpacity = 1;
                    }
                }
                if (preset.Contains("Reflection"))
                {
                    bool blue = preset == "BlueReflection";
                    fx.FillColor = blue ? "#FF203864" : "#FFED7D31";
                    fx.ReflectionOpacity = blue ? 1 : 0.4;
                    fx.ReflectionLength = blue ? 0.7 : 0.3;
                    fx.ReflectionDistance = blue ? 5 : 8;
                    if (blue)
                    {
                        fx.GradientMiddleColor = "#FF4472C4";
                        fx.GradientColor = "#FF8FAADC";
                    }
                }
                if (preset.Contains("Gradient"))
                {
                    bool green = preset == "GreenGradient";
                    fx.FillColor = green ? "#FF70AD47" : "#FFFFC000";
                    fx.GradientMiddleColor = green ? "#FF70AD47" : "#FFFFD966";
                    fx.GradientColor = green ? "#FFE2F0D9" : "#FFFFF2CC";
                    fx.OutlineColor = green ? "#FF92D050" : "#FFFFC000";
                    fx.OutlineWidth = green ? 2 : 1;
                }
            });
        }

        private BoardTextEffects CurrentTextEffects(BoardElement element)
        {
            return _canvasTextEditor != null ?
                RichTextAdapter.ReadStyle(_canvasTextEditor.Selection.Start.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward).Parent, string.Empty).Effects ?? new BoardTextEffects() :
                element.RichText?.Paragraphs[0].Runs[0].Effects ?? element.TextEffects ?? new BoardTextEffects();
        }

        private void SyncTextEffectControls(BoardElement element)
        {
            TextDirectionCombo.SelectedIndex = (int)element.TextDirection;
            BoardTextEffects fx = CurrentTextEffects(element);
            TextPresetCombo.SelectedItem = null;
            TextShadowCheckBox.IsChecked = fx.ShadowColor != null;
            TextOutlineCheckBox.IsChecked = fx.OutlineColor != null;
            TextGradientCheckBox.IsChecked = fx.GradientColor != null;
            TextMaskCheckBox.IsChecked = element.TextEffects?.Masked == true;
            TextShadowAngleBox.Text = fx.ShadowAngle.ToString("0.##");
            TextShadowBlurBox.Text = fx.ShadowBlur.ToString("0.##");
            TextShadowDistanceBox.Text = fx.ShadowDistance.ToString("0.##");
            TextShadowOpacityBox.Text = (fx.ShadowOpacity * 100).ToString("0.##");
            TextReflectionOpacityBox.Text = (fx.ReflectionOpacity * 100).ToString("0.##");
            TextReflectionLengthBox.Text = (fx.ReflectionLength * 100).ToString("0.##");
            TextReflectionDistanceBox.Text = fx.ReflectionDistance.ToString("0.##");
            TextOutlineWidthBox.Text = fx.OutlineWidth.ToString("0.##");
            TextSkewBox.Text = fx.Skew.ToString("0.##");
            TextOpacityBox.Text = ((1 - fx.Opacity) * 100).ToString("0.##");
            var effects = CurrentTextRuns(element).Select(run => run.Effects ?? element.TextEffects ?? new BoardTextEffects()).ToList();
            if (effects.Select(effect => effect.ShadowColor != null).Distinct().Count() > 1) TextShadowCheckBox.IsChecked = null;
            if (effects.Select(effect => effect.OutlineColor != null).Distinct().Count() > 1) TextOutlineCheckBox.IsChecked = null;
            if (effects.Select(effect => effect.GradientColor != null).Distinct().Count() > 1) TextGradientCheckBox.IsChecked = null;
            foreach (TextBox input in new[] { TextShadowAngleBox, TextShadowBlurBox, TextShadowDistanceBox, TextShadowOpacityBox,
                TextReflectionOpacityBox, TextReflectionLengthBox, TextReflectionDistanceBox, TextOutlineWidthBox, TextSkewBox, TextOpacityBox })
                if (effects.Select(effect => ReadEffectNumber(effect, (string)input.Tag)).Distinct().Count() > 1) input.Text = string.Empty;
        }
    }
}

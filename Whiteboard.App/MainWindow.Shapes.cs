using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Whiteboard.Core.Models;
using Whiteboard.Core.Commands;
using ShapePath = System.Windows.Shapes.Path;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private static readonly string[] VectorNames = { "三角形", "梯形", "菱形", "平行四边形", "圆角矩形", "正多边形", "自定义多边形",
            "折线", "曲线", "自由曲线", "弧线", "双向箭头", "块状箭头", "弯曲箭头", "标注气泡", "流程处理", "流程判断", "开始或结束", "文档",
            "折角连接符", "五角星", "爱心", "扇形", "半圆", "角", "直角标记" };

        private void InitializeVectorMenu()
        {
            ShapeStroke.ItemsSource = new[] { 0d, 1, 1.5, 2, 3, 4, 6, 8, 12, 16, 20, 24 };
            PolygonSides.ItemsSource = Enumerable.Range(3, 62);
            PolygonSides.SelectedItem = 6;
            void Group(string name, VectorKind first, VectorKind last)
            {
                VectorGroups.Children.Add(new TextBlock { Text = name, Margin = new Thickness(6, 9, 6, 5), FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("SecondaryTextBrush"), FontSize = 12 });
                var grid = new UniformGrid { Columns = 5 };
                VectorGroups.Children.Add(grid);
                for (var kind = first; kind <= last; kind++)
                {
                    var sample = new VectorShape { Kind = kind };
                    if (sample.IsPath) sample.Points = new List<MotionPoint>
                    {
                        new MotionPoint { X = 0, Y = .7 }, new MotionPoint { X = .27, Y = 0 }, new MotionPoint { X = .57, Y = .5 },
                        new MotionPoint { X = .94, Y = .15 }, new MotionPoint { X = 1, Y = 1 }
                    };
                    var panel = new StackPanel();
                    panel.Children.Add(new ShapePath { Data = VectorView.Build(sample, new Rect(1, 1, 26, 20)),
                        Stroke = new SolidColorBrush(Color.FromRgb(46, 103, 167)), StrokeThickness = 1.5,
                        StrokeLineJoin = PenLineJoin.Round, Fill = sample.IsOpen ? null : Brushes.AliceBlue, HorizontalAlignment = HorizontalAlignment.Center });
                    panel.Children.Add(new TextBlock { Text = VectorNames[(int)kind], FontSize = 12, Margin = new Thickness(0, 4, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Center });
                    var button = new Button { Style = (Style)FindResource("ToolbarButton"), Content = panel,
                        Tag = kind, Height = 55, Padding = new Thickness(1), Margin = new Thickness(1), ToolTip = VectorNames[(int)kind] };
                    button.Click += Vector_Click;
                    grid.Children.Add(button);
                }
            }
            Group("多边形与圆角", VectorKind.Triangle, VectorKind.Polygon);
            Group("线条与箭头", VectorKind.Polyline, VectorKind.CurvedArrow);
            Group("标注与流程图", VectorKind.Balloon, VectorKind.Heart);
            Group("数学图形", VectorKind.Sector, VectorKind.RightAngle);
        }

        private static ShapeAppearance GetShapeStyle(BoardElement item) => item.Appearance?.Clone() ??
            new ShapeAppearance { Thickness = item.Vector == null ? 1 : 1.5 };

        private void UpdateShapePanel()
        {
            var item = SingleTarget;
            bool show = !_isTeachingMode && item?.IsClosedShape == true;
            ShapeAppearanceRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            ShapeAppearanceRow.IsEnabled = !item.IsLocked;
            var appearance = GetShapeStyle(item);
            ShapeStroke.SelectedItem = appearance.Thickness;
            ShapeGradient.SelectedIndex = appearance.GradientEnd == null ? 0 : appearance.Horizontal ? 2 : 1;
            ShapeOutlineSample.Background = RichTextAdapter.Brush(appearance.Outline);
            ShapeEndSample.Background = RichTextAdapter.Brush(appearance.GradientEnd ?? "#FFFFFF");
        }

        private void ShapeStyle_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null || _isTeachingMode || SingleTarget?.IsClosedShape != true) return;
            var appearance = GetShapeStyle(SingleTarget);
            if (sender == ShapeStroke && ShapeStroke.SelectedItem is double width) appearance.Thickness = width;
            else if (sender == ShapeGradient)
            {
                appearance.GradientEnd = ShapeGradient.SelectedIndex <= 0 ? null : appearance.GradientEnd ?? "#FFFFFF";
                appearance.Horizontal = ShapeGradient.SelectedIndex == 2;
                appearance.GradientKind = ShapeGradientKind.Linear;
                appearance.GradientAngle = appearance.Horizontal ? 0 : 90;
                if (appearance.GradientEnd == null) appearance.GradientStops = null;
            }
            else return;
            ApplyShapeStyle(appearance);
        }

        private void ShapeColor_Click(object sender, RoutedEventArgs e)
        {
            if (_isTeachingMode || SingleTarget?.IsClosedShape != true || SingleTarget.IsLocked) return;
            var appearance = GetShapeStyle(SingleTarget);
            bool outline = sender == ShapeOutline;
            var current = PictureView.Parse(outline ? appearance.Outline : appearance.GradientEnd ?? "#FFFFFF");
            using (var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true,
                Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B) })
            {
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                var c = dialog.Color;
                string color = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                if (outline) { appearance.Outline = color; if (appearance.Thickness == 0) appearance.Thickness = 1; }
                else SetGradientEnd(appearance, color);
            }
            ApplyShapeStyle(appearance);
        }

        private static void SetGradientEnd(ShapeAppearance appearance, string color)
        {
            appearance.GradientEnd = color;
            if (appearance.GradientStops?.Count > 0)
                appearance.GradientStops[appearance.GradientStops.Count - 1].Color = color;
        }

        internal void ApplyShapeStyle(ShapeAppearance style)
        {
            var item = SingleTarget;
            if (_isTeachingMode || item?.IsClosedShape != true || item.IsLocked) return;
            CommitSelectedTextEdit();
            style.Validate();
            var before = item.Appearance;
            var after = style.Clone();
            _history.Execute(new UndoableCommand("设置形状外观", () => item.Appearance = after, () => item.Appearance = before));
        }

        private void Vector_Click(object sender, RoutedEventArgs e)
        {
            if (_isTeachingMode || !(((Button)sender).Tag is VectorKind kind)) return;
            ShapeMenuPopup.IsOpen = false;
            var shape = new VectorShape { Kind = kind };
            if (kind == VectorKind.RegularPolygon) shape.Sides = (int)PolygonSides.SelectedItem;
            if (shape.IsPath)
            {
                var editor = new PathEditor(kind, VectorNames[(int)kind]) { Owner = this };
                WindowSizing.FitOnFirstShow(editor);
                if (editor.ShowDialog() == true) InsertVector(editor.Result, editor.Bounds.Size);
            }
            else InsertVector(shape, Size.Empty);
        }

        internal void InsertVector(VectorShape shape, Size size)
        {
            if (_isTeachingMode || shape == null) return;
            SetActiveTool(BoardTool.Select);
            var element = BoardElement.CreateVector(shape, 0, 0);
            if (!size.IsEmpty)
            {
                double scale = Math.Min(1, Math.Min(_document.CanvasWidth * .75 / size.Width, _document.CanvasHeight * .75 / size.Height));
                element.Width = Math.Max(1, size.Width * scale);
                element.Height = Math.Max(1, size.Height * scale);
            }
            else if (shape.Kind == VectorKind.Sector) element.Height = element.Width;
            else if (shape.Kind == VectorKind.Semicircle) element.Height = element.Width / 2;
            else if (shape.Kind == VectorKind.DoubleArrow) element.Height = 42;
            int offset = ActivePage.Elements.Count % 5 * 12;
            element.Left = Math.Max(0, Math.Min(_document.CanvasWidth - element.Width, (_document.CanvasWidth - element.Width) / 2 + offset));
            element.Top = Math.Max(0, Math.Min(_document.CanvasHeight - element.Height, (_document.CanvasHeight - element.Height) / 2 + offset));
            AddElement(element, "添加" + VectorNames[(int)shape.Kind]);
        }
    }
}

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ClassroomAi.Wpf
{
    internal enum TutorActionIconKind
    {
        Headphones,
        StandardDemo,
        Speaker,
        SlowSpeed,
        Microphone,
        Translate,
        Copy,
        Edit,
        UndoRedo
    }

    /// <summary>
    /// Crisp duotone WPF vector icons for conversation bubble and pronunciation action buttons,
    /// replacing monochrome Unicode symbol glyphs on .NET Framework 4.8.
    /// </summary>
    internal static class TutorActionIcons
    {
        private static readonly Brush BlueStroke = Freeze(Color.FromRgb(37, 99, 235));
        private static readonly Brush BlueFill = Freeze(Color.FromRgb(219, 234, 254));
        private static readonly Brush BlueBadgeBg = Freeze(Color.FromRgb(239, 246, 255));

        private static readonly Brush EmeraldStroke = Freeze(Color.FromRgb(5, 150, 105));
        private static readonly Brush EmeraldFill = Freeze(Color.FromRgb(209, 250, 229));
        private static readonly Brush EmeraldBadgeBg = Freeze(Color.FromRgb(236, 253, 245));

        private static readonly Brush TealStroke = Freeze(Color.FromRgb(13, 148, 136));
        private static readonly Brush TealFill = Freeze(Color.FromRgb(204, 251, 241));

        private static readonly Brush VioletStroke = Freeze(Color.FromRgb(124, 58, 237));
        private static readonly Brush VioletFill = Freeze(Color.FromRgb(237, 233, 254));

        private static readonly Brush IndigoStroke = Freeze(Color.FromRgb(79, 70, 229));
        private static readonly Brush IndigoFill = Freeze(Color.FromRgb(224, 231, 255));

        private static readonly Brush SlateStroke = Freeze(Color.FromRgb(71, 85, 105));
        private static readonly Brush SlateFill = Freeze(Color.FromRgb(226, 232, 240));

        private static readonly Brush RoseStroke = Freeze(Color.FromRgb(220, 38, 38));
        private static readonly Brush RoseFill = Freeze(Color.FromRgb(254, 226, 226));

        public static UIElement BuildButtonContent(TutorActionIconKind kind, string label, bool withBadge = false, double iconSize = 15)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            UIElement icon = withBadge
                ? BuildBadgedIcon(kind, iconSize + 7)
                : BuildVectorIcon(kind, iconSize);

            if (icon is FrameworkElement fe)
            {
                fe.VerticalAlignment = VerticalAlignment.Center;
                fe.Margin = new Thickness(0, 0, withBadge ? 6 : 5, 0);
            }
            panel.Children.Add(icon);

            panel.Children.Add(new TextBlock
            {
                Text = label ?? string.Empty,
                VerticalAlignment = VerticalAlignment.Center
            });
            return panel;
        }

        private static UIElement BuildBadgedIcon(TutorActionIconKind kind, double badgeSize)
        {
            Brush badgeBg;
            switch (kind)
            {
                case TutorActionIconKind.StandardDemo:
                    badgeBg = EmeraldBadgeBg;
                    break;
                case TutorActionIconKind.Headphones:
                default:
                    badgeBg = BlueBadgeBg;
                    break;
            }

            var border = new Border
            {
                Width = badgeSize,
                Height = badgeSize,
                CornerRadius = new CornerRadius(badgeSize / 2.0),
                Background = badgeBg,
                SnapsToDevicePixels = true,
                Child = BuildVectorIcon(kind, Math.Max(13, badgeSize - 7))
            };
            return border;
        }

        public static UIElement BuildVectorIcon(TutorActionIconKind kind, double size = 15)
        {
            var canvas = new Canvas
            {
                Width = 24,
                Height = 24,
                IsHitTestVisible = false
            };

            switch (kind)
            {
                case TutorActionIconKind.Headphones:
                    // Soft filled earcups + crisp headband arc + subtle inner play/wave accent
                    canvas.Children.Add(MakePath(
                        "M 4.5,14.5 A 2,2 0 0 1 6.5,12.5 L 7.5,12.5 A 1.5,1.5 0 0 1 9,14 L 9,18.5 A 1.5,1.5 0 0 1 7.5,20 L 6.5,20 A 2.5,2.5 0 0 1 4,17.5 Z " +
                        "M 19.5,14.5 A 2,2 0 0 0 17.5,12.5 L 16.5,12.5 A 1.5,1.5 0 0 0 15,14 L 15,18.5 A 1.5,1.5 0 0 0 16.5,20 L 17.5,20 A 2.5,2.5 0 0 0 20,17.5 Z",
                        fill: BlueFill, stroke: BlueStroke, thickness: 1.9));
                    canvas.Children.Add(MakePath(
                        "M 4,15 L 4,12 A 8,8 0 0 1 20,12 L 20,15",
                        fill: null, stroke: BlueStroke, thickness: 2.0));
                    canvas.Children.Add(MakePath(
                        "M 10.6,13.6 L 14.1,15.9 L 10.6,18.2 Z",
                        fill: BlueStroke, stroke: null, thickness: 0));
                    break;

                case TutorActionIconKind.StandardDemo:
                    // Crisp speaker cone + twin audio waves + sparkle star (modern standard pronunciation icon)
                    canvas.Children.Add(MakePath(
                        "M 3.5,9.5 L 7.5,9.5 L 12.2,5.6 A 0.7,0.7 0 0 1 13.3,6.15 L 13.3,17.85 A 0.7,0.7 0 0 1 12.2,18.4 L 7.5,14.5 L 3.5,14.5 A 1.3,1.3 0 0 1 2.2,13.2 L 2.2,10.8 A 1.3,1.3 0 0 1 3.5,9.5 Z",
                        fill: EmeraldFill, stroke: EmeraldStroke, thickness: 1.9));
                    canvas.Children.Add(MakePath(
                        "M 16.2,9.2 A 4.2,4.2 0 0 1 16.2,14.8",
                        fill: null, stroke: EmeraldStroke, thickness: 2.0));
                    canvas.Children.Add(MakePath(
                        "M 18.8,6.7 A 7.5,7.5 0 0 1 18.8,17.3",
                        fill: null, stroke: EmeraldStroke, thickness: 1.9));
                    // 4-point sparkle accent at top-right to signify standard clear demonstration
                    canvas.Children.Add(MakePath(
                        "M 19.6,2.0 L 20.2,3.6 L 21.8,4.2 L 20.2,4.8 L 19.6,6.4 L 19.0,4.8 L 17.4,4.2 L 19.0,3.6 Z",
                        fill: EmeraldStroke, stroke: null, thickness: 0));
                    break;

                case TutorActionIconKind.Speaker:
                    canvas.Children.Add(MakePath(
                        "M 4,9.5 L 8,9.5 L 12.6,5.7 A 0.7,0.7 0 0 1 13.7,6.25 L 13.7,17.75 A 0.7,0.7 0 0 1 12.6,18.3 L 8,14.5 L 4,14.5 A 1.3,1.3 0 0 1 2.7,13.2 L 2.7,10.8 A 1.3,1.3 0 0 1 4,9.5 Z",
                        fill: BlueFill, stroke: BlueStroke, thickness: 1.9));
                    canvas.Children.Add(MakePath(
                        "M 16.6,9.1 A 4.2,4.2 0 0 1 16.6,14.9",
                        fill: null, stroke: BlueStroke, thickness: 2.0));
                    canvas.Children.Add(MakePath(
                        "M 19.3,6.6 A 7.6,7.6 0 0 1 19.3,17.4",
                        fill: null, stroke: BlueStroke, thickness: 1.9));
                    break;

                case TutorActionIconKind.SlowSpeed:
                    // Clean stopwatch / pace dial with gentle needle + play rhythm accent
                    canvas.Children.Add(MakePath(
                        "M 12,5 A 8,8 0 1 0 12,21 A 8,8 0 1 0 12,5 Z",
                        fill: TealFill, stroke: TealStroke, thickness: 1.9));
                    canvas.Children.Add(MakePath(
                        "M 9.5,2.4 L 14.5,2.4 M 12,2.4 L 12,5",
                        fill: null, stroke: TealStroke, thickness: 2.0));
                    canvas.Children.Add(MakePath(
                        "M 12,9 L 12,13 L 15.2,14.8",
                        fill: null, stroke: TealStroke, thickness: 2.0));
                    break;

                case TutorActionIconKind.Microphone:
                    // Studio capsule microphone + cradle + stand
                    canvas.Children.Add(MakePath(
                        "M 12,3 A 3.2,3.2 0 0 0 8.8,6.2 L 8.8,11.6 A 3.2,3.2 0 0 0 15.2,11.6 L 15.2,6.2 A 3.2,3.2 0 0 0 12,3 Z",
                        fill: VioletFill, stroke: VioletStroke, thickness: 1.9));
                    canvas.Children.Add(MakePath(
                        "M 5.8,11.2 A 6.2,6.2 0 0 0 18.2,11.2 M 12,17.4 L 12,21 M 8.8,21 L 15.2,21",
                        fill: null, stroke: VioletStroke, thickness: 2.0));
                    break;

                case TutorActionIconKind.Translate:
                    // Crisp duotone bilingual translation glyph
                    canvas.Children.Add(MakePath(
                        "M 4,6 L 13,6 M 8.5,3.8 L 8.5,6 M 11.4,6 C 10.6,9.7 8.4,12.5 5,14.2 M 6.8,9.2 C 8.0,11.0 9.7,12.6 11.8,13.8",
                        fill: null, stroke: IndigoStroke, thickness: 1.95));
                    canvas.Children.Add(MakePath(
                        "M 12.8,19.8 L 16.4,10.8 L 20,19.8 M 14.0,17.0 L 18.8,17.0",
                        fill: null, stroke: IndigoStroke, thickness: 1.95));
                    break;

                case TutorActionIconKind.Copy:
                    // Clean layered document cards
                    canvas.Children.Add(MakePath(
                        "M 9.5,8.5 L 18,8.5 A 1.8,1.8 0 0 1 19.8,10.3 L 19.8,18.8 A 1.8,1.8 0 0 1 18,20.6 L 9.5,20.6 A 1.8,1.8 0 0 1 7.7,18.8 L 7.7,10.3 A 1.8,1.8 0 0 1 9.5,8.5 Z",
                        fill: SlateFill, stroke: SlateStroke, thickness: 1.85));
                    canvas.Children.Add(MakePath(
                        "M 5.2,15.5 L 4.8,15.5 A 1.8,1.8 0 0 1 3,13.7 L 3,5.2 A 1.8,1.8 0 0 1 4.8,3.4 L 13.3,3.4 A 1.8,1.8 0 0 1 15.1,5.2 L 15.1,5.7",
                        fill: null, stroke: SlateStroke, thickness: 1.85));
                    break;

                case TutorActionIconKind.Edit:
                    // Modern angled edit pencil with soft fill
                    canvas.Children.Add(MakePath(
                        "M 15.6,4.2 L 19.8,8.4 L 9.4,18.8 L 4.4,19.6 L 5.2,14.6 Z",
                        fill: BlueFill, stroke: BlueStroke, thickness: 1.9));
                    canvas.Children.Add(MakePath(
                        "M 13.5,6.3 L 17.7,10.5",
                        fill: null, stroke: BlueStroke, thickness: 1.7));
                    break;

                case TutorActionIconKind.UndoRedo:
                    // Crisp curved rewind / re-record arrow
                    canvas.Children.Add(MakePath(
                        "M 4.5,11.5 A 7.5,7.5 0 1 0 7.2,5.9 L 4.6,8.2",
                        fill: null, stroke: RoseStroke, thickness: 2.05));
                    canvas.Children.Add(MakePath(
                        "M 4.5,4.2 L 4.5,8.6 L 8.9,8.6",
                        fill: null, stroke: RoseStroke, thickness: 2.05));
                    break;
            }

            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Child = canvas,
                IsHitTestVisible = false
            };
        }

        private static Path MakePath(string geometryData, Brush fill, Brush stroke, double thickness)
        {
            var geometry = Geometry.Parse(geometryData);
            geometry.Freeze();
            return new Path
            {
                Data = geometry,
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = false
            };
        }

        private static Brush Freeze(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}

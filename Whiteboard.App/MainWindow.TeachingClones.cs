using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private bool IsTeachingClone(BoardElement item) => CanUseTeachingTools && item != null &&
            _teachingSession.TeachingClones.Contains(item.Id);

        private void CreateTeachingClone(BoardElement source)
        {
            if (!CanUseTeachingTools || source == null || source.Interaction?.Action != InteractionAction.CloneSelf) return;
            var session = _teachingSession;
            var page = ActivePage;
            var pose = _playback.Pose(source.Id);
            var copy = CloneElement(source, Guid.NewGuid().ToString("N"));
            copy.IsLocked = copy.InitiallyHidden = false;
            copy.Interaction = null;
            copy.GroupId = null;
            if (copy.MediaSettings != null) copy.MediaSettings.AutoPlay = false;
            copy.Rotation += pose.Rotation;
            double width = _document.CanvasWidth, height = _document.CanvasHeight;
            double fit = Math.Min(pose.Scale, Math.Min(width / Math.Max(1, copy.Width), height / Math.Max(1, copy.Height)));
            copy.Width *= fit;
            copy.Height *= fit;
            var center = new Point(source.Left + source.Width / 2 + pose.X, source.Top + source.Height / 2 + pose.Y);
            double x = center.X - copy.Width / 2, y = center.Y - copy.Height / 2;
            // Keep the original clickable, preferring an adjacent free spot before cascading overlaps.
            var occupied = page.Elements.Where(e => !_playback.Pose(e.Id).Hidden).Select(e => new Rect(e.Left, e.Top, e.Width, e.Height)).ToList();
            double dx = copy.Width + 12, dy = copy.Height + 12;
            var candidates = new[] { new Point(x + dx, y), new Point(x - dx, y), new Point(x, y + dy), new Point(x, y - dy),
                new Point(x + dx, y + dy), new Point(x - dx, y + dy), new Point(x + dx, y - dy), new Point(x - dx, y - dy) };
            int offset = 28 + 18 * (page.Elements.Count(e => session.TeachingClones.Contains(e.Id)) % 5);
            copy.Left = Math.Max(0, Math.Min(width - copy.Width, x + (center.X < width / 2 ? offset : -offset)));
            copy.Top = Math.Max(0, Math.Min(height - copy.Height, y + (center.Y < height / 2 ? offset : -offset)));
            foreach (var point in candidates)
            {
                var bounds = new Rect(point, new Size(copy.Width, copy.Height));
                if (bounds.Left < 0 || bounds.Top < 0 || bounds.Right > width || bounds.Bottom > height || occupied.Any(r => r.IntersectsWith(bounds))) continue;
                copy.Left = point.X;
                copy.Top = point.Y;
                break;
            }
            _history.Execute(new UndoableCommand("生成教具副本",
                () =>
                {
                    page.Elements.Add(copy);
                    session.TeachingClones.Add(copy.Id);
                    if (ActivePage == page) SelectOnly(copy.Id);
                },
                () =>
                {
                    page.Elements.Remove(copy);
                    session.TeachingClones.Remove(copy.Id);
                    if (ActivePage == page) SelectOnly(null);
                }));
        }

        private void AddCloneDeleteButton(Canvas adorner, BoardElement copy)
        {
            var button = new Button
            {
                Name = "RemoveClone", Content = "删除副本", Style = (Style)FindResource("PanelButton"),
                Width = 76, Height = 34, Padding = new Thickness(4, 2, 4, 2), Focusable = false
            };
            Canvas.SetLeft(button, Math.Max(-copy.Left, Math.Min(_document.CanvasWidth - copy.Left - button.Width, copy.Width - button.Width)));
            Canvas.SetTop(button, copy.Top + copy.Height + 48 <= _document.CanvasHeight ? copy.Height + 12 : copy.Top >= 48 ? -46 : 8);
            button.Click += (sender, e) => { e.Handled = true; DeleteTeachingClone(copy); };
            adorner.Children.Add(button);
        }

        private void DeleteTeachingClone(BoardElement copy)
        {
            if (!IsTeachingClone(copy) || copy != SingleTarget || _activeTool != BoardTool.Select) return;
            var page = ActivePage;
            var session = _teachingSession;
            int index = page.Elements.IndexOf(copy);
            if (index < 0) return;
            if (_playingId == copy.Id) CloseMediaPlayer();
            _history.Execute(new UndoableCommand("删除教具副本",
                () =>
                {
                    page.Elements.Remove(copy);
                    session.TeachingClones.Remove(copy.Id);
                    if (ActivePage == page) SelectOnly(null);
                },
                () =>
                {
                    page.Elements.Insert(Math.Min(index, page.Elements.Count), copy);
                    session.TeachingClones.Add(copy.Id);
                    if (ActivePage == page) SelectOnly(copy.Id);
                }));
        }
    }
}

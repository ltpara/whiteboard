using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Forms;

namespace Whiteboard.App
{
    internal static class WindowSizing
    {
        public static void FitOnFirstShow(Window window)
        {
            window.SourceInitialized += (sender, args) =>
            {
                var handle = new WindowInteropHelper(window).Handle;
                var source = HwndSource.FromHwnd(handle);
                var area = Screen.FromHandle(handle).WorkingArea;
                var transform = source.CompositionTarget.TransformFromDevice;
                var workArea = Rect.Transform(new Rect(area.X, area.Y, area.Width, area.Height), transform);
                FitToWorkArea(window, workArea);
            };
        }

        public static void FitToWorkArea(Window window, Rect workArea)
        {
            window.MinWidth = Math.Min(window.MinWidth, workArea.Width);
            window.MinHeight = Math.Min(window.MinHeight, workArea.Height);
            window.Width = Math.Min(window.Width, workArea.Width);
            window.Height = Math.Min(window.Height, workArea.Height);
            if (!double.IsNaN(window.Left))
                window.Left = Math.Max(workArea.Left, Math.Min(window.Left, workArea.Right - window.Width));
            if (!double.IsNaN(window.Top))
                window.Top = Math.Max(workArea.Top, Math.Min(window.Top, workArea.Bottom - window.Height));
        }
    }
}

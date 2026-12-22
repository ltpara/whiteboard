using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClassroomAi.Wpf
{
    public static class TutorDockLayoutHelper
    {
        private const uint MonitorDefaultToNearest = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int cbSize;
            public NativeRect rcMonitor;
            public NativeRect rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

        public static Rect GetHostWorkAreaDips(Window owner)
        {
            Rect fallback = SystemParameters.WorkArea;
            if (owner == null || !owner.IsLoaded) return fallback;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(owner).Handle;
                if (hwnd == IntPtr.Zero) return fallback;
                IntPtr monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
                if (monitor == IntPtr.Zero) return fallback;

                var info = new MonitorInfo { cbSize = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (!GetMonitorInfo(monitor, ref info)) return fallback;

                double scaleX = 1.0;
                double scaleY = 1.0;
                PresentationSource source = PresentationSource.FromVisual(owner);
                if (source?.CompositionTarget != null)
                {
                    Matrix toDevice = source.CompositionTarget.TransformToDevice;
                    if (toDevice.M11 > 0.1) scaleX = toDevice.M11;
                    if (toDevice.M22 > 0.1) scaleY = toDevice.M22;
                }

                double left = info.rcWork.Left / scaleX;
                double top = info.rcWork.Top / scaleY;
                double width = (info.rcWork.Right - info.rcWork.Left) / scaleX;
                double height = (info.rcWork.Bottom - info.rcWork.Top) / scaleY;
                if (width >= 320 && height >= 240)
                    return new Rect(left, top, width, height);
            }
            catch
            {
            }
            return fallback;
        }

        public static Rect ComputeDockedRightRect(Rect ownerBounds, Rect workArea, double widthRatio = 0.42, double minWidth = 460)
        {
            Rect host = ownerBounds.Width >= 320 && ownerBounds.Height >= 240 ? ownerBounds : workArea;
            double topMargin = 8;
            double bottomMargin = 8;
            double rightMargin = 8;

            double maxAvailableW = Math.Max(320, workArea.Width - 16);
            double maxAvailableH = Math.Max(320, workArea.Height - 16);
            double safeMinWidth = Math.Min(minWidth, maxAvailableW);

            double desiredWidth = Math.Round(host.Width * Math.Max(0.32, Math.Min(0.58, widthRatio)));
            double maxWidth = Math.Max(safeMinWidth, host.Width - 280);
            double width = Math.Max(safeMinWidth, Math.Min(desiredWidth, maxWidth));
            if (width > maxAvailableW)
                width = maxAvailableW;

            double height = Math.Max(Math.Min(420, maxAvailableH), host.Height - topMargin - bottomMargin);
            if (height > maxAvailableH)
                height = maxAvailableH;

            double left = host.Right - width - rightMargin;
            double top = host.Top + topMargin;

            if (left < workArea.Left + 8) left = workArea.Left + 8;
            if (left + width > workArea.Right - 8) left = Math.Max(workArea.Left + 8, workArea.Right - width - 8);
            if (top < workArea.Top + 8) top = workArea.Top + 8;
            if (top + height > workArea.Bottom - 8) top = Math.Max(workArea.Top + 8, workArea.Bottom - height - 8);

            return new Rect(left, top, width, height);
        }

        public static Rect ComputeClampedDialogRect(Rect workArea, double desiredWidth, double desiredHeight, Rect? ownerBounds = null)
        {
            double maxW = Math.Max(320, workArea.Width - 24);
            double maxH = Math.Max(280, workArea.Height - 24);
            double width = Math.Min(Math.Max(320, desiredWidth), maxW);
            double height = Math.Min(Math.Max(280, desiredHeight), maxH);

            Rect anchor = (ownerBounds.HasValue && ownerBounds.Value.Width >= 320 && ownerBounds.Value.Height >= 240)
                ? ownerBounds.Value
                : workArea;

            double left = anchor.Left + (anchor.Width - width) * 0.5;
            double top = anchor.Top + (anchor.Height - height) * 0.5;
            if (left < workArea.Left + 12) left = workArea.Left + 12;
            if (left + width > workArea.Right - 12) left = Math.Max(workArea.Left + 12, workArea.Right - width - 12);
            if (top < workArea.Top + 12) top = workArea.Top + 12;
            if (top + height > workArea.Bottom - 12) top = Math.Max(workArea.Top + 12, workArea.Bottom - height - 12);

            return new Rect(left, top, width, height);
        }

        public static void ApplyDockedRight(Window child, Window owner, double widthRatio = 0.42)
        {
            if (child == null) return;
            Rect workArea = GetHostWorkAreaDips(owner);
            Rect ownerBounds = GetEffectiveOwnerRect(owner, workArea);
            EnsureMinBoundsFitWorkArea(child, workArea);
            Rect target = ComputeDockedRightRect(ownerBounds, workArea, widthRatio, Math.Max(420, child.MinWidth));

            child.WindowState = WindowState.Normal;
            child.Left = target.Left;
            child.Top = target.Top;
            child.Width = target.Width;
            child.Height = target.Height;
        }

        public static void ApplyFloatingCenter(Window child, Window owner, double defaultWidth, double defaultHeight)
        {
            if (child == null) return;
            Rect workArea = GetHostWorkAreaDips(owner);
            Rect ownerBounds = GetEffectiveOwnerRect(owner, workArea);
            EnsureMinBoundsFitWorkArea(child, workArea);
            Rect target = ComputeClampedDialogRect(workArea, defaultWidth, defaultHeight, ownerBounds);

            child.WindowState = WindowState.Normal;
            child.Width = Math.Max(child.MinWidth, target.Width);
            child.Height = Math.Max(child.MinHeight, target.Height);
            child.Left = target.Left;
            child.Top = target.Top;
        }

        public static void FitOnFirstShow(Window window)
        {
            if (window == null) return;
            window.SourceInitialized += (sender, args) =>
            {
                Rect workArea = GetHostWorkAreaDips(window);
                window.MinWidth = Math.Min(window.MinWidth, workArea.Width);
                window.MinHeight = Math.Min(window.MinHeight, workArea.Height);
                window.Width = Math.Min(window.Width, workArea.Width);
                window.Height = Math.Min(window.Height, workArea.Height);
                if (!double.IsNaN(window.Left))
                    window.Left = Math.Max(workArea.Left, Math.Min(window.Left, workArea.Right - window.Width));
                if (!double.IsNaN(window.Top))
                    window.Top = Math.Max(workArea.Top, Math.Min(window.Top, workArea.Bottom - window.Height));
            };
        }

        public static void ClampDialogToWorkArea(Window dialog, Window owner)
        {
            if (dialog == null) return;
            Rect workArea = GetHostWorkAreaDips(owner ?? dialog);
            EnsureMinBoundsFitWorkArea(dialog, workArea);
            double desiredW = dialog.ActualWidth > 100 ? dialog.ActualWidth : (double.IsNaN(dialog.Width) ? 720 : dialog.Width);
            double desiredH = dialog.ActualHeight > 100 ? dialog.ActualHeight : (double.IsNaN(dialog.Height) ? 620 : dialog.Height);
            Rect target = ComputeClampedDialogRect(workArea, desiredW, desiredH, GetEffectiveOwnerRect(owner, workArea));
            dialog.Width = target.Width;
            dialog.Height = target.Height;
            dialog.Left = target.Left;
            dialog.Top = target.Top;
        }

        private static void EnsureMinBoundsFitWorkArea(Window window, Rect workArea)
        {
            double maxW = Math.Max(320, workArea.Width - 16);
            double maxH = Math.Max(320, workArea.Height - 16);
            if (window.MinWidth > maxW) window.MinWidth = maxW;
            if (window.MinHeight > maxH) window.MinHeight = maxH;
        }

        private static Rect GetEffectiveOwnerRect(Window owner, Rect fallbackWorkArea)
        {
            if (owner == null || !owner.IsLoaded)
                return fallbackWorkArea;
            if (owner.WindowState == WindowState.Maximized)
                return fallbackWorkArea;
            if (owner.ActualWidth >= 320 && owner.ActualHeight >= 240)
                return new Rect(owner.Left, owner.Top, owner.ActualWidth, owner.ActualHeight);
            return fallbackWorkArea;
        }
    }
}

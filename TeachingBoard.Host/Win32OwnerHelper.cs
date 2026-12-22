using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TeachingBoard.Host
{
    internal static class Win32OwnerHelper
    {
        private const int GwlHwndParent = -8;
        private const int DwmwaExtendedFrameBounds = 9;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        public static void BindExternalOwner(Window window, IntPtr externalOwnerHwnd)
        {
            if (window == null || externalOwnerHwnd == IntPtr.Zero || !IsWindow(externalOwnerHwnd))
                return;

            IntPtr childHwnd = new WindowInteropHelper(window).EnsureHandle();
            if (childHwnd == IntPtr.Zero || childHwnd == externalOwnerHwnd)
                return;

            if (IntPtr.Size == 8)
                SetWindowLongPtr64(childHwnd, GwlHwndParent, externalOwnerHwnd);
            else
                SetWindowLong32(childHwnd, GwlHwndParent, externalOwnerHwnd.ToInt32());
        }

        /// <summary>
        /// Aligns the frameless mini-board window seamlessly over the external host whiteboard window's exact bounds.
        /// </summary>
        public static bool SyncBoundsToOwner(Window window, IntPtr ownerHwnd)
        {
            if (window == null || ownerHwnd == IntPtr.Zero || !IsWindow(ownerHwnd) || IsIconic(ownerHwnd))
                return false;

            RECT rect;
            int hr = DwmGetWindowAttribute(ownerHwnd, DwmwaExtendedFrameBounds, out rect, Marshal.SizeOf(typeof(RECT)));
            if (hr != 0 && !GetWindowRect(ownerHwnd, out rect))
                return false;

            int pixelW = rect.Right - rect.Left;
            int pixelH = rect.Bottom - rect.Top;
            if (pixelW < 300 || pixelH < 200)
                return false;

            Matrix fromDevice = Matrix.Identity;
            PresentationSource source = PresentationSource.FromVisual(window);
            if (source?.CompositionTarget != null)
            {
                fromDevice = source.CompositionTarget.TransformFromDevice;
            }
            else
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(window);
                if (dpi.DpiScaleX > 0 && dpi.DpiScaleY > 0)
                    fromDevice = new Matrix(1.0 / dpi.DpiScaleX, 0, 0, 1.0 / dpi.DpiScaleY, 0, 0);
            }

            Point topLeft = fromDevice.Transform(new Point(rect.Left, rect.Top));
            Point bottomRight = fromDevice.Transform(new Point(rect.Right, rect.Bottom));

            window.WindowState = WindowState.Normal;
            window.Left = topLeft.X;
            window.Top = topLeft.Y;
            window.Width = Math.Max(window.MinWidth, bottomRight.X - topLeft.X);
            window.Height = Math.Max(window.MinHeight, bottomRight.Y - topLeft.Y);
            return true;
        }

        public static void BringToFront(Window window)
        {
            if (window == null) return;
            if (!window.IsVisible) window.Show();
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
            window.Activate();
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
                SetForegroundWindow(hwnd);
        }
    }
}

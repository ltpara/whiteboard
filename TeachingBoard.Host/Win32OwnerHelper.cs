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
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const uint DefaultDpi = 96;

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

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public static bool IsValidWindow(IntPtr hWnd) => hWnd != IntPtr.Zero && IsWindow(hWnd);

        public static bool IsValidWindow(long hWnd) => hWnd != 0 && IsValidWindow(new IntPtr(hWnd));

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
        /// Uses physical-pixel SetWindowPos when a window handle exists (accurate across mixed-DPI monitors)
        /// and falls back to the owner window's DPI scale for logical WPF coordinates.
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

            double ownerDpiScale = GetDpiScaleForOwner(ownerHwnd, window);
            int minPixelW = (int)Math.Ceiling(window.MinWidth * ownerDpiScale);
            int minPixelH = (int)Math.Ceiling(window.MinHeight * ownerDpiScale);
            int targetPixelW = Math.Max(minPixelW, pixelW);
            int targetPixelH = Math.Max(minPixelH, pixelH);

            window.WindowState = WindowState.Normal;

            IntPtr childHwnd = new WindowInteropHelper(window).EnsureHandle();
            if (childHwnd != IntPtr.Zero)
            {
                // Call twice if moving across monitors with different DPIs so WM_DPICHANGED cannot drift the final bounds.
                uint flags = SwpNoZOrder | SwpNoActivate;
                if (!SetWindowPos(childHwnd, IntPtr.Zero, rect.Left, rect.Top, targetPixelW, targetPixelH, flags))
                    return false;
                return SetWindowPos(childHwnd, IntPtr.Zero, rect.Left, rect.Top, targetPixelW, targetPixelH, flags);
            }

            window.Left = rect.Left / ownerDpiScale;
            window.Top = rect.Top / ownerDpiScale;
            window.Width = Math.Max(window.MinWidth, targetPixelW / ownerDpiScale);
            window.Height = Math.Max(window.MinHeight, targetPixelH / ownerDpiScale);
            return true;
        }

        private static double GetDpiScaleForOwner(IntPtr ownerHwnd, Window fallbackWindow)
        {
            try
            {
                uint dpi = GetDpiForWindow(ownerHwnd);
                if (dpi >= 72 && dpi <= 480)
                    return dpi / (double)DefaultDpi;
            }
            catch (EntryPointNotFoundException)
            {
            }
            catch (DllNotFoundException)
            {
            }

            PresentationSource source = PresentationSource.FromVisual(fallbackWindow);
            if (source?.CompositionTarget != null && source.CompositionTarget.TransformToDevice.M11 > 0)
                return source.CompositionTarget.TransformToDevice.M11;

            DpiScale fallback = VisualTreeHelper.GetDpi(fallbackWindow);
            return fallback.DpiScaleX > 0 ? fallback.DpiScaleX : 1.0;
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

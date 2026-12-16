using System;
using System.Windows;

namespace Whiteboard.App
{
    internal enum CompanionDockMode
    {
        FloatingCenter = 0,
        DockedRight = 1,
        MinimizedToOrb = 2
    }

    internal static class WindowDockLayoutHelper
    {
        /// <summary>
        /// Computes a clean right-docked split-screen rectangle inside the owner window's bounds
        /// (default 42% width on the right, leaving ~58% on the left for whiteboard slides &amp; ink).
        /// </summary>
        public static Rect ComputeDockedRightRect(Rect ownerBounds, Rect workArea, double widthRatio = 0.42, double minWidth = 460)
        {
            Rect host = ownerBounds.Width >= 320 && ownerBounds.Height >= 240 ? ownerBounds : workArea;
            double topMargin = 8;
            double bottomMargin = 8;
            double rightMargin = 8;

            double desiredWidth = Math.Round(host.Width * Math.Max(0.32, Math.Min(0.58, widthRatio)));
            double maxWidth = Math.Max(minWidth, host.Width - 280);
            double width = Math.Max(minWidth, Math.Min(desiredWidth, maxWidth));
            if (width > workArea.Width - 16)
                width = Math.Max(360, workArea.Width - 16);

            double height = Math.Max(420, host.Height - topMargin - bottomMargin);
            if (height > workArea.Height - 16)
                height = Math.Max(420, workArea.Height - 16);

            double left = host.Right - width - rightMargin;
            double top = host.Top + topMargin;

            // Clamp safely within desktop work area
            if (left < workArea.Left + 8) left = workArea.Left + 8;
            if (left + width > workArea.Right - 8) left = Math.Max(workArea.Left + 8, workArea.Right - width - 8);
            if (top < workArea.Top + 8) top = workArea.Top + 8;
            if (top + height > workArea.Bottom - 8) top = Math.Max(workArea.Top + 8, workArea.Bottom - height - 8);

            return new Rect(left, top, width, height);
        }

        public static void ApplyDockedRight(Window child, Window owner, double widthRatio = 0.42)
        {
            if (child == null) return;
            Rect workArea = SystemParameters.WorkArea;
            Rect ownerBounds = GetEffectiveOwnerRect(owner, workArea);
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
            Rect workArea = SystemParameters.WorkArea;
            Rect ownerBounds = GetEffectiveOwnerRect(owner, workArea);

            double width = Math.Min(defaultWidth, workArea.Width - 32);
            double height = Math.Min(defaultHeight, workArea.Height - 32);
            double left = ownerBounds.Left + (ownerBounds.Width - width) * 0.5;
            double top = ownerBounds.Top + (ownerBounds.Height - height) * 0.5;

            if (left < workArea.Left + 12) left = workArea.Left + 12;
            if (top < workArea.Top + 12) top = workArea.Top + 12;

            child.WindowState = WindowState.Normal;
            child.Width = Math.Max(child.MinWidth, width);
            child.Height = Math.Max(child.MinHeight, height);
            child.Left = left;
            child.Top = top;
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

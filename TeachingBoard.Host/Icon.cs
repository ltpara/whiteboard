using System.Windows;

namespace TeachingBoard.Host
{
    public static class Icon
    {
        public static readonly DependencyProperty PathProperty =
            DependencyProperty.RegisterAttached(
                "Path",
                typeof(string),
                typeof(Icon),
                new PropertyMetadata(string.Empty));

        public static string GetPath(DependencyObject obj) => (string)obj.GetValue(PathProperty);
        public static void SetPath(DependencyObject obj, string value) => obj.SetValue(PathProperty, value);
    }
}

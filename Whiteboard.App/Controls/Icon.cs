using System.Windows;
using System.Windows.Media;

namespace Whiteboard.App.Controls
{
    /// <summary>
    /// Attached property that lets a button carry a vector icon path defined in XAML.
    /// </summary>
    public static class Icon
    {
        public static readonly DependencyProperty PathProperty = DependencyProperty.RegisterAttached(
            "Path", typeof(Geometry), typeof(Icon), new PropertyMetadata(null));

        public static void SetPath(DependencyObject element, Geometry value)
        {
            element.SetValue(PathProperty, value);
        }

        public static Geometry GetPath(DependencyObject element)
        {
            return (Geometry)element.GetValue(PathProperty);
        }
    }
}

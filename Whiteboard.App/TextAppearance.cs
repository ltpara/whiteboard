using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class TextAppearance
    {
        public static FontFamily GetFontFamily(BoardElement element)
        {
            return new FontFamily(BoardElement.IsValidFontFamily(element.FontFamily)
                ? element.FontFamily : BoardElement.DefaultFontFamily);
        }
    }
}

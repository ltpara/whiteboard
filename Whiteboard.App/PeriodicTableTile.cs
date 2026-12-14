using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Whiteboard.App
{
    public sealed class PeriodicTableTile : INotifyPropertyChanged
    {
        private bool _isSelected;

        public PeriodicElement Element { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public Brush CategoryBrush => BrushForCategory(Element.Category);
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(BorderBrush));
                OnPropertyChanged(nameof(BorderThickness));
            }
        }

        public Brush BorderBrush => IsSelected ? Brush("#FF243F65") : Brush("#FFFFFFFF");
        public double BorderThickness => IsSelected ? 2 : 1;

        public event PropertyChangedEventHandler PropertyChanged;

        private static Brush BrushForCategory(string category)
        {
            string normalized = (category ?? string.Empty).ToLowerInvariant();
            if (normalized.Contains("alkali metal")) return Brush("#FFF5C1A8");
            if (normalized.Contains("alkaline earth")) return Brush("#FFF9DE9A");
            if (normalized.Contains("lanthanide")) return Brush("#FFC6DDB9");
            if (normalized.Contains("actinide")) return Brush("#FFD5C7E8");
            if (normalized.Contains("transition metal")) return Brush("#FFB7D7E8");
            if (normalized.Contains("post-transition")) return Brush("#FFC5E6D1");
            if (normalized.Contains("metalloid")) return Brush("#FFE0E5AC");
            if (normalized.Contains("nonmetal")) return Brush("#FFB7E1D9");
            if (normalized.Contains("noble gas")) return Brush("#FFD2C7EF");
            return Brush("#FFE0E4E9");
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        private static Brush Brush(string value) => new SolidColorBrush((Color)
            ColorConverter.ConvertFromString(value));
    }
}

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Whiteboard.App
{
    public partial class GeographyWindow : Window
    {
        private bool _synchronizingSelection;
        private MapCountry _selectedCountry;

        public GeographyWindow()
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            CountryList.ItemsSource = GeographyMapStore.All;
            RotationValueText.Text = "0°";
            SelectCountry(GeographyMapStore.Find("CHN"), false);
            RenderMap();
        }

        internal GeographyView SelectedView => ViewComboBox.SelectedIndex == 1
            ? GeographyView.Globe : GeographyView.WorldMap;
        public double CentralLongitude => RotationSlider.Value;
        public string SelectedCountryCode => _selectedCountry?.Code;

        private void Search_Click(object sender, RoutedEventArgs e) => SearchCountry();

        private void SearchTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            SearchCountry();
        }

        private void SearchCountry()
        {
            string query = (SearchTextBox.Text ?? string.Empty).Trim();
            if (query.Length == 0)
            {
                StatusText.Text = "请输入中文名、英文名或三位代码。";
                return;
            }
            var matches = GeographyMapStore.Search(query, 40);
            CountryList.ItemsSource = matches;
            MapCountry match = matches.FirstOrDefault(country =>
                string.Equals(country.ChineseName, query, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(country.EnglishName, query, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(country.Code, query, StringComparison.OrdinalIgnoreCase));
            if (match == null) match = matches.FirstOrDefault();
            if (match == null)
            {
                StatusText.Text = "没有找到“" + query + "”。";
                return;
            }
            SelectCountry(match, true);
            StatusText.Text = matches.Count == 1 ? "已找到 1 个匹配项。" : "找到 " + matches.Count + " 个匹配项。";
        }

        private void CountryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_synchronizingSelection && CountryList.SelectedItem is MapCountry country)
                SelectCountry(country, true);
        }

        private void SelectCountry(MapCountry country, bool redraw)
        {
            if (country == null) return;
            _selectedCountry = country;
            _synchronizingSelection = true;
            if (!CountryList.Items.Contains(country)) CountryList.ItemsSource = GeographyMapStore.All;
            CountryList.SelectedItem = country;
            CountryList.ScrollIntoView(country);
            _synchronizingSelection = false;
            CountryNameText.Text = country.ChineseName;
            EnglishNameText.Text = country.EnglishName;
            RegionText.Text = country.Continent + " · " + country.Subregion;
            CodeText.Text = "三位代码 " + country.Code;
            if (redraw) RenderMap();
        }

        private void MapCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if ((e.OriginalSource as FrameworkElement)?.Tag is MapCountry country)
            {
                SelectCountry(country, true);
                e.Handled = true;
            }
        }

        private void View_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ViewComboBox == null || MapCanvas == null || RotationSlider == null ||
                RotationLabel == null || RotationValueText == null)
                return;
            bool globe = SelectedView == GeographyView.Globe;
            RotationSlider.IsEnabled = globe;
            RotationLabel.IsEnabled = globe;
            RotationValueText.IsEnabled = globe;
            RenderMap();
        }

        private void Rotation_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (ViewComboBox == null || RotationValueText == null || RotationSlider == null) return;
            RotationValueText.Text = ((int)Math.Round(RotationSlider.Value)).ToString() + "°";
            if (MapCanvas != null && SelectedView == GeographyView.Globe) RenderMap();
        }

        private void RenderMap()
        {
            if (MapCanvas == null) return;
            MapCanvas.Children.Clear();
            GeographyView view = SelectedView;
            Rect bounds = view == GeographyView.Globe
                ? new Rect(170, 10, 300, 300)
                : new Rect(0, 0, MapCanvas.Width, MapCanvas.Height);
            if (view == GeographyView.Globe)
            {
                double diameter = 300;
                MapCanvas.Children.Add(new Ellipse
                {
                    Width = diameter,
                    Height = diameter,
                    Margin = new Thickness((MapCanvas.Width - diameter) / 2,
                        (MapCanvas.Height - diameter) / 2, 0, 0),
                    Fill = new LinearGradientBrush(Color.FromRgb(231, 243, 250),
                        Color.FromRgb(205, 225, 238), 40),
                    Stroke = new SolidColorBrush(Color.FromRgb(131, 164, 187)),
                    StrokeThickness = 1.5,
                    IsHitTestVisible = false
                });
            }
            var grid = new System.Windows.Shapes.Path
            {
                Width = MapCanvas.Width,
                Height = MapCanvas.Height,
                Data = GeographyProjection.GridGeometry(view, CentralLongitude, bounds),
                Stroke = new SolidColorBrush(Color.FromRgb(184, 201, 213)),
                StrokeThickness = .7,
                IsHitTestVisible = false
            };
            MapCanvas.Children.Add(grid);

            foreach (MapCountry country in GeographyMapStore.All)
            {
                var path = new System.Windows.Shapes.Path
                {
                    Width = MapCanvas.Width,
                    Height = MapCanvas.Height,
                    Data = GeographyProjection.CountryGeometry(country, view, CentralLongitude, bounds),
                    Fill = BrushFor(country.Continent),
                    Stroke = new SolidColorBrush(country == _selectedCountry
                        ? Color.FromRgb(181, 77, 52) : Color.FromRgb(108, 132, 148)),
                    StrokeThickness = country == _selectedCountry ? 1.4 : .55,
                    Tag = country,
                    Cursor = Cursors.Hand,
                    ToolTip = country.ChineseName + " · " + country.EnglishName,
                    SnapsToDevicePixels = true
                };
                if (country == _selectedCountry) path.Fill = new SolidColorBrush(Color.FromRgb(247, 187, 129));
                MapCanvas.Children.Add(path);
            }
            if (view == GeographyView.Globe)
                MapCanvas.Clip = new EllipseGeometry(new Rect(170, 10, 300, 300));
            else MapCanvas.Clip = null;
        }

        private static Brush BrushFor(string continent)
        {
            switch ((continent ?? string.Empty).ToLowerInvariant())
            {
                case "africa": return new SolidColorBrush(Color.FromRgb(243, 207, 158));
                case "asia": return new SolidColorBrush(Color.FromRgb(197, 221, 189));
                case "europe": return new SolidColorBrush(Color.FromRgb(200, 216, 239));
                case "north america": return new SolidColorBrush(Color.FromRgb(240, 210, 184));
                case "south america": return new SolidColorBrush(Color.FromRgb(202, 226, 214));
                case "oceania": return new SolidColorBrush(Color.FromRgb(227, 208, 230));
                default: return new SolidColorBrush(Color.FromRgb(230, 233, 236));
            }
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}

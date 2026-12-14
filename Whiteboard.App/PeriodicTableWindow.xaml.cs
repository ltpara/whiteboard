using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Whiteboard.App
{
    public partial class PeriodicTableWindow : Window
    {
        private const double CellSize = 51;
        private PeriodicTableTile _selectedTile;

        public ObservableCollection<PeriodicTableTile> ElementTiles { get; } =
            new ObservableCollection<PeriodicTableTile>();

        public PeriodicTableWindow()
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            DataContext = this;
            foreach (PeriodicElement element in PeriodicTableStore.All)
            {
                int column;
                int row;
                GetPosition(element, out column, out row);
                ElementTiles.Add(new PeriodicTableTile
                {
                    Element = element,
                    Left = column * CellSize + 20,
                    Top = row * CellSize + 4
                });
            }
            DataSourceText.Text = "离线数据 · 118 个已确认元素 · MIT 许可";
            SelectTile(ElementTiles.First());
        }

        private void Element_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is PeriodicTableTile tile)
                SelectTile(tile);
        }

        private void Search_Click(object sender, RoutedEventArgs e) => FindElement(SearchTextBox.Text);

        private void SearchTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            FindElement(SearchTextBox.Text);
        }

        private void FindElement(string value)
        {
            string query = (value ?? string.Empty).Trim();
            if (query.Length == 0)
            {
                StatusText.Text = "请输入元素符号或英文名称。";
                return;
            }

            PeriodicTableTile match = ElementTiles.FirstOrDefault(tile =>
                string.Equals(tile.Element.Symbol, query, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tile.Element.Name, query, StringComparison.OrdinalIgnoreCase)) ??
                ElementTiles.FirstOrDefault(tile =>
                    tile.Element.Symbol.StartsWith(query, StringComparison.OrdinalIgnoreCase) ||
                    tile.Element.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                StatusText.Text = "没有找到“" + query + "”。";
                return;
            }

            SelectTile(match);
            StatusText.Text = "已选中 " + match.Element.Name + "（" + match.Element.Symbol + "）。";
        }

        private void SelectTile(PeriodicTableTile tile)
        {
            if (_selectedTile != null) _selectedTile.IsSelected = false;
            _selectedTile = tile;
            _selectedTile.IsSelected = true;
            PeriodicElement element = tile.Element;
            AtomicNumberText.Text = "原子序数 " + element.AtomicNumber;
            SymbolText.Text = element.Symbol;
            NameText.Text = element.Name;
            AtomicMassText.Text = "相对原子质量  " + element.AtomicMass + " u";
            PositionText.Text = "第 " + element.Period + " 周期 · 第 " + element.Group + " 族";
            CategoryText.Text = "分类  " + CategoryName(element.Category);
            PhaseText.Text = "常温状态  " + PhaseName(element.Phase);
            ElectronConfigurationText.Text = string.IsNullOrWhiteSpace(element.ElectronConfiguration)
                ? "暂无数据" : element.ElectronConfiguration;
        }

        private static void GetPosition(PeriodicElement element, out int column, out int row)
        {
            if (element.AtomicNumber >= 58 && element.AtomicNumber <= 71)
            {
                column = element.AtomicNumber - 58 + 3;
                row = 7;
                return;
            }
            if (element.AtomicNumber >= 90 && element.AtomicNumber <= 103)
            {
                column = element.AtomicNumber - 90 + 3;
                row = 8;
                return;
            }
            column = element.Group - 1;
            row = element.Period - 1;
        }

        private static string CategoryName(string value)
        {
            string category = (value ?? string.Empty).ToLowerInvariant();
            bool predicted = category.StartsWith("unknown,", StringComparison.Ordinal);
            if (predicted) category = category.Substring(category.IndexOf(',') + 1).Trim();
            string name = category.Contains("alkali metal") ? "碱金属" :
                category.Contains("alkaline earth") ? "碱土金属" :
                category.Contains("lanthanide") ? "镧系元素" :
                category.Contains("actinide") ? "锕系元素" :
                category.Contains("transition metal") ? "过渡金属" :
                category.Contains("post-transition") ? "后过渡金属" :
                category.Contains("metalloid") ? "类金属" :
                category.Contains("diatomic nonmetal") ? "双原子非金属" :
                category.Contains("polyatomic nonmetal") ? "多原子非金属" :
                category.Contains("noble gas") ? "稀有气体" : "分类未确定";
            return predicted ? "预测分类 · " + name : name;
        }

        private static string PhaseName(string value)
        {
            switch ((value ?? string.Empty).ToLowerInvariant())
            {
                case "solid": return "固体";
                case "liquid": return "液体";
                case "gas": return "气体";
                default: return "未知";
            }
        }
    }
}

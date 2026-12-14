using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Whiteboard.App
{
    public partial class ScienceDiagramWindow : Window
    {
        public ScienceDiagramWindow()
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            CategoryList.ItemsSource = ScienceDiagramCatalog.Categories;
            CategoryList.SelectedIndex = 0;
        }

        public string SelectedDiagramId => (DiagramList.SelectedItem as ScienceDiagram)?.Id;
        public bool GroupElements => GroupElementsCheckBox.IsChecked == true;

        private void Category_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string category = CategoryList.SelectedItem as string;
            DiagramList.ItemsSource = category == null
                ? null : ScienceDiagramCatalog.InCategory(category);
            DiagramList.SelectedIndex = -1;
            InsertButton.IsEnabled = false;
            StatusText.Text = string.Empty;
        }

        private void Diagram_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            InsertButton.IsEnabled = DiagramList.SelectedItem != null;
            StatusText.Text = (DiagramList.SelectedItem as ScienceDiagram)?.Description ?? string.Empty;
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedDiagramId == null)
            {
                StatusText.Text = "请先选择一个图示。";
                return;
            }
            DialogResult = true;
        }
    }
}

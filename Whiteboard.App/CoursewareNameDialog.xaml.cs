using System.Windows;

namespace Whiteboard.App
{
    public partial class CoursewareNameDialog : Window
    {
        public CoursewareNameDialog(string currentName)
        {
            InitializeComponent();
            NameTextBox.Text = currentName ?? string.Empty;
        }

        public string CoursewareName
        {
            get { return NameTextBox.Text; }
        }

        private void CoursewareNameDialog_Loaded(object sender, RoutedEventArgs e)
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        }

        private void Confirm_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}

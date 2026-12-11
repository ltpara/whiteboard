using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class TemplateLibraryWindow : Window
    {
        public TemplateLibraryWindow()
        {
            InitializeComponent();
            TemplateList.ItemsSource = CoursewareTemplateCatalog.Templates;
        }

        public CoursewareTemplate SelectedTemplate
        {
            get { return TemplateList.SelectedItem as CoursewareTemplate; }
        }

        public BoardDocument CreateSelectedDocument()
        {
            CoursewareTemplate template = SelectedTemplate;
            return template == null ? null : template.CreateDocument();
        }

        private void TemplateLibraryWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (TemplateList.Items.Count > 0) TemplateList.SelectedIndex = 0;
        }

        private void TemplateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CoursewareTemplate template = SelectedTemplate;
            UseTemplateButton.IsEnabled = template != null;
            if (template == null) return;

            BoardDocument document = template.CreateDocument();
            SelectedTemplateTitle.Text = template.Title;
            SelectedTemplateDescription.Text = template.Description;
            TemplatePreviewHeading.Text = document.Title;
            TemplatePreviewBody.Text = string.Join("\n",
                document.Pages.Select(page => page.Title).ToArray());
            TemplatePageCountText.Text = document.Pages.Count + " 页，文字、图形和活动均可继续编辑";
        }

        private void UseTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedTemplate == null) return;
            DialogResult = true;
        }
    }
}

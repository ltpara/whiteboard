using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class HomeWindow : Window
    {
        private readonly BoardDocumentStore _documentStore = new BoardDocumentStore();
        private readonly RecentDocumentStore _recentDocumentStore = new RecentDocumentStore();
        private bool _showLibrary;

        public HomeWindow()
        {
            InitializeComponent();
            UpdateNavigationState();
        }

        private void HomeWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(_recentDocumentStore.LibraryDirectory);
                RefreshDocuments();
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, "无法读取本地课件目录。\n\n" + exception.Message,
                    "课件库不可用", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void HomeWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible && IsLoaded) RefreshDocuments();
        }

        private void RecentNav_Click(object sender, RoutedEventArgs e)
        {
            _showLibrary = false;
            UpdateNavigationState();
            RefreshDocuments();
        }

        private void LibraryNav_Click(object sender, RoutedEventArgs e)
        {
            _showLibrary = true;
            UpdateNavigationState();
            RefreshDocuments();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (IsLoaded) RefreshDocuments();
        }

        private void CreateNew_Click(object sender, RoutedEventArgs e)
        {
            ShowEditor(BoardDocument.CreateNew(), null);
        }

        private void OpenFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "打开课件",
                Filter = "白板课件 (*.wboard)|*.wboard|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false,
                InitialDirectory = Directory.Exists(_recentDocumentStore.LibraryDirectory)
                    ? _recentDocumentStore.LibraryDirectory : null
            };

            if (dialog.ShowDialog(this) == true)
                OpenDocument(dialog.FileName);
        }

        private void DocumentCard_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var item = button == null ? null : button.DataContext as CoursewareCard;
            if (item != null) OpenDocument(item.FullPath);
        }

        private void OpenDocument(string path)
        {
            try
            {
                string fullPath = Path.GetFullPath(path);
                BoardDocument document = _documentStore.Open(fullPath);
                ShowEditor(document, fullPath);
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, "无法打开此课件。\n\n" + exception.Message,
                    "打开失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ShowEditor(BoardDocument document, string documentPath)
        {
            var editor = new MainWindow(this, document, documentPath, _recentDocumentStore)
            {
                Owner = this
            };
            Hide();
            editor.Show();
            editor.Activate();
        }

        public void RefreshDocuments()
        {
            try
            {
                RefreshDocumentsCore();
            }
            catch (Exception exception)
            {
                DocumentCards.ItemsSource = new List<CoursewareCard>();
                DocumentCountText.Text = "读取失败";
                DocumentScrollViewer.Visibility = Visibility.Collapsed;
                EmptyStatePanel.Visibility = Visibility.Visible;
                EmptyStatePanel.IsEnabled = false;
                EmptyStateDescriptionText.Text = "无法读取课件目录：" + exception.Message;
            }
        }

        private void RefreshDocumentsCore()
        {
            IEnumerable<CoursewareCard> cards;
            if (_showLibrary)
            {
                Directory.CreateDirectory(_recentDocumentStore.LibraryDirectory);
                cards = Directory.GetFiles(_recentDocumentStore.LibraryDirectory, "*.wboard", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .Select(path => CreateCard(path, "修改于 " + File.GetLastWriteTime(path).ToString("yyyy/MM/dd HH:mm")));
                SectionTitleText.Text = "本地课件";
                SectionSubtitleText.Text = _recentDocumentStore.LibraryDirectory;
            }
            else
            {
                cards = _recentDocumentStore.GetRecentDocuments()
                    .Select(item => CreateCard(item.Path, "打开于 " + item.LastOpenedUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm")));
                SectionTitleText.Text = "最近使用";
                SectionSubtitleText.Text = "按最近打开时间排列";
            }

            string search = SearchBox.Text == null ? string.Empty : SearchBox.Text.Trim();
            List<CoursewareCard> visibleCards = cards
                .Where(card => string.IsNullOrWhiteSpace(search) ||
                    card.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    card.FullPath.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();

            DocumentCards.ItemsSource = visibleCards;
            DocumentCountText.Text = visibleCards.Count + " 个课件";
            DocumentScrollViewer.Visibility = visibleCards.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            EmptyStatePanel.Visibility = visibleCards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (visibleCards.Count == 0)
            {
                EmptyStateDescriptionText.Text = string.IsNullOrWhiteSpace(search)
                    ? _showLibrary ? "保存到本地课件文件夹的课件会显示在这里。" : "创建一份课件，开始准备课堂内容。"
                    : "试试其他课件名称或文件路径。";
                EmptyStatePanel.IsEnabled = string.IsNullOrWhiteSpace(search);
            }
        }

        private static CoursewareCard CreateCard(string path, string details)
        {
            return new CoursewareCard
            {
                FullPath = path,
                Name = Path.GetFileNameWithoutExtension(path),
                Details = details
            };
        }

        private void UpdateNavigationState()
        {
            Brush activeBackground = new SolidColorBrush(Color.FromRgb(234, 242, 252));
            Brush inactiveBackground = Brushes.Transparent;
            RecentNavButton.Background = _showLibrary ? inactiveBackground : activeBackground;
            RecentNavButton.Foreground = _showLibrary
                ? (Brush)FindResource("PrimaryTextBrush") : (Brush)FindResource("AccentBrush");
            LibraryNavButton.Background = _showLibrary ? activeBackground : inactiveBackground;
            LibraryNavButton.Foreground = _showLibrary
                ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("PrimaryTextBrush");
        }

        private sealed class CoursewareCard
        {
            public string FullPath { get; set; }
            public string Name { get; set; }
            public string Details { get; set; }
        }
    }
}

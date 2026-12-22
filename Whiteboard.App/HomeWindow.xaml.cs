using ClassroomAi.Wpf;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualBasic.FileIO;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class HomeWindow : Window
    {
        private readonly BoardDocumentStore _documentStore = new BoardDocumentStore();
        private readonly RecentDocumentStore _recentDocumentStore = new RecentDocumentStore();
        private readonly CoursewareFileManager _coursewareFileManager = new CoursewareFileManager();
        private readonly Dictionary<string, CoursewarePreviewCacheEntry> _coursewarePreviewCache =
            new Dictionary<string, CoursewarePreviewCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private DataTemplate _cardTemplate;
        private DataTemplate _listTemplate;
        private ItemsPanelTemplate _cardItemsPanel;
        private ItemsPanelTemplate _listItemsPanel;
        private bool _showLibrary;
        private bool _isListView;

        public HomeWindow()
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _cardTemplate = DocumentCards.ItemTemplate;
            _cardItemsPanel = DocumentCards.ItemsPanel;
            _listTemplate = (DataTemplate)FindResource("CoursewareListItemTemplate");
            _listItemsPanel = (ItemsPanelTemplate)FindResource("CoursewareListItemsPanel");
            Version appVersion = typeof(HomeWindow).Assembly.GetName().Version;
            AppVersionText.Text = "版本 " + (appVersion == null ? "未知" : appVersion.ToString(3));
            SortModeCombo.SelectedIndex = 0;
            UpdateViewMode();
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
                ApplicationLog.Error("Failed to read the local courseware directory.", exception);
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
            SelectDefaultSortMode("recent");
            RefreshDocuments();
        }

        private void LibraryNav_Click(object sender, RoutedEventArgs e)
        {
            _showLibrary = true;
            UpdateNavigationState();
            SelectDefaultSortMode("modified");
            RefreshDocuments();
        }

        private void SortModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RefreshDocuments();
        }

        private void CardView_Click(object sender, RoutedEventArgs e)
        {
            _isListView = false;
            UpdateViewMode();
        }

        private void ListView_Click(object sender, RoutedEventArgs e)
        {
            _isListView = true;
            UpdateViewMode();
        }

        private void SelectDefaultSortMode(string tag)
        {
            SortModeCombo.SelectedItem = SortModeCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag as string, tag, StringComparison.Ordinal));
        }

        private void UpdateViewMode()
        {
            DocumentCards.ItemTemplate = _isListView ? _listTemplate : _cardTemplate;
            DocumentCards.ItemsPanel = _isListView ? _listItemsPanel : _cardItemsPanel;
            Brush selected = new SolidColorBrush(Color.FromRgb(234, 242, 252));
            Brush inactive = Brushes.Transparent;
            CardViewButton.Background = _isListView ? inactive : selected;
            CardViewButton.Foreground = _isListView
                ? (Brush)FindResource("PrimaryTextBrush") : (Brush)FindResource("AccentBrush");
            ListViewButton.Background = _isListView ? selected : inactive;
            ListViewButton.Foreground = _isListView
                ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("PrimaryTextBrush");
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (IsLoaded) RefreshDocuments();
        }

        private void CreateNew_Click(object sender, RoutedEventArgs e)
        {
            ShowEditor(BoardDocument.CreateNew(), null);
        }

        private void QuickLaunchAiTutor_Click(object sender, RoutedEventArgs e)
        {
            BoardDocument doc = BoardDocument.CreateNew();
            doc.Title = "AI 英语互动示范课";
            if (doc.Pages.Count > 0)
            {
                doc.Pages[0].Title = "英语互动课堂";
                BoardElement title = BoardElement.CreateText(60, 42);
                title.Width = 540;
                title.Height = 68;
                title.FontSize = 32;
                title.Content = "Unit 3  My Favorite Fruit";
                doc.Pages[0].Elements.Add(title);

                BoardElement card = WordFlashcardHelper.CreateFlashcardElement(new WordFlashcardData
                {
                    Word = "apple",
                    Phonetic = "ˈæp.əl",
                    Translation = "n. 苹果",
                    ExampleSentence = "I have three red apples.",
                    ShowingBack = false
                }, doc.CanvasWidth, doc.CanvasHeight, 0);
                card.Left = 90;
                card.Top = 156;
                doc.Pages[0].Elements.Add(card);
            }
            MainWindow editor = ShowEditorAndReturn(doc, null);
            editor?.Dispatcher.BeginInvoke(new Action(() => editor.OpenTutorFromCompanion(dockRight: true)),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void QuickLaunchSolidGeometry_Click(object sender, RoutedEventArgs e)
        {
            BoardDocument doc = BoardDocument.CreateNew();
            doc.Title = "3D 立体几何探究课";
            if (doc.Pages.Count > 0)
            {
                doc.Pages[0].Title = "正方体探究";
                doc.Pages[0].BackgroundColor = "#FF173B31";
                BoardElement solid = BoardElement.CreateSolidGeometry(180, 42);
                solid.Width = 600;
                solid.Height = 420;
                doc.Pages[0].Elements.Add(solid);
            }
            ShowEditor(doc, null);
        }

        private void OpenHomePreflight_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string modelRoot = Path.Combine(localData, "ltpara", "Whiteboard", "Models", "ClassroomAi");
                string aiClassroomDir = Path.Combine(localData, "ltpara", "Whiteboard", "AIClassroom");
                var transSettings = new TranslationApiSettingsStore(Path.Combine(aiClassroomDir, "translation-api.json"));
                var pronSettings = new PronunciationApiSettingsStore(Path.Combine(aiClassroomDir, "pronunciation-api.json"));
                var win = new ClassroomPreflightWindow(
                    modelRoot,
                    AppDomain.CurrentDomain.BaseDirectory,
                    () => transSettings.Load(),
                    () => pronSettings.Load())
                {
                    Owner = this
                };
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Unable to open preflight window from HomeWindow.", ex);
                MessageBox.Show(this, "打开课堂体检窗口失败：" + ex.Message,
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void TemplateLibrary_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new TemplateLibraryWindow { Owner = this };
            if (dialog.ShowDialog() != true) return;

            try
            {
                BoardDocument document = dialog.CreateSelectedDocument();
                if (document != null) ShowEditor(document, null);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to create courseware from a template.", exception);
                MessageBox.Show(this, "无法使用此模板创建课件。\n\n" + exception.Message,
                    "模板创建失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RecoveryManager_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new RecoveryManagerWindow { Owner = this };
            if (dialog.ShowDialog() != true) return;

            RecoveryStore recoveryStore = dialog.RecoveredStore;
            try
            {
                ShowEditor(dialog.RecoveredDocument, null, recoveryStore);
                recoveryStore = null;
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to open the selected recovery snapshot.", exception);
                MessageBox.Show(this, "无法打开恢复副本。副本仍保留在原位置。\n\n" + exception.Message,
                    "恢复失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                recoveryStore?.Dispose();
            }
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

        private void HomeWindow_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = GetDroppedCoursewarePath(e.Data) == null
                ? DragDropEffects.None : DragDropEffects.Copy;
            e.Handled = true;
        }

        private void HomeWindow_Drop(object sender, DragEventArgs e)
        {
            string path = GetDroppedCoursewarePath(e.Data);
            e.Handled = true;
            if (string.IsNullOrWhiteSpace(path)) return;
            OpenDocument(path);
        }

        private static string GetDroppedCoursewarePath(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] paths = data.GetData(DataFormats.FileDrop) as string[];
            return paths == null
                ? null
                : paths.FirstOrDefault(path =>
                    string.Equals(Path.GetExtension(path), ".wboard", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(path));
        }

        private void DocumentCard_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var item = button == null ? null : button.DataContext as CoursewareCard;
            if (item != null) OpenDocument(item.FullPath);
        }

        private void DocumentActionsButton_Loaded(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var item = button == null ? null : button.DataContext as CoursewareCard;
            if (button == null || item == null) return;

            var menu = new ContextMenu();
            menu.Items.Add(CreateCoursewareMenuItem("重命名", () => RenameCourseware(item)));
            menu.Items.Add(CreateCoursewareMenuItem("复制", () => DuplicateCourseware(item)));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateCoursewareMenuItem("移至回收站…", () => DeleteCourseware(item)));
            button.ContextMenu = menu;
        }

        private void DocumentActionsButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button != null && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.IsOpen = true;
            }
            e.Handled = true;
        }

        private static MenuItem CreateCoursewareMenuItem(string title, Action action)
        {
            var item = new MenuItem { Header = title, Padding = new Thickness(16, 9, 16, 9) };
            item.Click += (sender, args) => action();
            return item;
        }

        private void RenameCourseware(CoursewareCard item)
        {
            var dialog = new CoursewareNameDialog(item.Name) { Owner = this };
            if (dialog.ShowDialog() != true) return;

            try
            {
                string renamedPath = _coursewareFileManager.Rename(item.FullPath, dialog.CoursewareName);
                try
                {
                    _recentDocumentStore.Add(renamedPath);
                }
                catch (Exception exception)
                {
                    ApplicationLog.Error("Failed to update the recent list after renaming courseware.", exception);
                    MessageBox.Show(this,
                        "課件已重命名，但最近使用列表未能更新。重新打开课件后会自动修复。\n\n" + exception.Message,
                        "最近列表更新失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                RefreshDocuments();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to rename courseware.", exception);
                MessageBox.Show(this, "无法重命名课件。\n\n" + exception.Message,
                    "重命名失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DuplicateCourseware(CoursewareCard item)
        {
            try
            {
                string copyPath = _coursewareFileManager.Duplicate(item.FullPath);
                try
                {
                    _recentDocumentStore.Add(copyPath);
                }
                catch (Exception exception)
                {
                    ApplicationLog.Error("Failed to update the recent list after duplicating courseware.", exception);
                    MessageBox.Show(this,
                        "课件副本已创建，但最近使用列表未能更新。打开副本后会自动修复。\n\n" + exception.Message,
                        "最近列表更新失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                RefreshDocuments();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to duplicate courseware.", exception);
                MessageBox.Show(this, "无法复制课件。\n\n" + exception.Message,
                    "复制失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteCourseware(CoursewareCard item)
        {
            MessageBoxResult result = MessageBox.Show(this,
                "确定将此课件移至回收站吗？\n\n" + item.Name + "\n" + item.FullPath,
                "移至回收站", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (result != MessageBoxResult.Yes) return;

            try
            {
                FileSystem.DeleteFile(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                RefreshDocuments();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to move courseware to the recycle bin.", exception);
                MessageBox.Show(this, "无法将课件移至回收站。\n\n" + exception.Message,
                    "删除失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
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
                ApplicationLog.Error("Failed to open courseware from the library.", exception);
                MessageBox.Show(this, "无法打开此课件。\n\n" + exception.Message,
                    "打开失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void OpenStartupDocument(string path)
        {
            OpenDocument(path);
        }

        private void ShowEditor(BoardDocument document, string documentPath, RecoveryStore recoveryStore = null)
        {
            ShowEditorAndReturn(document, documentPath, recoveryStore);
        }

        private MainWindow ShowEditorAndReturn(BoardDocument document, string documentPath, RecoveryStore recoveryStore = null)
        {
            MainWindow editor;
            try
            {
                editor = new MainWindow(this, document, documentPath, _recentDocumentStore,
                    recoveryStore, null, recoveryStore != null)
                {
                    Owner = this
                };
            }
            catch
            {
                document?.Dispose();
                recoveryStore?.Dispose();
                throw;
            }
            Hide();
            editor.Show();
            editor.Activate();
            return editor;
        }

        public void RefreshDocuments()
        {
            try
            {
                RefreshDocumentsCore();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to refresh the courseware library.", exception);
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
                Dictionary<string, DateTime> recentOpenTimes = _recentDocumentStore.GetRecentDocuments()
                    .ToDictionary(item => item.Path, item => item.LastOpenedUtc, StringComparer.OrdinalIgnoreCase);
                cards = Directory.GetFiles(_recentDocumentStore.LibraryDirectory, "*.wboard", System.IO.SearchOption.TopDirectoryOnly)
                    .Select(path => CreateCard(path,
                        "修改于 " + File.GetLastWriteTime(path).ToString("yyyy/MM/dd HH:mm"),
                        recentOpenTimes.ContainsKey(Path.GetFullPath(path))
                            ? (DateTime?)recentOpenTimes[Path.GetFullPath(path)] : null));
                SectionTitleText.Text = "本地课件";
                SectionSubtitleText.Text = _recentDocumentStore.LibraryDirectory;
            }
            else
            {
                cards = _recentDocumentStore.GetRecentDocuments()
                    .Select(item => CreateCard(item.Path,
                        "打开于 " + item.LastOpenedUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm"), item.LastOpenedUtc));
                SectionTitleText.Text = "最近使用";
                SectionSubtitleText.Text = "按最近打开时间排列";
            }

            string search = SearchBox.Text == null ? string.Empty : SearchBox.Text.Trim();
            List<CoursewareCard> visibleCards = cards
                .Where(card => string.IsNullOrWhiteSpace(search) ||
                    card.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    card.FullPath.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();
            ComboBoxItem sortItem = SortModeCombo.SelectedItem as ComboBoxItem;
            string sortMode = sortItem == null ? (_showLibrary ? "modified" : "recent") : sortItem.Tag as string;
            if (sortMode == "name")
                visibleCards = visibleCards.OrderBy(card => card.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            else if (sortMode == "modified")
                visibleCards = visibleCards.OrderByDescending(card => card.LastModifiedUtc)
                    .ThenBy(card => card.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            else
                visibleCards = visibleCards.OrderByDescending(card => card.LastOpenedUtc)
                    .ThenByDescending(card => card.LastModifiedUtc).ToList();

            foreach (CoursewareCard card in visibleCards)
                PopulateCoursewarePreview(card);

            DocumentCards.ItemsSource = visibleCards;
            DocumentCountText.Text = visibleCards.Count + " 个课件";
            DocumentScrollViewer.Visibility = visibleCards.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            EmptyStatePanel.Visibility = visibleCards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (visibleCards.Count == 0)
            {
                EmptyStateDescriptionText.Text = string.IsNullOrWhiteSpace(search)
                    ? _showLibrary
                        ? "保存到本地课件文件夹的课件会显示在这里。"
                        : "新建一份白板课件，或打开已有的 .wboard 文件继续编辑。"
                    : "试试其他课件名称或文件路径。";
                EmptyStatePanel.IsEnabled = string.IsNullOrWhiteSpace(search);
            }
        }

        private CoursewareCard CreateCard(string path, string details, DateTime? lastOpenedUtc = null)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            try
            {
                BoardDocumentSummary summary = _documentStore.ReadSummary(path);
                if (!string.IsNullOrWhiteSpace(summary.Title))
                    name = summary.Title;
            }
            catch
            {
            }

            return new CoursewareCard
            {
                FullPath = path,
                Name = name,
                ActivityDetails = details,
                Details = details,
                LastOpenedUtc = lastOpenedUtc ?? DateTime.MinValue,
                LastModifiedUtc = File.GetLastWriteTimeUtc(path)
            };
        }

        private void PopulateCoursewarePreview(CoursewareCard card)
        {
            CoursewarePreviewCacheEntry cached;
            if (!_coursewarePreviewCache.TryGetValue(card.FullPath, out cached) ||
                cached.LastModifiedUtc != card.LastModifiedUtc)
            {
                cached = new CoursewarePreviewCacheEntry { LastModifiedUtc = card.LastModifiedUtc };
                try
                {
                    BoardDocumentPreview preview = _documentStore.ReadPreview(card.FullPath);
                    cached.PageCount = preview.PageCount;
                    try
                    {
                        cached.Thumbnail = CoursewareThumbnailRenderer.Render(preview, 240, 135);
                    }
                    catch
                    {
                        cached.Thumbnail = null;
                    }
                }
                catch
                {
                    try
                    {
                        cached.PageCount = _documentStore.ReadSummary(card.FullPath).PageCount;
                    }
                    catch
                    {
                        cached.PageCount = 0;
                    }
                }

                _coursewarePreviewCache[card.FullPath] = cached;
                while (_coursewarePreviewCache.Count > 160)
                    _coursewarePreviewCache.Remove(_coursewarePreviewCache.Keys.First());
            }

            card.Thumbnail = cached.Thumbnail;
            card.Details = cached.PageCount > 0
                ? cached.PageCount + " 页 · " + card.ActivityDetails
                : "课件信息暂不可用 · " + card.ActivityDetails;
        }

        private void UpdateNavigationState()
        {
            Brush activeBackground = (Brush)FindResource("AccentSoftBrush");
            RecentNavButton.Tag = _showLibrary ? null : "Active";
            LibraryNavButton.Tag = _showLibrary ? "Active" : null;
            RecentNavButton.Background = _showLibrary ? Brushes.Transparent : activeBackground;
            RecentNavButton.Foreground = _showLibrary
                ? (Brush)FindResource("SecondaryTextBrush") : (Brush)FindResource("AccentBrush");
            LibraryNavButton.Background = _showLibrary ? activeBackground : Brushes.Transparent;
            LibraryNavButton.Foreground = _showLibrary
                ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("SecondaryTextBrush");
        }

        private sealed class CoursewareCard
        {
            public string FullPath { get; set; }
            public string Name { get; set; }
            public string Details { get; set; }
            public string ActivityDetails { get; set; }
            public DateTime LastOpenedUtc { get; set; }
            public DateTime LastModifiedUtc { get; set; }
            public ImageSource Thumbnail { get; set; }
        }

        private sealed class CoursewarePreviewCacheEntry
        {
            public DateTime LastModifiedUtc { get; set; }
            public int PageCount { get; set; }
            public ImageSource Thumbnail { get; set; }
        }
    }
}

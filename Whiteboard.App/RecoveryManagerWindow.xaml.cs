using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class RecoveryManagerWindow : Window
    {
        private readonly ObservableCollection<RecoverySnapshotItem> _snapshots =
            new ObservableCollection<RecoverySnapshotItem>();

        public RecoveryManagerWindow()
        {
            InitializeComponent();
            RecoveryList.ItemsSource = _snapshots;
        }

        public BoardDocument RecoveredDocument { get; private set; }
        public RecoveryStore RecoveredStore { get; private set; }

        private RecoverySnapshotItem SelectedSnapshot
        {
            get { return RecoveryList.SelectedItem as RecoverySnapshotItem; }
        }

        private void RecoveryManagerWindow_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshSnapshots();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            RefreshSnapshots();
        }

        private void RefreshSnapshots()
        {
            string selectedPath = SelectedSnapshot == null ? null : SelectedSnapshot.Path;
            _snapshots.Clear();
            foreach (string path in RecoveryStore.FindSnapshots(RecoveryStore.DefaultDirectoryPath))
            {
                RecoverySnapshotItem item = ReadSnapshot(path);
                _snapshots.Add(item);
                if (string.Equals(path, selectedPath, StringComparison.OrdinalIgnoreCase))
                    RecoveryList.SelectedItem = item;
            }

            EmptyRecoveryText.Visibility = _snapshots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RecoveryStatusText.Text = _snapshots.Count == 0
                ? string.Empty
                : _snapshots.Count + " 个副本";
            UpdateSelectionState();
        }

        private static RecoverySnapshotItem ReadSnapshot(string path)
        {
            var item = new RecoverySnapshotItem
            {
                Path = path,
                Title = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(path)),
                LastSavedText = SafeLastWriteTime(path),
                PageCountText = "—",
                Status = "正在使用或无法访问"
            };

            RecoveryStore store = RecoveryStore.TryClaim(path);
            if (store == null) return item;

            using (store)
            {
                try
                {
                    using (BoardDocument document = store.Open())
                    {
                        item.Title = document.Title;
                        item.PageCountText = document.Pages.Count.ToString();
                    }
                    item.Status = "可恢复";
                    item.CanRestore = true;
                    item.CanDelete = true;
                }
                catch (Exception exception)
                {
                    item.Status = "无法读取";
                    item.Error = exception.Message;
                    item.CanDelete = true;
                }
            }
            return item;
        }

        private static string SafeLastWriteTime(string path)
        {
            try { return File.GetLastWriteTime(path).ToString("yyyy/MM/dd HH:mm"); }
            catch (IOException) { return "不可用"; }
            catch (UnauthorizedAccessException) { return "不可用"; }
        }

        private void RecoveryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSelectionState();
        }

        private void UpdateSelectionState()
        {
            RecoverySnapshotItem item = SelectedSnapshot;
            RestoreRecoveryButton.IsEnabled = item != null && item.CanRestore;
            DeleteRecoveryButton.IsEnabled = item != null && item.CanDelete;
            RecoveryStatusText.Text = item == null
                ? (_snapshots.Count == 0 ? string.Empty : _snapshots.Count + " 个副本")
                : item.Error ?? item.Status;
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            RecoverySnapshotItem item = SelectedSnapshot;
            if (item == null || !item.CanDelete) return;

            MessageBoxResult result = MessageBox.Show(this,
                "确定删除恢复副本“" + item.Title + "”吗？删除后无法恢复。", "删除恢复副本",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (result != MessageBoxResult.Yes) return;

            using (RecoveryStore store = RecoveryStore.TryClaim(item.Path))
            {
                if (store == null)
                {
                    RefreshSnapshots();
                    RecoveryStatusText.Text = "此副本正在使用或已被移除，请刷新列表。";
                    return;
                }

                try
                {
                    store.Delete();
                    RefreshSnapshots();
                }
                catch (Exception exception)
                {
                    ApplicationLog.Error("Failed to delete a recovery snapshot from the manager.", exception);
                    RecoveryStatusText.Text = "删除失败：" + exception.Message;
                }
            }
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            RecoverySnapshotItem item = SelectedSnapshot;
            if (item == null || !item.CanRestore) return;

            RecoveryStore store = RecoveryStore.TryClaim(item.Path);
            if (store == null)
            {
                RefreshSnapshots();
                RecoveryStatusText.Text = "此副本正在使用或已被移除，请刷新列表。";
                return;
            }

            try
            {
                RecoveredDocument = store.Open();
                RecoveredStore = store;
                store = null;
                DialogResult = true;
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to restore a recovery snapshot from the manager.", exception);
                store?.Dispose();
                store = null;
                RefreshSnapshots();
                RecoveryStatusText.Text = "恢复失败：" + exception.Message;
            }
            finally
            {
                store?.Dispose();
            }
        }
    }

    internal sealed class RecoverySnapshotItem
    {
        public string Path { get; set; }
        public string Title { get; set; }
        public string LastSavedText { get; set; }
        public string PageCountText { get; set; }
        public string Status { get; set; }
        public string Error { get; set; }
        public bool CanRestore { get; set; }
        public bool CanDelete { get; set; }
    }
}

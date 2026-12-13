using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private TeachingSession _teachingSession;
        private Func<int, int, TeachingExitChoice> _chooseTeachingExit;

        private sealed class TeachingSession
        {
            public BoardDocument Original;
            public CommandHistory PreparationHistory;
            public string PageId;
            public string PrimaryElementId;
            public string PrimaryStrokeId;
            public HashSet<string> ElementSelection;
            public HashSet<string> StrokeSelection;
            public HashSet<string> PreparedStrokeIds;
            public readonly HashSet<string> TeachingClones = new HashSet<string>();
            public double Zoom;
        }

        private CommandHistory CreateHistory()
        {
            var history = new CommandHistory { ValidateApplied = () => DocumentCapacity.GetError(_document) };
            history.Changed += History_Changed;
            history.Rejected += CapacityRejected;
            return history;
        }

        private static BoardDocument SnapshotDocument(BoardDocument source)
        {
            return new BoardDocument
            {
                SchemaVersion = source.SchemaVersion,
                Id = source.Id,
                Title = source.Title,
                CanvasWidth = source.CanvasWidth,
                CanvasHeight = source.CanvasHeight,
                Pages = source.Pages.Select(page => ClonePage(page, page.Title, true)).ToList(),
                // Embedded assets are immutable after import. Only the collection can change.
                Media = source.Media.Snapshot(),
                Assets = source.Assets.ToList()
            };
        }

        private void BeginTeachingSession()
        {
            var workingCopy = SnapshotDocument(_document);
            _teachingSession = new TeachingSession
            {
                Original = _document,
                PreparationHistory = _history,
                PageId = _activePageId,
                PrimaryElementId = _selectedElementId,
                PrimaryStrokeId = _selectedStrokeId,
                ElementSelection = new HashSet<string>(_selectedElementIds),
                StrokeSelection = new HashSet<string>(_selectedStrokeIds),
                PreparedStrokeIds = new HashSet<string>(_document.Pages.SelectMany(page => page.Strokes).Select(s => s.Id)),
                Zoom = _zoom
            };
            _document = workingCopy;
            _history = CreateHistory();
            _zoom = 1;
        }

        private void FinishCanvasInteraction()
        {
            EndNodeDrag(false);
            EndDivider(true);
            if (_inputGesture) FinishInputGesture();
            FinishElementTransform();
            FinishElementDrag();
            if (_isMarqueeSelecting) FinishMarqueeSelection(_marqueeSelectionStart);
            if (_draggingStrokeVisual != null) _draggingStrokeVisual.ReleaseMouseCapture();
        }

        private TeachingExitChoice ShowTeachingExit(int inkCount, int transformCount)
        {
            var dialog = new TeachingExitDialog(inkCount, transformCount, HasTemporaryResources()) { Owner = this };
            return dialog.ShowDialog() == true ? dialog.Choice : TeachingExitChoice.Cancel;
        }

        private bool TryEndTeachingSession()
        {
            TeachingSession session = _teachingSession;
            UndoableCommand apply = null;
            if (!_isPreviewMode)
            {
                var changes = TeachingChanges.Collect(session, _document);
                if (changes.HasChanges || HasTemporaryResources())
                {
                    TeachingExitChoice choice = _chooseTeachingExit(changes.InkCount, changes.TransformCount);
                    if (choice == TeachingExitChoice.Cancel) return false;
                    if (choice == TeachingExitChoice.SaveCopy && !SaveTeachingCopy()) return false;
                    if (choice == TeachingExitChoice.KeepAll || choice == TeachingExitChoice.KeepInk ||
                        choice == TeachingExitChoice.KeepTransforms)
                        apply = changes.CreateCommand(choice);
                }
            }

            if (apply != null)
            {
                // Validate and record against the original before releasing the live session.
                // A rejected command rolls back and leaves the teacher free to save a copy.
                var workingCopy = _document;
                var liveHistory = _history;
                _document = session.Original;
                _history = session.PreparationHistory;
                _history.Changed -= History_Changed;
                try
                {
                    if (!_history.Execute(apply)) return false;
                }
                finally
                {
                    _history.Changed += History_Changed;
                    _document = workingCopy;
                    _history = liveHistory;
                }
            }
            ResetTeachingTools();
            CancelResourceRequest();
            CloseMediaPlayer();
            ResetPlayback();
            // Restore the original object identities so earlier undo/redo closures still target them.
            SelectOnly(null);
            SetActiveTool(BoardTool.Select);
            _document = session.Original;
            _history = session.PreparationHistory;
            _activePageId = session.PageId;
            _zoom = session.Zoom;
            _textMaskReveals.Clear();
            _textMaskSession++;
            _teachingSession = null;
            if (session.StrokeSelection.Count > 0)
                SelectStrokes(ActivePage.Strokes.Where(s => session.StrokeSelection.Contains(s.Id)), session.PrimaryStrokeId);
            else
                SelectMany(ActivePage.Elements.Where(e => session.ElementSelection.Contains(e.Id)), session.PrimaryElementId);
            if (apply != null)
            {
                _isTeachingMode = false;
                History_Changed(_history, EventArgs.Empty);
            }
            return true;
        }

        // Retain just the changed objects in preparation history, never the entire teaching copy.
        private sealed class TeachingChanges
        {
            private readonly List<UndoableCommand> _ink = new List<UndoableCommand>();
            private readonly List<UndoableCommand> _transforms = new List<UndoableCommand>();
            public int InkCount { get; private set; }
            public int TransformCount => _transforms.Count;
            public bool HasChanges => InkCount > 0 || TransformCount > 0;

            public static TeachingChanges Collect(TeachingSession session, BoardDocument workingCopy)
            {
                var result = new TeachingChanges();
                var originals = session.Original.Pages.ToDictionary(p => p.Id);
                foreach (BoardPage page in workingCopy.Pages)
                {
                    if (!originals.TryGetValue(page.Id, out BoardPage target)) continue;
                    var added = page.Strokes.Where(s => !session.PreparedStrokeIds.Contains(s.Id)).ToList();
                    if (added.Count != 0)
                    {
                        var ids = new HashSet<string>(added.Select(s => s.Id));
                        result.InkCount += added.Count;
                        result._ink.Add(new UndoableCommand("保留课堂批注",
                            () => target.Strokes.AddRange(added),
                            () => target.Strokes.RemoveAll(s => ids.Contains(s.Id))));
                    }
                    var elements = target.Elements.ToDictionary(e => e.Id);
                    foreach (BoardElement element in page.Elements)
                    {
                        if (!elements.TryGetValue(element.Id, out BoardElement original)) continue;
                        if (original.Left == element.Left && original.Top == element.Top && original.Width == element.Width &&
                            original.Height == element.Height && original.Rotation == element.Rotation) continue;
                        result._transforms.Add(new UndoableCommand("保留课堂对象调整",
                            CaptureTransform(target, element), CaptureTransform(target, original)));
                    }
                }
                return result;
            }

            private static Action CaptureTransform(BoardPage page, BoardElement element)
            {
                string id = element.Id;
                double left = element.Left, top = element.Top, width = element.Width, height = element.Height;
                double rotation = element.Rotation;
                return () => SetElementTransform(page, id, left, top, width, height, rotation);
            }

            public UndoableCommand CreateCommand(TeachingExitChoice choice)
            {
                var steps = new List<UndoableCommand>();
                if (choice != TeachingExitChoice.KeepTransforms) steps.AddRange(_ink);
                if (choice != TeachingExitChoice.KeepInk) steps.AddRange(_transforms);
                return new UndoableCommand("保留本次课堂修改",
                    () => { foreach (var step in steps) step.Execute(); },
                    () => { for (int i = steps.Count - 1; i >= 0; i--) steps[i].Undo(); });
            }
        }

        private void SaveTeachingCopy_Click(object sender, RoutedEventArgs e)
        {
            TeachingMenuPopup.IsOpen = false;
            SaveTeachingCopy();
        }

        private bool SaveTeachingCopy()
        {
            if (_teachingSession == null || _isPreviewMode) return false;
            FinishCanvasInteraction();
            try
            {
                string directory = string.IsNullOrWhiteSpace(_documentPath) ? null : Path.GetDirectoryName(_documentPath);
                string title = _document.Title + " - 课堂记录";
                var dialog = new SaveFileDialog
                {
                    Title = "另存课堂记录",
                    FileName = MakeSafeFileName(title) + ".wboard",
                    InitialDirectory = Directory.Exists(directory) ? directory : _recentDocumentStore.LibraryDirectory,
                    Filter = "白板课件 (*.wboard)|*.wboard",
                    DefaultExt = ".wboard",
                    AddExtension = true,
                    OverwritePrompt = true
                };
                if (!_chooseSavePath(dialog, false)) return false;
                string path = Path.GetFullPath(dialog.FileName);
                if (!string.IsNullOrWhiteSpace(_documentPath) &&
                    string.Equals(Path.GetFullPath(_documentPath), path, StringComparison.OrdinalIgnoreCase))
                {
                    _showSaveError("课堂记录不能覆盖备课原稿，请另选文件名。");
                    return false;
                }
                var copy = SnapshotDocument(_document);
                copy.Title = title;
                copy.Id = Guid.NewGuid().ToString("N");
                _documentStore.SaveFromEditor(path, copy);
                try { _recentDocumentStore.Add(path); }
                catch (Exception ex) { ApplicationLog.Error("Failed to remember the classroom copy.", ex); }
                return true;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Failed to save the classroom copy.", ex);
                _showSaveError("另存课堂记录失败，已保留本次授课内容。\n\n" + ex.Message);
                return false;
            }
        }
    }
}

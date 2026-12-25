using ClassroomAi.Wpf;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        // Infrared touch smart-blackboard anti-mistouch thresholds (14 DIP drag threshold + 280ms double-tap debounce)
        internal const double OrbDragThresholdDip = 14.0;
        private bool _orbPointerDown;
        private bool _orbDragged;
        private Point _orbDragStartPoint;
        private double _orbStartOffsetX;
        private double _orbStartOffsetY;
        private DateTime _lastOrbToggleUtc = DateTime.MinValue;
        private CancellationTokenSource _canvasSpeakCts;
        private CancellationTokenSource _imageOcrCts;
        private bool _isWindowClosing;
        private readonly Dictionary<string, string> _imageOcrCache = new Dictionary<string, string>(StringComparer.Ordinal);
        private bool _imageOcrBusy;

        private void CancelImageOcr()
        {
            CancellationTokenSource cts = _imageOcrCts;
            _imageOcrCts = null;
            _imageOcrBusy = false;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
        }

        private CancellationTokenSource BeginImageOcrOperation()
        {
            CancellationTokenSource previous = _imageOcrCts;
            var cts = new CancellationTokenSource();
            _imageOcrCts = cts;
            _imageOcrBusy = true;
            if (previous != null)
            {
                try { previous.Cancel(); } catch { }
            }
            return cts;
        }

        private void EndImageOcrOperation(CancellationTokenSource cts)
        {
            if (ReferenceEquals(_imageOcrCts, cts))
            {
                _imageOcrCts = null;
                _imageOcrBusy = false;
            }
            try { cts.Dispose(); } catch { }
        }

        private bool IsImageOcrContextStillValid(
            CancellationTokenSource cts,
            BoardDocument expectedDocument,
            string expectedPageId,
            bool expectedTeachingMode)
        {
            return !_isWindowClosing &&
                   !cts.IsCancellationRequested &&
                   ReferenceEquals(_imageOcrCts, cts) &&
                   ReferenceEquals(_document, expectedDocument) &&
                   string.Equals(_activePageId, expectedPageId, StringComparison.Ordinal) &&
                   _isTeachingMode == expectedTeachingMode;
        }

        // ==================== Floating AI English Companion Orb ====================

        private void AiOrbButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (AiCompanionDock == null || BoardLayoutGrid == null) return;
            _orbPointerDown = true;
            _orbDragged = false;
            _orbDragStartPoint = e.GetPosition(BoardLayoutGrid);
            _orbStartOffsetX = AiCompanionTranslate.X;
            _orbStartOffsetY = AiCompanionTranslate.Y;
            AiOrbButton.CaptureMouse();
        }

        private void AiOrbButton_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_orbPointerDown || BoardLayoutGrid == null) return;
            Point current = e.GetPosition(BoardLayoutGrid);
            double dx = current.X - _orbDragStartPoint.X;
            double dy = current.Y - _orbDragStartPoint.Y;
            if (!_orbDragged && (Math.Abs(dx) > OrbDragThresholdDip || Math.Abs(dy) > OrbDragThresholdDip))
            {
                _orbDragged = true;
                AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            }
            if (!_orbDragged) return;

            double maxLeft = -(Math.Max(0, BoardLayoutGrid.ActualWidth - 96));
            double maxUp = -(Math.Max(0, BoardLayoutGrid.ActualHeight - 120));
            AiCompanionTranslate.X = Math.Max(maxLeft, Math.Min(0, _orbStartOffsetX + dx));
            AiCompanionTranslate.Y = Math.Max(maxUp, Math.Min(60, _orbStartOffsetY + dy));
        }

        private void AiOrbButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_orbPointerDown) return;
            _orbPointerDown = false;
            if (AiOrbButton.IsMouseCaptured) AiOrbButton.ReleaseMouseCapture();

            if (_orbDragged)
            {
                // Snap gently to nearest vertical edge (left or right) like iFlytek floating orb
                if (BoardLayoutGrid != null && BoardLayoutGrid.ActualWidth > 200)
                {
                    double half = -(BoardLayoutGrid.ActualWidth - 96) * 0.5;
                    AiCompanionTranslate.X = AiCompanionTranslate.X < half
                        ? -(BoardLayoutGrid.ActualWidth - 96)
                        : 0;
                }
                _orbDragged = false;
                e.Handled = true;
                return;
            }

            DateTime now = DateTime.UtcNow;
            if ((now - _lastOrbToggleUtc).TotalMilliseconds >= 260)
            {
                _lastOrbToggleUtc = now;
                ToggleAiCompanionMenu();
            }
            e.Handled = true;
        }

        internal void ToggleAiCompanionMenu()
        {
            if (AiCompanionMenuPanel == null) return;
            bool nextVisible = AiCompanionMenuPanel.Visibility != Visibility.Visible;
            AiCompanionMenuPanel.Visibility = nextVisible ? Visibility.Visible : Visibility.Collapsed;
            UpdateAiOrbSelectedPracticeState();
        }

        internal void RefreshAiCompanionOrbState()
        {
            if (AiCompanionDock == null) return;
            AiCompanionDock.Visibility = _isPreviewMode ? Visibility.Collapsed : Visibility.Visible;

            bool tutorAlive = _tutorWindow != null;
            bool transAlive = _translationWindow != null;
            bool anyMinimized = (_tutorWindow != null && !_tutorWindow.IsVisible) ||
                                (_translationWindow != null && !_translationWindow.IsVisible);

            if (AiOrbActiveDot != null)
                AiOrbActiveDot.Visibility = (tutorAlive || transAlive) ? Visibility.Visible : Visibility.Collapsed;

            if (AiOrbStatusTag != null && AiOrbStatusTagText != null)
            {
                if (_tutorWindow != null && !_tutorWindow.IsVisible)
                {
                    AiOrbStatusTagText.Text = "外教已收起";
                    AiOrbStatusTag.Visibility = Visibility.Visible;
                }
                else if (_translationWindow != null && !_translationWindow.IsVisible)
                {
                    AiOrbStatusTagText.Text = "互译已收起";
                    AiOrbStatusTag.Visibility = Visibility.Visible;
                }
                else
                {
                    AiOrbStatusTag.Visibility = Visibility.Collapsed;
                }
            }
            UpdateAiOrbSelectedPracticeState();
        }

        private bool CanOcrImageElement(BoardElement element)
        {
            if (element == null ||
                element.Type != BoardElementType.Image ||
                string.IsNullOrWhiteSpace(element.AssetId))
                return false;

            string assetName = _document?.Assets?.FirstOrDefault(a => a.Id == element.AssetId)?.FileName;
            if (!string.IsNullOrWhiteSpace(assetName) &&
                (assetName.Contains("定格") ||
                 assetName.Contains("立体几何") ||
                 assetName.Contains("立体图") ||
                 assetName.Contains("展开图") ||
                 assetName.Contains("三视图") ||
                 assetName.Contains("切面") ||
                 assetName.Contains("函数图像")))
            {
                return false;
            }
            return true;
        }

        private void UpdateAiOrbSelectedPracticeState()
        {
            if (AiOrbPracticeSelectedButton == null) return;
            BoardElement selected = GetSelectedElements().Count == 1 ? FindElement(_selectedElementId) : null;
            bool isText = CanTranslateElement(selected);
            bool isImage = !isText && CanOcrImageElement(selected);
            AiOrbPracticeSelectedButton.IsEnabled = isText || isImage;
            AiOrbPracticeSelectedButton.Content = isImage ? "🎯 图片识字跟读" : "🎯 选中文本跟读";
        }

        private void AiOrbTutorSplit_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            OpenTutorFromCompanion(dockRight: true);
        }

        private void AiOrbTranslateSplit_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            OpenTranslationFromCompanion(dockRight: true);
        }

        private async void AiOrbPracticeSelected_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            BoardElement selected = GetSelectedElements().Count == 1 ? FindElement(_selectedElementId) : null;
            if (CanTranslateElement(selected))
                OpenTutorForPracticeSentence(selected.Content, dockRight: true);
            else if (CanOcrImageElement(selected))
                await PracticeOcrImageElementAsync(selected);
            else
                OpenTutorFromCompanion(dockRight: true);
        }

        private void AiOrbReview_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            OpenTutorFromCompanion(dockRight: true);
            _tutorWindow?.OpenClassroomReviewIfReady();
        }

        private void AiOrbPreflight_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            OpenClassroomPreflightWindow();
        }

        internal void OpenClassroomPreflightWindow(Window ownerOverride = null)
        {
            if (_isPreviewMode) return;
            try
            {
                string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string aiClassroomDir = Path.Combine(localData, "ltpara", "Whiteboard", "AIClassroom");
                var pronunciationSettings = new PronunciationApiSettingsStore(
                    Path.Combine(aiClassroomDir, "pronunciation-api.json"));
                var preflight = new ClassroomPreflightWindow(
                    GetClassroomAiModelRoot(),
                    AppDomain.CurrentDomain.BaseDirectory,
                    () => GetTranslationApiSettingsStore().Load(),
                    () => pronunciationSettings.Load(),
                    () => GetTranslationApiSettingsStore().UseDedicatedHunyuanTranslator)
                {
                    Owner = ownerOverride ?? this
                };
                preflight.ShowDialog();
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Unable to open classroom preflight check window.", ex);
                ResourceMessage("打开课堂体检窗口失败：" + ex.Message);
            }
        }

        internal void OpenTutorFromCompanion(bool dockRight = true)
        {
            if (_isPreviewMode) return;
            OpenTutorWindowCore(dockRight: dockRight);
            RefreshAiCompanionOrbState();
        }

        internal void OpenTranslationFromCompanion(bool dockRight = true)
        {
            if (_isPreviewMode) return;
            OpenTranslationWindowCore(dockRight: dockRight);
            RefreshAiCompanionOrbState();
        }

        internal void OpenTutorForPracticeSentence(string sentence, bool dockRight = true)
        {
            if (_isPreviewMode) return;
            string cleaned = (sentence ?? string.Empty).Trim();
            OpenTutorWindowCore(dockRight: dockRight);
            if (_tutorWindow != null && !string.IsNullOrEmpty(cleaned))
                _tutorWindow.EnterPracticeModeFromExternal(cleaned);
            RefreshAiCompanionOrbState();
        }

        // ==================== Canvas Selected-Text / Image-OCR Following Capsule Bar ====================

        internal void UpdateCanvasTextQuickBar()
        {
            if (CanvasTextQuickBar == null) return;
            if (_isPreviewMode || _canvasTextEditor != null)
            {
                CanvasTextQuickBar.Visibility = Visibility.Collapsed;
                return;
            }

            List<BoardElement> selection = GetSelectedElements();
            BoardElement element = selection.Count == 1 ? selection[0] : null;
            bool isText = CanTranslateElement(element);
            bool isImage = !isText && CanOcrImageElement(element);
            if (!isText && !isImage)
            {
                CanvasTextQuickBar.Visibility = Visibility.Collapsed;
                UpdateAiOrbSelectedPracticeState();
                return;
            }

            bool isFlashcard = isText && WordFlashcardHelper.IsFlashcard(element);
            if (CanvasQuickFlipCardButton != null)
            {
                if (isFlashcard && WordFlashcardHelper.TryParse(element.FlashcardPayload, out WordFlashcardData cardData))
                {
                    CanvasQuickFlipCardButton.Content = cardData.ShowingBack ? "🔄 翻回单词" : "🔄 翻面看释义";
                    CanvasQuickFlipCardButton.Visibility = Visibility.Visible;
                }
                else
                {
                    CanvasQuickFlipCardButton.Visibility = Visibility.Collapsed;
                }
            }

            if (CanvasQuickSpeakButton != null && _canvasSpeakCts == null &&
                !(_quickTranslatePlayback != null && _quickTranslatePlayback.IsPlaying))
            {
                CanvasQuickSpeakButton.Content = isImage ? "🔊 识字朗读" : (isFlashcard ? "🔊 读单词" : "🔊 朗读");
                CanvasQuickSpeakButton.ToolTip = isImage
                    ? "自动识别图片中的英文/中文并直接朗读（Windows 内置离线 OCR）"
                    : "直接朗读当前选中的英文/中文文本";
            }
            if (CanvasQuickTranslateButton != null)
            {
                CanvasQuickTranslateButton.Content = isImage ? "🌐 识字互译" : "🌐 互译";
                CanvasQuickTranslateButton.Visibility = isFlashcard ? Visibility.Collapsed : Visibility.Visible;
                CanvasQuickTranslateButton.ToolTip = isImage
                    ? "自动识别图片文字并一键中英互译（支持插入双语卡片到白板）"
                    : "一键中英互译并弹出双语浮卡";
            }
            if (CanvasQuickPracticeButton != null)
            {
                CanvasQuickPracticeButton.Content = isImage ? "🎯 识字跟读" : (isFlashcard ? "🎯 跟读单词" : "🎯 外教跟读");
                CanvasQuickPracticeButton.ToolTip = isImage
                    ? "识别图片中的英文句子直接送入右侧外教逐句领读与跟读打分"
                    : "将选中句子直接送入右侧分屏外教进行跟读打分";
            }

            CanvasTextQuickBar.Visibility = Visibility.Visible;
            UpdateAiOrbSelectedPracticeState();

            // Position capsule directly above (or below if near top edge) the selected canvas element
            FrameworkElement visual = BoardCanvas?.Children.OfType<FrameworkElement>()
                .FirstOrDefault(v => v.Tag as string == element.Id);
            if (visual != null && BoardLayoutGrid != null && BoardLayoutGrid.ActualWidth > 100 &&
                PresentationSource.FromVisual(visual) != null && PresentationSource.FromVisual(BoardLayoutGrid) != null)
            {
                try
                {
                    Point topLeft = visual.TransformToAncestor(BoardLayoutGrid).Transform(new Point(0, 0));
                    Point bottomRight = visual.TransformToAncestor(BoardLayoutGrid)
                        .Transform(new Point(visual.ActualWidth > 0 ? visual.ActualWidth : element.Width,
                                             visual.ActualHeight > 0 ? visual.ActualHeight : element.Height));
                    double barWidth = isImage ? 356 : (isFlashcard ? 344 : 308);
                    double barHeight = 46;
                    double left = (topLeft.X + bottomRight.X - barWidth) * 0.5;
                    double top = topLeft.Y - barHeight - 10;
                    if (top < 10) top = bottomRight.Y + 10;

                    left = Math.Max(12, Math.Min(Math.Max(12, BoardLayoutGrid.ActualWidth - barWidth - 12), left));
                    top = Math.Max(10, Math.Min(Math.Max(10, BoardLayoutGrid.ActualHeight - barHeight - 70), top));
                    CanvasTextQuickBar.Margin = new Thickness(left, top, 0, 0);
                    CanvasTextQuickBar.HorizontalAlignment = HorizontalAlignment.Left;
                    CanvasTextQuickBar.VerticalAlignment = VerticalAlignment.Top;
                    return;
                }
                catch
                {
                }
            }

            CanvasTextQuickBar.Margin = new Thickness(0, 14, 0, 0);
            CanvasTextQuickBar.HorizontalAlignment = HorizontalAlignment.Center;
            CanvasTextQuickBar.VerticalAlignment = VerticalAlignment.Top;
        }

        private async Task<string> RecognizeCanvasImageTextAsync(BoardElement imageElement, CancellationToken token)
        {
            if (!CanOcrImageElement(imageElement)) return string.Empty;

            PictureSettings pic = imageElement.Picture;
            string cropKey = pic == null
                ? "full"
                : $"{pic.X:F3},{pic.Y:F3},{pic.Width:F3},{pic.Height:F3}";
            string cacheKey = imageElement.AssetId + "|" + cropKey;
            if (_imageOcrCache.TryGetValue(cacheKey, out string cached))
                return cached;

            BitmapSource bitmap = GetImageSource(imageElement.AssetId);
            if (bitmap == null) return string.Empty;

            if (pic != null && (pic.X > 0.001 || pic.Y > 0.001 || pic.Width < 0.999 || pic.Height < 0.999))
            {
                int px = Math.Max(0, Math.Min(bitmap.PixelWidth - 1, (int)Math.Round(pic.X * bitmap.PixelWidth)));
                int py = Math.Max(0, Math.Min(bitmap.PixelHeight - 1, (int)Math.Round(pic.Y * bitmap.PixelHeight)));
                int pw = Math.Max(1, Math.Min(bitmap.PixelWidth - px, (int)Math.Round(pic.Width * bitmap.PixelWidth)));
                int ph = Math.Max(1, Math.Min(bitmap.PixelHeight - py, (int)Math.Round(pic.Height * bitmap.PixelHeight)));
                if (pw > 4 && ph > 4)
                    bitmap = new CroppedBitmap(bitmap, new Int32Rect(px, py, pw, ph));
            }

            if (!WindowsBuiltInOcrService.IsAvailable(out _))
            {
                ShowImageOcrNotice("未检测到 Windows 内置 OCR 语言包，请在系统设置中启用中文或英文语言识别组件。");
                return string.Empty;
            }

            string rawText = await WindowsBuiltInOcrService.RecognizeBitmapAsync(bitmap, token);
            if (token.IsCancellationRequested || _isWindowClosing)
                return string.Empty;
            if (string.IsNullOrWhiteSpace(rawText))
            {
                ShowImageOcrNotice("未在选中图片中识别到清晰文字，请放大或截取更清晰的教材图片后重试。");
                return string.Empty;
            }

            string normalized = rawText.Trim();
            _imageOcrCache[cacheKey] = normalized;
            return normalized;
        }

        private void ShowImageOcrNotice(string message)
        {
            if (QuickTranslateCard == null) return;
            QuickTranslateSourceText.Text = "🖼️ 白板图片识字（Windows 离线 OCR）";
            QuickTranslateDirectionBadge.Text = "识字提示";
            QuickTranslateResultText.Text = message;
            QuickTranslateStatusText.Text = "无需联网与额外插件，自动使用系统内置 OCR 引擎";
            QuickTranslateSpeakButton.IsEnabled = false;
            QuickTranslateCopyButton.IsEnabled = false;
            QuickTranslateAppendButton.Visibility = Visibility.Collapsed;
            QuickTranslateCard.Visibility = Visibility.Visible;
        }

        internal static List<string> SplitOcrSentences(string ocrText)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(ocrText)) return result;

            string[] rawLines = ocrText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string line in rawLines)
            {
                string trimmedLine = line.Trim();
                if (trimmedLine.Length == 0) continue;
                string[] parts = Regex.Split(trimmedLine, @"(?<=[\.\!\?。！？])\s+");
                foreach (string part in parts)
                {
                    string cleaned = part.Trim();
                    if (cleaned.Length >= 2)
                        result.Add(cleaned);
                }
            }
            return result;
        }

        private async Task PracticeOcrImageElementAsync(BoardElement imageElement)
        {
            if (_isWindowClosing || _imageOcrBusy || !CanOcrImageElement(imageElement)) return;
            BoardDocument expectedDocument = _document;
            string expectedPageId = _activePageId;
            bool expectedTeachingMode = _isTeachingMode;
            CancellationTokenSource ocrCts = BeginImageOcrOperation();
            object prevLabel = CanvasQuickPracticeButton?.Content;
            if (CanvasQuickPracticeButton != null) CanvasQuickPracticeButton.Content = "🔍 识别中…";
            try
            {
                string recognized = await RecognizeCanvasImageTextAsync(imageElement, ocrCts.Token);
                if (!IsImageOcrContextStillValid(ocrCts, expectedDocument, expectedPageId, expectedTeachingMode)) return;
                if (string.IsNullOrWhiteSpace(recognized)) return;

                List<string> sentences = SplitOcrSentences(recognized);
                if (sentences.Count == 0) return;

                OpenTutorWindowCore(dockRight: true);
                if (_tutorWindow != null)
                {
                    if (sentences.Count == 1)
                        _tutorWindow.EnterPracticeModeFromExternal(sentences[0]);
                    else
                        _tutorWindow.LoadOcrLessonSentencesFromExternal(sentences);
                }
                RefreshAiCompanionOrbState();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (IsImageOcrContextStillValid(ocrCts, expectedDocument, expectedPageId, expectedTeachingMode))
                {
                    ApplicationLog.Error("Canvas image OCR practice failed.", ex);
                    ShowImageOcrNotice("图片识字跟读失败：" + ex.Message);
                }
            }
            finally
            {
                bool isStillCurrent = ReferenceEquals(_imageOcrCts, ocrCts);
                EndImageOcrOperation(ocrCts);
                if (isStillCurrent && !_isWindowClosing)
                {
                    if (CanvasQuickPracticeButton != null && prevLabel != null)
                        CanvasQuickPracticeButton.Content = prevLabel;
                    UpdateCanvasTextQuickBar();
                }
            }
        }

        private async void CanvasQuickTranslate_Click(object sender, RoutedEventArgs e)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (CanTranslateElement(element))
            {
                TranslateSelectedElement_Click(sender, e);
                return;
            }
            if (_isWindowClosing || !CanOcrImageElement(element) || _imageOcrBusy) return;

            BoardDocument expectedDocument = _document;
            string expectedPageId = _activePageId;
            bool expectedTeachingMode = _isTeachingMode;
            CancellationTokenSource ocrCts = BeginImageOcrOperation();
            if (CanvasQuickTranslateButton != null) CanvasQuickTranslateButton.Content = "🔍 识别中…";
            try
            {
                string recognized = await RecognizeCanvasImageTextAsync(element, ocrCts.Token);
                if (!IsImageOcrContextStillValid(ocrCts, expectedDocument, expectedPageId, expectedTeachingMode)) return;
                if (!string.IsNullOrWhiteSpace(recognized))
                    await TranslateRawTextInQuickCardAsync(recognized, "🖼️ 图片识字：");
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (IsImageOcrContextStillValid(ocrCts, expectedDocument, expectedPageId, expectedTeachingMode))
                {
                    ApplicationLog.Error("Canvas image OCR translation failed.", ex);
                    ShowImageOcrNotice("图片识字互译失败：" + ex.Message);
                }
            }
            finally
            {
                bool isStillCurrent = ReferenceEquals(_imageOcrCts, ocrCts);
                EndImageOcrOperation(ocrCts);
                if (isStillCurrent && !_isWindowClosing)
                    UpdateCanvasTextQuickBar();
            }
        }

        private void CanvasQuickFlipCard_Click(object sender, RoutedEventArgs e)
        {
            FlipSelectedFlashcard();
        }

        internal bool FlipSelectedFlashcard()
        {
            BoardElement element = FindElement(_selectedElementId);
            BoardPage page = ActivePage;
            if (page == null || element == null || element.IsLocked ||
                !WordFlashcardHelper.TryParse(element.FlashcardPayload, out WordFlashcardData current))
                return false;

            void ClearPendingTextTracking()
            {
                _textEditOriginal = null;
                _textEditRichOriginal = null;
                _textEditElementId = null;
                _textEditPage = null;
            }

            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            ClearPendingTextTracking();

            WordFlashcardData before = current.Clone();
            WordFlashcardData after = current.Clone();
            after.ShowingBack = !before.ShowingBack;
            string elementId = element.Id;

            _history.Execute(new UndoableCommand("翻转单词闪卡",
                () =>
                {
                    ClearPendingTextTracking();
                    BoardElement target = page.Elements.FirstOrDefault(item => item.Id == elementId);
                    if (target != null) WordFlashcardHelper.ApplyFace(target, after);
                },
                () =>
                {
                    ClearPendingTextTracking();
                    BoardElement target = page.Elements.FirstOrDefault(item => item.Id == elementId);
                    if (target != null) WordFlashcardHelper.ApplyFace(target, before);
                }));

            _pagePreviewKeys.Remove(page.Id);
            RenderAll();
            UpdateCanvasTextQuickBar();
            return true;
        }

        private async void CanvasQuickPractice_Click(object sender, RoutedEventArgs e)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (CanTranslateElement(element))
            {
                OpenTutorForPracticeSentence(WordFlashcardHelper.GetSpokenText(element), dockRight: true);
                return;
            }
            if (CanOcrImageElement(element))
                await PracticeOcrImageElementAsync(element);
        }

        private async void CanvasQuickSpeak_Click(object sender, RoutedEventArgs e)
        {
            BoardElement element = FindElement(_selectedElementId);
            bool isText = CanTranslateElement(element);
            bool isImage = !isText && CanOcrImageElement(element);
            if (!isText && !isImage) return;

            if (_canvasSpeakCts != null)
            {
                CancelAllQuickSpeechPlayback();
                return;
            }

            string text;
            if (isImage)
            {
                if (_isWindowClosing || _imageOcrBusy) return;
                BoardDocument expectedDocument = _document;
                string expectedPageId = _activePageId;
                bool expectedTeachingMode = _isTeachingMode;
                CancellationTokenSource ocrCts = BeginImageOcrOperation();
                CanvasQuickSpeakButton.Content = "🔍 识别中…";
                try
                {
                    text = await RecognizeCanvasImageTextAsync(element, ocrCts.Token);
                    if (!IsImageOcrContextStillValid(ocrCts, expectedDocument, expectedPageId, expectedTeachingMode)) return;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (IsImageOcrContextStillValid(ocrCts, expectedDocument, expectedPageId, expectedTeachingMode))
                    {
                        ApplicationLog.Error("Canvas image OCR speak failed.", ex);
                        ShowImageOcrNotice("图片识字朗读失败：" + ex.Message);
                    }
                    return;
                }
                finally
                {
                    bool isStillCurrent = ReferenceEquals(_imageOcrCts, ocrCts);
                    EndImageOcrOperation(ocrCts);
                    if (isStillCurrent && !_isWindowClosing && CanvasQuickSpeakButton != null && _canvasSpeakCts == null)
                        CanvasQuickSpeakButton.Content = "🔊 识字朗读";
                }
                if (string.IsNullOrWhiteSpace(text))
                {
                    UpdateCanvasTextQuickBar();
                    return;
                }
            }
            else
            {
                text = WordFlashcardHelper.GetSpokenText(element);
            }

            EnsureQuickSpeechServices();
            if (_quickTranslateSpeech == null || _quickTranslatePlayback == null) return;

            CancelAllQuickSpeechPlayback();
            var cts = new CancellationTokenSource();
            _canvasSpeakCts = cts;
            CanvasQuickSpeakButton.Content = "⏹ 停止";

            try
            {
                SpeechSynthesisResult speech = await _quickTranslateSpeech.SynthesizeAsync(text, cts.Token);
                if (cts.IsCancellationRequested || speech?.Audio == null) return;
                await _quickTranslatePlayback.PlayAsync(speech.Audio, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Canvas quick speak failed.", ex);
            }
            finally
            {
                if (ReferenceEquals(_canvasSpeakCts, cts))
                {
                    _canvasSpeakCts = null;
                    if (!_isWindowClosing && CanvasQuickSpeakButton != null)
                    {
                        bool isFlashcard = !isImage && WordFlashcardHelper.IsFlashcard(element);
                        CanvasQuickSpeakButton.Content = isImage ? "🔊 识字朗读" : (isFlashcard ? "🔊 读单词" : "🔊 朗读");
                    }
                }
                cts.Dispose();
            }
        }
    }
}

using ClassroomAi.Wpf;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Safety;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using ClassroomAi.Sherpa;
using ClassroomAi.Windows;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private ITranslationService _translationService;
        private ITranslationService _marianPreviewService;
        private TranslationWindow _translationWindow;
        private Task _translationWindowCleanupTask;
        private TranslationApiSettingsStore _translationApiSettings;
        private TutorProcessService _sharedLocalTutor;
        private ILocalSpeechSynthesisService _quickTranslateSpeech;
        private IAudioPlaybackService _quickTranslatePlayback;
        private CancellationTokenSource _quickTranslateCts;
        private CancellationTokenSource _quickSpeakCts;
        private string _quickTranslateElementId;
        private BoardPage _quickTranslatePage;
        private string _quickTranslateSourceText;
        private string _quickTranslatedText;
        private int _bilingualInsertOffsetIndex;

        private void TeachingTranslation_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            OpenTranslationWindowCore(dockRight: false);
        }

        private void OpenTranslationTool_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isPreviewMode) return;
            OpenTranslationWindowCore(dockRight: false);
        }

        private void OpenTranslationWindowCore(bool dockRight = false)
        {
            FinishCanvasInteraction();

            if (_translationWindow != null)
            {
                if (!_translationWindow.IsVisible) _translationWindow.Show();
                if (_translationWindow.WindowState == WindowState.Minimized)
                    _translationWindow.WindowState = WindowState.Normal;
                if (dockRight)
                    _translationWindow.SetDockMode(CompanionDockMode.DockedRight);
                _translationWindow.Activate();
                RefreshAiCompanionOrbState();
                return;
            }

            TranslationWindowServices services = null;
            TranslationWindow window = null;
            try
            {
                services = CreateTranslationWindowServices();
                window = new TranslationWindow(services);
                services = null; // Ownership transferred to TranslationWindow.
                window.Closed += (closedSender, closedArgs) =>
                {
                    _translationWindowCleanupTask = ChainCleanupTask(_translationWindowCleanupTask, window.ShutdownCleanupTask);
                    if (ReferenceEquals(_translationWindow, window))
                        _translationWindow = null;
                    RefreshAiCompanionOrbState();
                    _sharedLocalTutor?.NotifyUiConsumersChanged();
                };
                window.Owner = this;
                _translationWindow = window;
                if (dockRight)
                    window.SetDockMode(CompanionDockMode.DockedRight);
                window.Show();
                RefreshAiCompanionOrbState();
            }
            catch (Exception exception)
            {
                if (window != null)
                {
                    if (ReferenceEquals(_translationWindow, window))
                        _translationWindow = null;
                    try { window.Close(); }
                    catch (Exception closeEx) { ApplicationLog.Error("Unable to close the failed translation window.", closeEx); }
                    _translationWindowCleanupTask = ChainCleanupTask(_translationWindowCleanupTask, window.ShutdownCleanupTask);
                }
                else if (services != null)
                {
                    _translationWindowCleanupTask = ChainCleanupTask(_translationWindowCleanupTask, DisposeFailedTranslationServicesAsync(services));
                }
                ApplicationLog.Error("Unable to open the classroom translation window.", exception);
                ResourceMessage("中英互译工具暂时无法启动。请检查翻译模型和音频设备状态。");
            }
        }

        private static async Task DisposeFailedTranslationServicesAsync(TranslationWindowServices services)
        {
            try { await services.DisposeAsync().ConfigureAwait(false); }
            catch (Exception disposeEx) { ApplicationLog.Error("Unable to dispose translation window services after startup failure.", disposeEx); }
        }

        private TranslationWindowServices CreateTranslationWindowServices()
        {
            WindowsAudioPlaybackService audioPlayback = null;
            try
            {
                ISpeechRecognitionService recognizer = GetSharedSpeechRecognitionService(out bool hasAnyAsr);
                ILocalSpeechSynthesisService speechSynthesis = GetSharedSpeechSynthesisService(
                    out bool hasEnglishSpeechVoice, out bool hasNeuralSpeechModel,
                    out bool hasDedicatedChineseSpeechModel);
                audioPlayback = new WindowsAudioPlaybackService();

                ITranslationService primaryTranslation = GetTranslationService();
                bool useLiveMarianPreview = _marianPreviewService != null &&
                    HasMarianTranslationModels(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "Translation"));
                ITranslationService previewTranslation = useLiveMarianPreview
                    ? _marianPreviewService
                    : null;

                return new TranslationWindowServices(
                    translation: primaryTranslation,
                    previewTranslation: previewTranslation,
                    speechRecognition: recognizer,
                    speechSynthesis: speechSynthesis,
                    audioPlayback: audioPlayback,
                    createAudioCapture: deviceNumber => new WindowsAudioCaptureService(
                        new WindowsAudioOptions(deviceNumber, maximumDurationSeconds: 615)),
                    resolveCaptureDeviceNumber: ResolveDefaultMicrophoneDeviceNumber,
                    hasSpeechRecognitionModel: hasAnyAsr,
                    hasSpeechSynthesis: hasEnglishSpeechVoice || hasNeuralSpeechModel || hasDedicatedChineseSpeechModel,
                    openSettings: OpenTranslationApiSettings,
                    describeBackend: DescribeTranslationBackend,
                    isOnlineEnabled: IsOnlineTranslationEnabled,
                    insertToWhiteboard: InsertBilingualCardToWhiteboard,
                    ownsVoiceServices: false,
                    ownsPlayback: true,
                    openTutorWindow: () => OpenTutorFromCompanion(dockRight: true),
                    sendToTutorPractice: sentence => OpenTutorForPracticeSentence(sentence, dockRight: true),
                    onMinimizedToOrb: RefreshAiCompanionOrbState,
                    insertWordFlashcard: data => InsertWordFlashcardToWhiteboard(data),
                    setOnlineMode: SetOnlineModeEnabled,
                    enableLivePreviewTranslation: useLiveMarianPreview,
                    subscribeTranslationQueueState: handler => GetSharedTutorService().SubscribeTranslationQueueState(handler),
                    isTutorReplyActive: () => _tutorWindow?.IsTutorReplyInProgress == true);
            }
            catch
            {
                try { audioPlayback?.Dispose(); } catch { }
                throw;
            }
        }

        private static bool HasMarianTranslationModels(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return false;
            try
            {
                return Directory.GetFiles(directory, "*.onnx", SearchOption.AllDirectories).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool HasVoskModelAt(string directory)
        {
            return File.Exists(Path.Combine(directory, "manifest.json")) &&
                File.Exists(Path.Combine(directory, "am", "final.mdl")) &&
                File.Exists(Path.Combine(directory, "conf", "model.conf"));
        }

        private static int? ResolveDefaultMicrophoneDeviceNumber()
        {
            try
            {
                IReadOnlyList<AudioInputDevice> devices = WindowsAudioCaptureService.GetInputDevices();
                if (devices != null && devices.Count > 0)
                    return devices[0].DeviceNumber;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Unable to enumerate capture devices for live translation.", ex);
            }
            return null;
        }

        internal void InsertBilingualCardToWhiteboard(string sourceText, string translatedText)
        {
            if (ActivePage == null) return;
            string source = (sourceText ?? string.Empty).Trim();
            string translated = (translatedText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(source) && string.IsNullOrEmpty(translated)) return;

            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            CommitSelectedElementGeometry();

            BoardPage page = ActivePage;
            double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
            double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
            int maxChars = Math.Max(source.Length, translated.Length);
            double cardWidth = Math.Max(300, Math.Min(Math.Min(540, canvasW - 80), 220 + maxChars * 7.5));
            int estimatedLines = Math.Max(1, (int)Math.Ceiling(source.Length / Math.Max(16.0, cardWidth / 15.0))) +
                                 Math.Max(1, (int)Math.Ceiling(translated.Length / Math.Max(16.0, cardWidth / 15.0)));
            double cardHeight = Math.Max(92, Math.Min(canvasH - 80, 34 + estimatedLines * 30));

            int slot = _bilingualInsertOffsetIndex++ % 5;
            double left = Math.Max(24, Math.Min(canvasW - cardWidth - 24, (canvasW - cardWidth) * 0.5 + (slot - 2) * 24));
            double top = Math.Max(24, Math.Min(canvasH - cardHeight - 24, (canvasH - cardHeight) * 0.35 + slot * 22));

            BoardElement card = BoardElement.CreateText(left, top);
            card.Width = cardWidth;
            card.Height = cardHeight;
            card.Content = string.IsNullOrEmpty(source)
                ? translated
                : (string.IsNullOrEmpty(translated) ? source : source + "\n" + translated);
            card.FontFamily = "Microsoft YaHei UI";
            card.FontSize = 20;
            card.TextColor = "#FF1E293B";
            card.FillColor = "#FFF0F7FF";
            card.TextVerticalAlignment = BoardTextVerticalAlignment.Center;
            card.RichText = BuildBilingualRichText(source, translated);

            page.Elements.Add(card);
            string capacityError = DocumentCapacity.GetPageError(page);
            page.Elements.Remove(card);
            if (capacityError != null)
            {
                CapacityRejected(capacityError);
                return;
            }

            string cardId = card.Id;
            _history.Execute(new UndoableCommand("插入中英互译卡片",
                () =>
                {
                    if (!page.Elements.Any(item => item.Id == cardId))
                        page.Elements.Add(card);
                },
                () => page.Elements.RemoveAll(item => item.Id == cardId)));

            if (!_isTeachingMode && !_isPreviewMode)
                SelectOnly(cardId);
            RenderAll();
        }

        internal BoardElement InsertWordFlashcardToWhiteboard(WordFlashcardData data)
        {
            if (ActivePage == null || data == null || string.IsNullOrWhiteSpace(data.Word))
                return null;

            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            CommitSelectedElementGeometry();

            BoardPage page = ActivePage;
            double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
            double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
            BoardElement card = WordFlashcardHelper.CreateFlashcardElement(data, canvasW, canvasH, _bilingualInsertOffsetIndex++);

            page.Elements.Add(card);
            string capacityError = DocumentCapacity.GetPageError(page);
            page.Elements.Remove(card);
            if (capacityError != null)
            {
                CapacityRejected(capacityError);
                return null;
            }

            string cardId = card.Id;
            _history.Execute(new UndoableCommand("生成单词闪卡",
                () =>
                {
                    if (!page.Elements.Any(item => item.Id == cardId))
                        page.Elements.Add(card);
                },
                () => page.Elements.RemoveAll(item => item.Id == cardId)));

            if (!_isTeachingMode && !_isPreviewMode)
                SelectOnly(cardId);
            _pagePreviewKeys.Remove(page.Id);
            RenderAll();
            return card;
        }

        private static BoardRichText BuildBilingualRichText(string source, string translated)
        {
            var paragraphs = new List<BoardTextParagraph>();
            if (!string.IsNullOrEmpty(source))
            {
                paragraphs.Add(new BoardTextParagraph
                {
                    Alignment = BoardTextAlignment.Left,
                    Runs = new List<BoardTextRun>
                    {
                        new BoardTextRun
                        {
                            Text = source,
                            FontFamily = "Microsoft YaHei UI",
                            FontSize = 20,
                            Color = "#FF1E293B",
                            Bold = true
                        }
                    }
                });
            }
            if (!string.IsNullOrEmpty(translated))
            {
                paragraphs.Add(new BoardTextParagraph
                {
                    Alignment = BoardTextAlignment.Left,
                    Runs = new List<BoardTextRun>
                    {
                        new BoardTextRun
                        {
                            Text = translated,
                            FontFamily = "Microsoft YaHei UI",
                            FontSize = 20,
                            Color = "#FF1D4ED8",
                            Bold = false
                        }
                    }
                });
            }
            return new BoardRichText { Paragraphs = paragraphs };
        }

        // ==================== Canvas Selected-Text One-Click Translation ====================

        private static bool CanTranslateElement(BoardElement element)
        {
            if (element == null) return false;
            bool supportsText = element.Type == BoardElementType.Text || element.IsClosedShape;
            return supportsText && !string.IsNullOrWhiteSpace(element.Content);
        }

        private void TranslateSelectedElement_Click(object sender, RoutedEventArgs e)
        {
            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            BoardElement element = FindElement(_selectedElementId);
            if (!CanTranslateElement(element)) return;
            _ = TranslateCanvasElementAsync(element);
        }

        internal Task TranslateCanvasElementAsync(BoardElement element)
        {
            if (element == null || !CanTranslateElement(element)) return Task.CompletedTask;
            return TranslateTextInQuickCardCoreAsync(element.Content.Trim(), element, sourcePrefixHint: null);
        }

        internal Task TranslateRawTextInQuickCardAsync(string sourceText, string sourcePrefixHint = "🖼️ 图片识字：")
        {
            string cleaned = (sourceText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleaned)) return Task.CompletedTask;
            return TranslateTextInQuickCardCoreAsync(cleaned, appendTarget: null, sourcePrefixHint: sourcePrefixHint);
        }

        private async Task TranslateTextInQuickCardCoreAsync(
            string sourceText, BoardElement appendTarget, string sourcePrefixHint)
        {
            if (string.IsNullOrWhiteSpace(sourceText)) return;

            K12SafetyDecision safety = K12ContentGuard.CheckTranslationInput(sourceText);
            if (!safety.IsAllowed)
            {
                QuickTranslateSourceText.Text = "（已拦截）";
                QuickTranslateDirectionBadge.Text = "安全护栏";
                QuickTranslateResultText.Text = safety.UserNotice;
                QuickTranslateStatusText.Text = "K12 课堂合规保护";
                QuickTranslateSpeakButton.IsEnabled = false;
                QuickTranslateCopyButton.IsEnabled = false;
                QuickTranslateAppendButton.IsEnabled = false;
                QuickTranslateCard.Visibility = Visibility.Visible;
                return;
            }

            CancellationTokenSource previousTranslateCts = _quickTranslateCts;
            var cts = new CancellationTokenSource();
            _quickTranslateCts = cts;
            previousTranslateCts?.Cancel();

            _quickTranslateElementId = appendTarget?.Id;
            _quickTranslatePage = appendTarget != null ? ActivePage : null;
            _quickTranslateSourceText = sourceText;
            _quickTranslatedText = null;

            string displaySource = sourceText.Length > 140 ? sourceText.Substring(0, 140) + "…" : sourceText;
            QuickTranslateSourceText.Text = string.IsNullOrEmpty(sourcePrefixHint)
                ? displaySource
                : sourcePrefixHint + displaySource;
            QuickTranslateDirectionBadge.Text = "自动识别";
            QuickTranslateResultText.Text = "正在翻译…";
            QuickTranslateStatusText.Text = string.Empty;
            QuickTranslateSpeakButton.IsEnabled = false;
            QuickTranslateCopyButton.IsEnabled = false;
            QuickTranslateAppendButton.IsEnabled = false;
            if (appendTarget != null)
            {
                QuickTranslateAppendButton.Content = "➕ 译文追加到下方";
                QuickTranslateAppendButton.Visibility = appendTarget.IsLocked ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                QuickTranslateAppendButton.Content = "📌 插入双语卡片";
                QuickTranslateAppendButton.Visibility = ActivePage != null ? Visibility.Visible : Visibility.Collapsed;
            }
            QuickTranslateCard.Visibility = Visibility.Visible;

            try
            {
                var request = new TranslationRequest(sourceText, TranslationDirection.Auto);
                TranslationResult result = await GetTranslationService().TranslateAsync(request, cts.Token);
                if (cts.IsCancellationRequested || QuickTranslateCard.Visibility != Visibility.Visible) return;

                _quickTranslatedText = result.TranslatedText;
                QuickTranslateResultText.Text = string.IsNullOrWhiteSpace(result.TranslatedText)
                    ? "（未返回译文）"
                    : result.TranslatedText;

                QuickTranslateDirectionBadge.Text = result.Direction == TranslationDirection.ChineseToEnglish
                    ? "中 → 英"
                    : (result.Direction == TranslationDirection.EnglishToChinese ? "英 → 中" : "自动识别");

                string engineTag = TutorK12Helpers.FormatEngineDisplayTag(result.ProviderName);
                QuickTranslateStatusText.Text = result.Status == TranslationStatus.DirectionRequired
                    ? "请先打开完整翻译窗口手动选择方向"
                    : (string.IsNullOrEmpty(engineTag)
                        ? $"{result.Elapsed.TotalMilliseconds:F0} ms"
                        : $"{engineTag} · {result.Elapsed.TotalMilliseconds:F0} ms");

                bool hasOutput = !string.IsNullOrWhiteSpace(_quickTranslatedText) &&
                                 result.Status != TranslationStatus.DirectionRequired;
                QuickTranslateSpeakButton.IsEnabled = hasOutput;
                QuickTranslateCopyButton.IsEnabled = hasOutput;
                QuickTranslateAppendButton.IsEnabled = hasOutput &&
                    (appendTarget == null ? ActivePage != null : !appendTarget.IsLocked);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                QuickTranslateResultText.Text = "翻译失败：" + ex.Message;
                QuickTranslateStatusText.Text = "可检查在线 API 或离线翻译模型";
                ApplicationLog.Error("Quick canvas text translation failed.", ex);
            }
            finally
            {
                if (ReferenceEquals(_quickTranslateCts, cts))
                    _quickTranslateCts = null;
                cts.Dispose();
            }
        }

        private void QuickTranslateCopy_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_quickTranslatedText)) return;
            try
            {
                Clipboard.SetText(_quickTranslatedText);
                QuickTranslateStatusText.Text = "已复制译文到剪贴板";
            }
            catch
            {
            }
        }

        private void QuickTranslateAppend_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_quickTranslateElementId))
            {
                if (!string.IsNullOrWhiteSpace(_quickTranslatedText))
                {
                    InsertBilingualCardToWhiteboard(_quickTranslateSourceText, _quickTranslatedText);
                    QuickTranslateStatusText.Text = "已将图片识字双语卡片插入白板（可 Ctrl+Z 撤销）";
                    QuickTranslateAppendButton.IsEnabled = false;
                }
                return;
            }
            AppendQuickTranslationToElement();
        }

        internal bool AppendQuickTranslationToElement()
        {
            if (string.IsNullOrWhiteSpace(_quickTranslatedText) ||
                _quickTranslatePage == null ||
                string.IsNullOrWhiteSpace(_quickTranslateElementId))
                return false;

            BoardPage page = _quickTranslatePage;
            string elementId = _quickTranslateElementId;
            BoardElement element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element == null || element.IsLocked) return false;

            string oldContent = element.Content ?? string.Empty;
            BoardRichText oldRich = element.RichText?.Clone();
            double oldHeight = element.Height;
            string appended = _quickTranslatedText.Trim();
            string newContent = string.IsNullOrEmpty(oldContent) ? appended : oldContent.TrimEnd() + "\n" + appended;

            BoardRichText newRich = null;
            if (element.Type == BoardElementType.Text)
            {
                newRich = oldRich != null ? oldRich.Clone() : BuildSingleParagraphRichText(element);
                double fontSize = element.FontSize > 4 ? element.FontSize : 20;
                newRich.Paragraphs.Add(new BoardTextParagraph
                {
                    Alignment = BoardTextAlignment.Left,
                    Runs = new List<BoardTextRun>
                    {
                        new BoardTextRun
                        {
                            Text = appended,
                            FontFamily = string.IsNullOrWhiteSpace(element.FontFamily) ? "Microsoft YaHei UI" : element.FontFamily,
                            FontSize = fontSize,
                            Color = "#FF1D4ED8",
                            Bold = false
                        }
                    }
                });
            }

            double extraLines = Math.Max(1, Math.Ceiling(appended.Length / Math.Max(14.0, element.Width / Math.Max(10.0, element.FontSize * 0.72))));
            double extraHeight = extraLines * Math.Max(26, element.FontSize * 1.45) + 12;
            double maxHeight = Math.Max(oldHeight, (_document?.CanvasHeight ?? 540) - element.Top - 16);
            double newHeight = Math.Min(maxHeight, oldHeight + extraHeight);

            // Check document capacity before recording command
            element.Content = newContent;
            element.RichText = newRich?.Clone();
            element.Height = newHeight;
            string capacityError = DocumentCapacity.GetPageError(page);
            element.Content = oldContent;
            element.RichText = oldRich?.Clone();
            element.Height = oldHeight;
            if (capacityError != null)
            {
                CapacityRejected(capacityError);
                return false;
            }

            _history.Execute(new UndoableCommand("追加中英互译译文",
                () =>
                {
                    BoardElement target = page.Elements.FirstOrDefault(item => item.Id == elementId);
                    if (target == null) return;
                    target.Content = newContent;
                    target.RichText = newRich?.Clone();
                    target.Height = newHeight;
                },
                () =>
                {
                    BoardElement target = page.Elements.FirstOrDefault(item => item.Id == elementId);
                    if (target == null) return;
                    target.Content = oldContent;
                    target.RichText = oldRich?.Clone();
                    target.Height = oldHeight;
                }));

            _pagePreviewKeys.Remove(page.Id);
            RenderAll();
            QuickTranslateStatusText.Text = "已追加译文到文本下方（可 Ctrl+Z 撤销）";
            QuickTranslateAppendButton.IsEnabled = false;
            return true;
        }

        private static BoardRichText BuildSingleParagraphRichText(BoardElement element)
        {
            var paragraphs = new List<BoardTextParagraph>();
            string[] lines = (element.Content ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            foreach (string line in lines)
            {
                paragraphs.Add(new BoardTextParagraph
                {
                    Alignment = BoardTextAlignment.Left,
                    Runs = new List<BoardTextRun>
                    {
                        new BoardTextRun
                        {
                            Text = line,
                            FontFamily = string.IsNullOrWhiteSpace(element.FontFamily) ? "Microsoft YaHei UI" : element.FontFamily,
                            FontSize = element.FontSize > 4 ? element.FontSize : 20,
                            Color = string.IsNullOrWhiteSpace(element.TextColor) ? "#FF202733" : element.TextColor
                        }
                    }
                });
            }
            return new BoardRichText { Paragraphs = paragraphs };
        }

        private void CancelAllQuickSpeechPlayback()
        {
            CancellationTokenSource quickSpeak = _quickSpeakCts;
            _quickSpeakCts = null;
            CancellationTokenSource canvasSpeak = _canvasSpeakCts;
            _canvasSpeakCts = null;

            try { quickSpeak?.Cancel(); } catch { }
            try { canvasSpeak?.Cancel(); } catch { }
            try { _quickTranslatePlayback?.Stop(); } catch { }

            if (QuickTranslateSpeakButton != null)
                QuickTranslateSpeakButton.Content = "🔊 朗读";
            if (CanvasQuickSpeakButton != null)
            {
                BoardElement selected = FindElement(_selectedElementId);
                bool isImage = !CanTranslateElement(selected) && CanOcrImageElement(selected);
                bool isFlashcard = !isImage && CanTranslateElement(selected) && WordFlashcardHelper.IsFlashcard(selected);
                CanvasQuickSpeakButton.Content = isImage ? "🔊 识字朗读" : (isFlashcard ? "🔊 读单词" : "🔊 朗读");
            }
        }

        private async void QuickTranslateSpeak_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_quickTranslatedText)) return;

            if (_quickSpeakCts != null)
            {
                CancelAllQuickSpeechPlayback();
                return;
            }

            EnsureQuickSpeechServices();
            if (_quickTranslateSpeech == null || _quickTranslatePlayback == null) return;

            CancelAllQuickSpeechPlayback();
            var cts = new CancellationTokenSource();
            _quickSpeakCts = cts;
            QuickTranslateSpeakButton.Content = "⏹ 停止";

            try
            {
                SpeechSynthesisResult speech = await _quickTranslateSpeech.SynthesizeAsync(_quickTranslatedText, cts.Token);
                if (cts.IsCancellationRequested || speech?.Audio == null) return;
                await _quickTranslatePlayback.PlayAsync(speech.Audio, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_quickSpeakCts, cts))
                    QuickTranslateStatusText.Text = "语音朗读失败：" + ex.Message;
                ApplicationLog.Error("Quick translation speech playback failed.", ex);
            }
            finally
            {
                if (ReferenceEquals(_quickSpeakCts, cts))
                {
                    _quickSpeakCts = null;
                    if (QuickTranslateSpeakButton != null)
                        QuickTranslateSpeakButton.Content = "🔊 朗读";
                }
                cts.Dispose();
            }
        }

        private void EnsureQuickSpeechServices()
        {
            if (_quickTranslateSpeech != null && _quickTranslatePlayback != null) return;
            _quickTranslateSpeech = GetSharedSpeechSynthesisService(out _, out _, out _);
            _quickTranslatePlayback = new WindowsAudioPlaybackService();
        }

        private void CloseQuickTranslate_Click(object sender, RoutedEventArgs e)
        {
            DismissQuickTranslateCard();
        }

        private void DismissQuickTranslateCard()
        {
            CancellationTokenSource translateCts = _quickTranslateCts;
            _quickTranslateCts = null;
            try { translateCts?.Cancel(); } catch { }
            CancelAllQuickSpeechPlayback();
            _quickTranslatedText = null;
            _quickTranslateElementId = null;
            _quickTranslatePage = null;
            if (QuickTranslateCard != null)
                QuickTranslateCard.Visibility = Visibility.Collapsed;
        }

        // ==================== Shared Translation Services & Lifecycle ====================

        private string GetClassroomAiModelRoot()
        {
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localData, "ltpara", "Whiteboard", "Models", "ClassroomAi");
        }

        private TranslationApiSettingsStore GetTranslationApiSettingsStore()
        {
            if (_translationApiSettings != null) return _translationApiSettings;
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string settingsPath = Path.Combine(localData, "ltpara", "Whiteboard", "AIClassroom", "translation-api.json");
            _translationApiSettings = new TranslationApiSettingsStore(settingsPath);
            return _translationApiSettings;
        }

        private TutorProcessService GetSharedTutorService()
        {
            if (_sharedLocalTutor != null) return _sharedLocalTutor;
            string tutorDirectory = Path.Combine(GetClassroomAiModelRoot(), "Tutor");
            TranslationApiSettingsStore apiStore = GetTranslationApiSettingsStore();
            _sharedLocalTutor = new TutorProcessService(
                tutorDirectory,
                isDedicatedTranslatorEnabled: () => apiStore.UseDedicatedHunyuanTranslator,
                hasActiveUiConsumer: () => _tutorWindow != null || _translationWindow != null);
            return _sharedLocalTutor;
        }

        private bool IsOnlineTranslationEnabled()
        {
            OpenAiCompatibleTranslationOptions options = GetTranslationApiSettingsStore().Load();
            return options != null && options.IsConfigured;
        }

        private string DescribeTranslationBackend()
        {
            OpenAiCompatibleTranslationOptions apiOptions = GetTranslationApiSettingsStore().Load();
            if (apiOptions != null && apiOptions.IsConfigured) return "online";
            TutorProcessService tutorService = GetSharedTutorService();
            if (tutorService.IsTranslationAvailable)
                return tutorService.ShouldUseDedicatedTranslator ? "本地 HY-MT" : tutorService.TutorModelDisplayName;
            string translationDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "Translation");
            return HasMarianTranslationModels(translationDir) ? "离线 Marian" : string.Empty;
        }

        private bool SetOnlineModeEnabled(bool enableOnline, Window owner)
        {
            TranslationApiSettingsStore store = GetTranslationApiSettingsStore();
            OpenAiCompatibleTranslationOptions current = store.Load();
            bool hasCredentials = current != null &&
                                  !string.IsNullOrWhiteSpace(current.BaseUrl) &&
                                  !string.IsNullOrWhiteSpace(current.ApiKey) &&
                                  !string.IsNullOrWhiteSpace(current.Model);

            if (enableOnline && !hasCredentials)
            {
                OpenTranslationApiSettings(owner);
                return IsOnlineTranslationEnabled();
            }

            var updated = new OpenAiCompatibleTranslationOptions(
                enableOnline,
                current?.BaseUrl ?? OpenAiCompatibleTranslationOptions.DefaultBaseUrl,
                current?.ApiKey ?? string.Empty,
                current?.Model ?? OpenAiCompatibleTranslationOptions.DefaultModel,
                current?.Timeout ?? TimeSpan.FromSeconds(15));
            store.Save(updated);

            if (updated.IsConfigured && _sharedLocalTutor != null)
                _ = ReleaseIdleLocalWorkersAsync(_sharedLocalTutor);

            _translationWindow?.RefreshBackendStatus();
            _tutorWindow?.RefreshTranslationBackendStatus();
            return updated.IsConfigured;
        }

        private void OpenTranslationApiSettings(Window owner)
        {
            TranslationApiSettingsStore store = GetTranslationApiSettingsStore();
            TutorProcessService tutorService = GetSharedTutorService();
            var dialog = new TranslationApiSettingsDialog(
                store,
                hasDedicatedHunyuanModel: tutorService.IsDedicatedTranslatorAvailable,
                hasLocalTutorModel: tutorService.IsModelAvailable)
            {
                Owner = owner ?? this
            };
            if (dialog.ShowDialog() == true)
            {
                if (IsOnlineTranslationEnabled())
                    _ = ReleaseIdleLocalWorkersAsync(tutorService);
                else if (!store.UseDedicatedHunyuanTranslator && tutorService.IsModelAvailable)
                    _ = ReleaseUnusedHunyuanWorkerAsync(tutorService);

                _translationWindow?.RefreshBackendStatus();
                _tutorWindow?.RefreshTranslationBackendStatus();
            }
        }

        private static async Task ReleaseIdleLocalWorkersAsync(TutorProcessService tutorService)
        {
            try
            {
                await tutorService.ReleaseIdleWorkersAsync();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to release idle local LLM worker processes after switching to online mode.", exception);
            }
        }

        private static async Task ReleaseUnusedHunyuanWorkerAsync(TutorProcessService tutorService)
        {
            try
            {
                await tutorService.ReleaseDedicatedTranslatorAsync();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to release idle HY-MT1.5 translator worker process.", exception);
            }
        }

        private ITranslationService GetTranslationService()
        {
            if (_translationService != null) return _translationService;

            OpenAiCompatibleTranslationService onlineService = null;
            MarianTranslationService marianService = null;
            try
            {
                string translationModelDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "Translation");
                TranslationApiSettingsStore settingsStore = GetTranslationApiSettingsStore();
                onlineService = new OpenAiCompatibleTranslationService(() => settingsStore.Load());
                TutorProcessService sharedQwen = GetSharedTutorService();
                marianService = new MarianTranslationService(new MarianTranslationOptions(translationModelDirectory));

                ClassroomPhraseCatalog phraseCatalog = LoadPhraseCatalogSafely(
                    Path.Combine(translationModelDirectory, "classroom-phrases.json"));

                var fallback = new FallbackTranslationService(
                    new[]
                    {
                        new TranslationProviderStage(
                            "在线 API",
                            onlineService,
                            isEnabled: () => onlineService.IsAvailable,
                            owned: true),
                        new TranslationProviderStage(
                            "本地大模型",
                            sharedQwen,
                            isEnabled: () => sharedQwen.IsTranslationAvailable,
                            owned: false),
                        new TranslationProviderStage(
                            "离线 Marian",
                            marianService,
                            isEnabled: () => HasMarianTranslationModels(translationModelDirectory),
                            owned: true)
                    },
                    phraseCatalogProvider: () => phraseCatalog,
                    onFallback: (stageName, error) =>
                        ApplicationLog.Error($"Translation provider '{stageName}' failed; falling back to next provider.", error));

                _marianPreviewService = marianService;
                _translationService = fallback;
                return _translationService;
            }
            catch
            {
                try { onlineService?.Dispose(); } catch { }
                try { marianService?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
                throw;
            }
        }

        private static ClassroomPhraseCatalog LoadPhraseCatalogSafely(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return ClassroomPhraseCatalog.Empty;
            try
            {
                using (FileStream stream = File.OpenRead(path))
                    return ClassroomPhraseCatalog.Load(stream);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to load classroom phrase catalog.", exception);
                return ClassroomPhraseCatalog.Empty;
            }
        }

        private Task ResetTranslationTool()
        {
            return ResetTranslationToolAfterTutorCleanup(_tutorWindowCleanupTask);
        }

        private Task ResetTranslationToolAfterTutorCleanup(Task tutorWindowCleanup)
        {
            DismissQuickTranslateCard();
            CancelImageOcr();

            TranslationWindow window = _translationWindow;
            _translationWindow = null;
            if (window != null)
            {
                window.Close();
                _translationWindowCleanupTask = ChainCleanupTask(_translationWindowCleanupTask, window.ShutdownCleanupTask);
            }
            Task translationWindowCleanup = _translationWindowCleanupTask ?? Task.CompletedTask;
            Task windowCleanupBarrier = ChainCleanupTask(tutorWindowCleanup, translationWindowCleanup) ?? Task.CompletedTask;

            _marianPreviewService = null;
            ITranslationService service = _translationService;
            _translationService = null;
            Task translationCleanup = service == null
                ? Task.CompletedTask
                : DisposeTranslationServiceAfterWindowsAsync(windowCleanupBarrier, service);

            _quickTranslateSpeech = null;

            IAudioPlaybackService quickPlayback = _quickTranslatePlayback;
            _quickTranslatePlayback = null;
            try { quickPlayback?.Dispose(); }
            catch { }

            TutorProcessService tutor = _sharedLocalTutor;
            _sharedLocalTutor = null;
            try { _onnxSketchClassifier?.Dispose(); }
            catch { }
            _onnxSketchClassifier = null;
            if (_onnxMathFormulaRecognizer != null &&
                ReferenceEquals(FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer?.Target, _onnxMathFormulaRecognizer))
            {
                FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer = null;
            }
            try { _onnxMathFormulaRecognizer?.Dispose(); }
            catch { }
            _onnxMathFormulaRecognizer = null;
            Task sharedAudioCleanup = DisposeSharedAudioServicesAsync(windowCleanupBarrier);
            Task sharedTutorCleanup = tutor == null
                ? Task.CompletedTask
                : DisposeSharedTutorAfterTutorWindowAsync(windowCleanupBarrier, tutor);
            return Task.WhenAll(windowCleanupBarrier, translationCleanup, sharedAudioCleanup, sharedTutorCleanup);
        }

        private async Task DisposeTranslationServiceAfterWindowsAsync(Task windowCleanup, ITranslationService service)
        {
            if (windowCleanup != null)
            {
                try { await windowCleanup.ConfigureAwait(false); }
                catch (Exception exception)
                {
                    ApplicationLog.Error("Window cleanup failed before translation service release.", exception);
                }
            }

            await DisposeTranslationServiceAsync(service).ConfigureAwait(false);
        }

        private async Task DisposeSharedTutorAfterTutorWindowAsync(Task tutorWindowCleanup, TutorProcessService tutor)
        {
            if (tutorWindowCleanup != null)
            {
                try { await tutorWindowCleanup.ConfigureAwait(false); }
                catch (Exception exception)
                {
                    ApplicationLog.Error("Tutor window cleanup failed before shared tutor release.", exception);
                }
            }

            await DisposeSharedTutorAsync(tutor).ConfigureAwait(false);
        }

        private async Task DisposeTranslationServiceAsync(ITranslationService service)
        {
            try
            {
                await Task.Run(async () => await service.DisposeAsync().ConfigureAwait(false))
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to release the classroom translation session.", exception);
            }
        }

        private async Task DisposeSpeechSynthesisAsync(ILocalSpeechSynthesisService speech)
        {
            try
            {
                await Task.Run(async () => await speech.DisposeAsync().ConfigureAwait(false))
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to release quick translation speech synthesis.", exception);
            }
        }

        private async Task DisposeSharedTutorAsync(TutorProcessService tutor)
        {
            try
            {
                await Task.Run(async () => await tutor.DisposeAsync().ConfigureAwait(false))
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to release the shared local Qwen process.", exception);
            }
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            ShutdownTeachingBoardHost();
            Task cleanupTask = _teachingToolsCleanupTask;
            if (Application.Current is App app)
                app.RegisterShutdownCleanup(cleanupTask);
        }
    }
}

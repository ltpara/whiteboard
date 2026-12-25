using ClassroomAi.Wpf;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Safety;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Whiteboard.App
{
    public partial class TranslationWindow
    {
        private static readonly Brush VoiceIdleBg = CreateFrozenBrush(37, 99, 235);
        private static readonly Brush VoiceIdleBorder = CreateFrozenBrush(29, 78, 216);
        private static readonly Brush VoiceActiveBg = CreateFrozenBrush(225, 29, 72);
        private static readonly Brush VoiceActiveBorder = CreateFrozenBrush(190, 18, 60);

        private DispatcherTimer _voicePreviewTimer;
        private DispatcherTimer _voiceClockTimer;
        private DispatcherTimer _voiceLimitTimer;
        private IAudioCaptureService _voiceCapture;
        private CancellationTokenSource _voiceSessionCts;
        private CancellationTokenSource _voicePreviewAsrCts;
        private CancellationTokenSource _voicePreviewCts;
        private CancellationTokenSource _speakCts;
        private Task _activePreviewTask = Task.CompletedTask;
        private DateTime _voiceStartedUtc;
        private string _lastPreviewTranscript = string.Empty;
        private string _lastTranslatedPreviewTranscript = string.Empty;
        private bool _isVoiceRecording;
        private bool _isFinishingVoice;
        private bool _isSpeakingTranslation;

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void InitializeVoiceFeatures()
        {
            _voicePreviewTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(1200)
            };
            _voicePreviewTimer.Tick += VoicePreviewTimer_Tick;

            _voiceClockTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _voiceClockTimer.Tick += VoiceClockTimer_Tick;

            _voiceLimitTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(45)
            };
            _voiceLimitTimer.Tick += VoiceLimitTimer_Tick;

            bool canVoice = _services.CanUseVoiceInput;
            VoiceTranslateButton.IsEnabled = canVoice;
            if (!canVoice)
            {
                VoiceTranslateButton.ToolTip = "未检测到离线语音识别资源，可继续使用键盘实时翻译。";
            }
            else
            {
                VoiceTranslateButton.ToolTip = "点击开始说话实时中英互译（每 1.2 秒实时预览，再点停止定稿）";
            }

            if (!_services.CanSpeak)
            {
                AutoSpeakCheckBox.IsEnabled = false;
                AutoSpeakCheckBox.ToolTip = "当前环境无可用语音合成引擎";
                SpeakTranslationButton.ToolTip = "当前环境无可用语音合成引擎";
            }
        }

        private void VoiceTranslateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _isFinishingVoice) return;
            if (_isVoiceRecording)
                _ = StopVoiceTranslationAsync();
            else
                StartVoiceTranslation();
        }

        internal bool StartVoiceTranslation()
        {
            if (_closing || _isVoiceRecording || _isFinishingVoice || !_services.CanUseVoiceInput)
                return false;

            int? deviceNumber = _services.ResolveCaptureDeviceNumber != null
                ? _services.ResolveCaptureDeviceNumber()
                : 0;
            if (!deviceNumber.HasValue)
            {
                StatusText.Text = "未检测到可用麦克风设备";
                return false;
            }

            StopTranslationPlayback();
            _debounceTimer.Stop();
            InvalidateCurrentTranslation();

            IAudioCaptureService capture = null;
            try
            {
                capture = _services.CreateAudioCapture(deviceNumber.Value);
                capture.StartRecording();
            }
            catch (Exception ex)
            {
                capture?.Dispose();
                StatusText.Text = "无法启动麦克风：" + ex.Message;
                ApplicationLog.Error("Failed to start live translation voice capture.", ex);
                return false;
            }

            _voiceCapture = capture;
            _voiceSessionCts?.Dispose();
            _voiceSessionCts = new CancellationTokenSource();
            _isVoiceRecording = true;
            _lastPreviewTranscript = string.Empty;
            _lastTranslatedPreviewTranscript = string.Empty;
            _voiceStartedUtc = DateTime.UtcNow;
            _turnId = Guid.NewGuid();

            _suppressTextChanged = true;
            InputText.Text = string.Empty;
            _suppressTextChanged = false;
            TranslationText.Text = string.Empty;
            HideDictionaryCard();
            HideSourceGrammarHintCard();
            TranslationStatusText.Text = "实时语音监听中…";
            StatusText.Text = "正在聆听，请直接说中文或英文…";

            ApplyVoiceButtonVisual(isRecording: true);
            VoiceStatusText.Text = "● 正在聆听实时转写… 00:00";
            VoiceStatusPill.Visibility = Visibility.Visible;
            SwapDirectionButton.IsEnabled = false;
            TranslateButton.IsEnabled = false;

            _voicePreviewTimer.Start();
            _voiceClockTimer.Start();
            _voiceLimitTimer.Start();
            UpdateActionButtonsState();
            return true;
        }

        private void VoiceClockTimer_Tick(object sender, EventArgs e)
        {
            if (!_isVoiceRecording || _closing) return;
            TimeSpan elapsed = DateTime.UtcNow - _voiceStartedUtc;
            VoiceStatusText.Text = $"● 正在聆听实时转写… {elapsed:mm\\:ss}";
        }

        private void VoiceLimitTimer_Tick(object sender, EventArgs e)
        {
            if (!_isVoiceRecording || _closing) return;
            _ = StopVoiceTranslationAsync();
        }

        private void VoicePreviewTimer_Tick(object sender, EventArgs e)
        {
            if (!_isVoiceRecording || _closing || _voiceCapture == null || !_activePreviewTask.IsCompleted)
                return;
            _ = RunVoiceSnapshotPreviewAsync();
        }

        internal Task RunVoiceSnapshotPreviewAsync()
        {
            Task task = RunVoiceSnapshotPreviewCoreAsync();
            _activePreviewTask = task;
            TrackActiveTask(task);
            return task;
        }

        private async Task RunVoiceSnapshotPreviewCoreAsync()
        {
            IAudioCaptureService capture = _voiceCapture;
            CancellationTokenSource sessionCts = _voiceSessionCts;
            Guid turnId = _turnId;
            long asrRevision = _revision;
            if (capture == null || sessionCts == null || sessionCts.IsCancellationRequested || !_isVoiceRecording)
                return;

            CancellationTokenSource previewAsrCts = CancellationTokenSource.CreateLinkedTokenSource(sessionCts.Token);
            CancellationTokenSource previousPreviewAsrCts = _voicePreviewAsrCts;
            _voicePreviewAsrCts = previewAsrCts;
            previousPreviewAsrCts?.Cancel();

            CancellationTokenSource previewCts = null;
            try
            {
                AudioClip snapshot = await capture.GetSnapshotAsync(previewAsrCts.Token);
                if (snapshot == null || snapshot.Duration < TimeSpan.FromMilliseconds(350) ||
                    !_isVoiceRecording || previewAsrCts.IsCancellationRequested ||
                    !IsCurrentVoiceResult(sessionCts, turnId, asrRevision))
                    return;

                SpeechLanguage lang = MapDirectionToSpeechLanguage(_selectedDirection);
                var asrRequest = new SpeechRecognitionRequest(snapshot, lang, _sessionId, turnId, asrRevision);
                SpeechRecognitionResult asrResult = await _services.SpeechRecognition.TranscribeAsync(asrRequest, previewAsrCts.Token);
                if (!_isVoiceRecording || previewAsrCts.IsCancellationRequested ||
                    !IsCurrentVoiceResult(sessionCts, turnId, asrRevision)) return;

                string text = (asrResult?.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(text) ||
                    (string.Equals(text, _lastPreviewTranscript, StringComparison.Ordinal) &&
                     (!_services.EnableLivePreviewTranslation ||
                      string.Equals(text, _lastTranslatedPreviewTranscript, StringComparison.Ordinal))))
                    return;

                _lastPreviewTranscript = text;
                _suppressTextChanged = true;
                InputText.Text = text;
                InputText.CaretIndex = InputText.Text.Length;
                _suppressTextChanged = false;

                if (!_services.EnableLivePreviewTranslation || _services.PreviewTranslation == null)
                {
                    TranslationStatusText.Text = "正在听写，松手后自动高精度翻译…";
                    UpdateActionButtonsState();
                    return;
                }

                K12SafetyDecision safety = K12ContentGuard.CheckTranslationInput(text);
                if (!safety.IsAllowed)
                {
                    TranslationText.Text = safety.UserNotice;
                    TranslationStatusText.Text = "K12 课堂安全护栏";
                    UpdateActionButtonsState();
                    return;
                }

                // Timer ticks serialize previews and unchanged transcripts do not submit again.
                previewCts = CancellationTokenSource.CreateLinkedTokenSource(sessionCts.Token);
                CancellationTokenSource previousPreviewCts = _voicePreviewCts;
                _voicePreviewCts = previewCts;
                previousPreviewCts?.Cancel();

                long previewRev = ++_revision;
                var previewReq = new TranslationRequest(text, _selectedDirection, _sessionId, turnId, previewRev);
                TranslationResult previewResult = await _services.PreviewTranslation.TranslateAsync(previewReq, previewCts.Token);
                if (previewCts.IsCancellationRequested || !_isVoiceRecording ||
                    !IsCurrentVoiceResult(sessionCts, turnId, previewRev))
                    return;

                if (previewResult != null && !string.IsNullOrWhiteSpace(previewResult.TranslatedText))
                {
                    _lastAppliedDirection = previewResult.Direction;
                    TranslationText.Text = previewResult.TranslatedText;
                    _lastTranslatedPreviewTranscript = text;
                    string previewTag = TutorK12Helpers.FormatEngineDisplayTag(previewResult.ProviderName);
                    TranslationStatusText.Text = string.IsNullOrEmpty(previewTag)
                        ? "实时预览"
                        : "实时预览 · " + previewTag;
                    UpdateActionButtonsState();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Live translation voice preview tick failed.", ex);
            }
            finally
            {
                if (ReferenceEquals(_voicePreviewAsrCts, previewAsrCts))
                    _voicePreviewAsrCts = null;
                previewAsrCts.Dispose();

                if (previewCts != null)
                {
                    if (ReferenceEquals(_voicePreviewCts, previewCts))
                        _voicePreviewCts = null;
                    previewCts.Dispose();
                }
            }
        }

        internal Task StopVoiceTranslationAsync()
        {
            Task task = StopVoiceTranslationCoreAsync();
            TrackActiveTask(task);
            return task;
        }

        private async Task StopVoiceTranslationCoreAsync()
        {
            if (!_isVoiceRecording || _isFinishingVoice) return;
            _isFinishingVoice = true;
            _isVoiceRecording = false;
            _voicePreviewTimer.Stop();
            _voiceClockTimer.Stop();
            _voiceLimitTimer.Stop();

            _voicePreviewAsrCts?.Cancel();
            _voicePreviewCts?.Cancel();
            IAudioCaptureService capture = _voiceCapture;
            _voiceCapture = null;
            CancellationTokenSource sessionCts = _voiceSessionCts;
            CancellationToken sessionToken = sessionCts?.Token ?? CancellationToken.None;
            Guid turnId = _turnId;
            long finalRevision = ++_revision;

            ApplyVoiceButtonVisual(isRecording: false);
            VoiceTranslateButton.IsEnabled = false;
            VoiceStatusText.Text = "⏳ 正在识别并生成定稿译文…";
            StatusText.Text = "正在生成最终译文…";

            try
            {
                AudioClip finalClip = null;
                if (capture != null)
                {
                    try
                    {
                        finalClip = await capture.StopRecordingAsync(sessionToken);
                    }
                    finally
                    {
                        capture.Dispose();
                    }
                }

                if (!IsCurrentVoiceResult(sessionCts, turnId, finalRevision)) return;

                string finalText = _lastPreviewTranscript;
                if (finalClip != null && finalClip.Duration >= TimeSpan.FromMilliseconds(200))
                {
                    SpeechLanguage lang = MapDirectionToSpeechLanguage(_selectedDirection);
                    var finalAsrReq = new SpeechRecognitionRequest(finalClip, lang, _sessionId, turnId, finalRevision);
                    SpeechRecognitionResult asrResult = await _services.SpeechRecognition.TranscribeAsync(
                        finalAsrReq, sessionToken);
                    if (!string.IsNullOrWhiteSpace(asrResult?.Text))
                        finalText = asrResult.Text.Trim();
                }

                if (!IsCurrentVoiceResult(sessionCts, turnId, finalRevision)) return;
                VoiceStatusPill.Visibility = Visibility.Collapsed;

                if (string.IsNullOrWhiteSpace(finalText))
                {
                    StatusText.Text = "未识别到清晰语音，请靠近麦克风重试";
                    TranslationStatusText.Text = string.Empty;
                    return;
                }

                _suppressTextChanged = true;
                InputText.Text = finalText;
                InputText.CaretIndex = InputText.Text.Length;
                _suppressTextChanged = false;

                InvalidateCurrentTranslation();
                await TranslateCurrentAsync(triggerAutoSpeak: AutoSpeakCheckBox.IsChecked == true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (IsCurrentVoiceResult(sessionCts, turnId, finalRevision))
                {
                    StatusText.Text = "语音翻译失败，可重试";
                    TranslationStatusText.Text = ex.Message;
                }
                ApplicationLog.Error("Failed to finalize live voice translation.", ex);
            }
            finally
            {
                if (ReferenceEquals(_voiceSessionCts, sessionCts))
                {
                    _voiceSessionCts = null;
                    _isFinishingVoice = false;
                    if (!_closing)
                    {
                        VoiceStatusPill.Visibility = Visibility.Collapsed;
                        VoiceTranslateButton.IsEnabled = _services.CanUseVoiceInput;
                        SwapDirectionButton.IsEnabled = true;
                        TranslateButton.IsEnabled = true;
                        UpdateActionButtonsState();
                    }
                }
                sessionCts?.Dispose();
            }
        }

        private bool IsCurrentVoiceResult(CancellationTokenSource sessionCts, Guid turnId, long revision) =>
            !_closing && sessionCts != null && ReferenceEquals(_voiceSessionCts, sessionCts) &&
            !sessionCts.IsCancellationRequested && turnId == _turnId && revision == _revision;

        private void CancelVoiceIfActive()
        {
            if (!_isVoiceRecording && !_isFinishingVoice && _voiceCapture == null && _voiceSessionCts == null) return;
            bool wasFinishing = _isFinishingVoice;
            Task previewTask = _activePreviewTask;
            _isVoiceRecording = false;
            _isFinishingVoice = false;
            _activePreviewTask = Task.CompletedTask;
            _voicePreviewTimer?.Stop();
            _voiceClockTimer?.Stop();
            _voiceLimitTimer?.Stop();
            _voicePreviewAsrCts?.Cancel();
            _voicePreviewCts?.Cancel();
            CancellationTokenSource sessionCts = _voiceSessionCts;
            _voiceSessionCts = null;
            sessionCts?.Cancel();
            // Pending finalization or an in-flight preview may still inspect sessionCts until completion.
            if (!wasFinishing && sessionCts != null)
            {
                if (previewTask == null || previewTask.IsCompleted)
                    sessionCts.Dispose();
                else
                    _ = previewTask.ContinueWith(_ => { try { sessionCts.Dispose(); } catch { } }, TaskScheduler.Default);
            }

            IAudioCaptureService capture = _voiceCapture;
            _voiceCapture = null;
            if (capture != null)
            {
                try { capture.CancelRecording(); }
                catch { }
                try { capture.Dispose(); }
                catch { }
            }

            if (!_closing)
            {
                ApplyVoiceButtonVisual(isRecording: false);
                VoiceStatusPill.Visibility = Visibility.Collapsed;
                VoiceTranslateButton.IsEnabled = _services.CanUseVoiceInput;
                SwapDirectionButton.IsEnabled = true;
                TranslateButton.IsEnabled = true;
                StatusText.Text = "已取消语音录音";
                UpdateActionButtonsState();
            }
        }

        private void ApplyVoiceButtonVisual(bool isRecording)
        {
            if (VoiceTranslateButton == null) return;
            if (isRecording)
            {
                VoiceTranslateButton.Content = "⏹ 停止并定稿";
                VoiceTranslateButton.Background = VoiceActiveBg;
                VoiceTranslateButton.BorderBrush = VoiceActiveBorder;
            }
            else
            {
                VoiceTranslateButton.Content = "🎤 说话实时翻译";
                VoiceTranslateButton.Background = VoiceIdleBg;
                VoiceTranslateButton.BorderBrush = VoiceIdleBorder;
            }
        }

        private static SpeechLanguage MapDirectionToSpeechLanguage(TranslationDirection direction)
        {
            switch (direction)
            {
                case TranslationDirection.ChineseToEnglish:
                    return SpeechLanguage.Chinese;
                case TranslationDirection.EnglishToChinese:
                    return SpeechLanguage.English;
                default:
                    return SpeechLanguage.Auto;
            }
        }

        private void SpeakTranslationButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isSpeakingTranslation)
            {
                StopTranslationPlayback();
                return;
            }
            _ = SpeakCurrentTranslationAsync();
        }

        internal Task SpeakCurrentTranslationAsync()
        {
            string text = (TranslationText.Text ?? string.Empty).Trim();
            return SpeakSpecificTextAsync(text);
        }

        internal Task SpeakSpecificTextAsync(string text)
        {
            Task task = SpeakSpecificTextCoreAsync(text);
            TrackActiveTask(task);
            return task;
        }

        private async Task SpeakSpecificTextCoreAsync(string text)
        {
            if (_closing || !_services.CanSpeak) return;
            text = (text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(text)) return;

            StopTranslationPlayback();
            var cts = new CancellationTokenSource();
            _speakCts = cts;
            _isSpeakingTranslation = true;
            SpeakTranslationButton.Content = "⏹ 停止朗读";
            UpdateActionButtonsState();

            try
            {
                SpeechSynthesisResult speech = await _services.SpeechSynthesis.SynthesizeAsync(text, cts.Token);
                if (_closing || cts.IsCancellationRequested || speech?.Audio == null) return;
                await _services.AudioPlayback.PlayAsync(speech.Audio, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!_closing)
                    StatusText.Text = "朗读失败：" + ex.Message;
                ApplicationLog.Error("Translation speech playback failed.", ex);
            }
            finally
            {
                if (ReferenceEquals(_speakCts, cts))
                {
                    _isSpeakingTranslation = false;
                    _speakCts = null;
                    if (!_closing)
                    {
                        SpeakTranslationButton.Content = "🔊 朗读译文";
                        UpdateActionButtonsState();
                    }
                }
                cts.Dispose();
            }
        }

        private void StopTranslationPlayback()
        {
            _speakCts?.Cancel();
            try { _services.AudioPlayback?.Stop(); }
            catch { }
            _isSpeakingTranslation = false;
            if (!_closing && SpeakTranslationButton != null)
            {
                SpeakTranslationButton.Content = "🔊 朗读译文";
                UpdateActionButtonsState();
            }
        }

        private Task DisposeVoiceFeaturesAsync()
        {
            Task previewTask = _activePreviewTask;
            CancelVoiceIfActive();
            StopTranslationPlayback();

            if (_voicePreviewTimer != null)
            {
                _voicePreviewTimer.Stop();
                _voicePreviewTimer.Tick -= VoicePreviewTimer_Tick;
            }
            if (_voiceClockTimer != null)
            {
                _voiceClockTimer.Stop();
                _voiceClockTimer.Tick -= VoiceClockTimer_Tick;
            }
            if (_voiceLimitTimer != null)
            {
                _voiceLimitTimer.Stop();
                _voiceLimitTimer.Tick -= VoiceLimitTimer_Tick;
            }

            var pending = new System.Collections.Generic.List<Task>();
            if (previewTask != null && !previewTask.IsCompleted)
                pending.Add(previewTask);
            foreach (Task activeTask in _activeTasks)
            {
                if (activeTask != null && !activeTask.IsCompleted && !pending.Contains(activeTask))
                    pending.Add(activeTask);
            }
            _activeTasks.Clear();

            return CompleteShutdownCleanupAsync(pending.ToArray());
        }

        private async Task CompleteShutdownCleanupAsync(Task[] pendingTasks)
        {
            if (pendingTasks != null && pendingTasks.Length > 0)
            {
                try
                {
                    await Task.WhenAll(pendingTasks).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    ApplicationLog.Error("Pending TranslationWindow operations failed during shutdown.", ex);
                }
            }

            try
            {
                await _services.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Failed to dispose TranslationWindow voice services.", ex);
            }
        }
    }
}

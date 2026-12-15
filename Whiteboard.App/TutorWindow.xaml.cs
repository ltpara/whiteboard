using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.SystemSpeech;
using ClassroomAi.Windows;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Whiteboard.App
{
    public partial class TutorWindow : Window
    {
        private readonly TutorWindowServices _services;
        private readonly List<ConversationHistoryEntry> _history = new List<ConversationHistoryEntry>();
        private readonly List<MessageCard> _cards = new List<MessageCard>();
        private readonly List<Task> _backgroundTasks = new List<Task>();
        private readonly SemaphoreSlim _turnQueue = new SemaphoreSlim(1, 1);
        private readonly DispatcherTimer _previewTimer;
        private readonly DispatcherTimer _playbackTimer;
        private readonly DispatcherTimer _recordingLimitTimer;
        private CancellationTokenSource _sessionCancellation = new CancellationTokenSource();
        private CancellationTokenSource _previewCancellation;
        private IAudioCaptureService _audioCapture;
        private Task _previewTask = Task.CompletedTask;
        private Task _restartTask;
        private Guid _sessionId = Guid.NewGuid();
        private string _practiceReference;
        private ClassroomRole _recordingRole;
        private SpeechLanguage _recordingLanguage;
        private int _activeDeviceNumber = -1;
        private bool _closing;
        private bool _isCalibrating;
        private bool _hasChineseSpeechModel;
        private bool _hasEnglishSpeechModel;
        private bool _hasTutorModel;
        private bool _hasAlignmentModel;
        private bool _tutorReplyInProgress;
        private bool _holdPointerActive;
        private bool _ignoreNextRecordClick;
        private bool _suppressDeviceChanged;

        internal TutorWindow(TutorWindowServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            InitializeComponent();
            CheckOptionalModels();
            InitializeSelectors();
            RefreshMicrophones();
            SetConversationPlaceholder();
            UpdateAudioQualityStatus();

            _previewTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(2400)
            };
            _previewTimer.Tick += PreviewTimer_Tick;
            _recordingLimitTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(45)
            };
            _recordingLimitTimer.Tick += RecordingLimitTimer_Tick;
            _playbackTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(80)
            };
            _playbackTimer.Tick += PlaybackTimer_Tick;
        }

        private void InitializeSelectors()
        {
            RoleSelector.ItemsSource = new[]
            {
                new RoleOption("学生", ClassroomRole.Student),
                new RoleOption("教师", ClassroomRole.Teacher)
            };
            RoleSelector.DisplayMemberPath = nameof(RoleOption.Label);
            RoleSelector.SelectedValuePath = nameof(RoleOption.Role);
            RoleSelector.SelectedValue = ClassroomRole.Student;

            var availableLanguages = new List<LanguageOption>();
            if (_hasChineseSpeechModel && _hasEnglishSpeechModel)
                availableLanguages.Add(new LanguageOption("自动识别", SpeechLanguage.Auto));
            if (_hasChineseSpeechModel)
                availableLanguages.Add(new LanguageOption("中文", SpeechLanguage.Chinese));
            if (_hasEnglishSpeechModel)
                availableLanguages.Add(new LanguageOption("英语", SpeechLanguage.English));
            LanguageSelector.ItemsSource = availableLanguages;
            LanguageSelector.DisplayMemberPath = nameof(LanguageOption.Label);
            LanguageSelector.SelectedValuePath = nameof(LanguageOption.Language);
            LanguageSelector.SelectedValue = _hasEnglishSpeechModel
                ? SpeechLanguage.English
                : _hasChineseSpeechModel ? SpeechLanguage.Chinese : (SpeechLanguage?)null;

            PlacementSelector.ItemsSource = new[]
            {
                new PlacementOption("近讲 · 5–15 厘米", "近讲 · 5–15 厘米"),
                new PlacementOption("桌面 · 30–60 厘米", "桌面 · 30–60 厘米"),
                new PlacementOption("教室远距离", "教室远距离")
            };
            PlacementSelector.DisplayMemberPath = nameof(PlacementOption.Label);
            PlacementSelector.SelectedValuePath = nameof(PlacementOption.Value);
            PlacementSelector.SelectedIndex = 0;
        }

        private void RefreshMicrophones()
        {
            _suppressDeviceChanged = true;
            try
            {
                MicrophoneSelector.ItemsSource = WindowsAudioCaptureService.GetInputDevices();
                if (MicrophoneSelector.Items.Count > 0)
                    MicrophoneSelector.SelectedIndex = 0;
            }
            catch (Exception exception)
            {
                SessionStatusText.Text = "无法读取麦克风列表。";
                ApplicationLog.Error("Unable to enumerate classroom microphones.", exception);
            }
            finally
            {
                _suppressDeviceChanged = false;
            }
            UpdateFeatureReadiness();
        }

        private void CheckOptionalModels()
        {
            string asrDirectory = System.IO.Path.Combine(_services.ModelDirectory, "ASR");
            _hasChineseSpeechModel = HasVoskModel(System.IO.Path.Combine(asrDirectory, "zh"));
            _hasEnglishSpeechModel = HasVoskModel(System.IO.Path.Combine(asrDirectory, "en"));
            string tutorDirectory = System.IO.Path.Combine(_services.ModelDirectory, "Tutor");
            _hasTutorModel = System.IO.File.Exists(System.IO.Path.Combine(tutorDirectory,
                "qwen2.5-1.5b-instruct-q4_k_m.gguf"));
            string alignmentDirectory = System.IO.Path.Combine(_services.ModelDirectory, "Alignment");
            _hasAlignmentModel = System.IO.File.Exists(System.IO.Path.Combine(alignmentDirectory, "manifest.json")) &&
                System.IO.File.Exists(System.IO.Path.Combine(alignmentDirectory, "final.alimdl")) &&
                System.IO.File.Exists(System.IO.Path.Combine(alignmentDirectory, "tree")) &&
                System.IO.File.Exists(System.IO.Path.Combine(alignmentDirectory, "lda.mat")) &&
                System.IO.File.Exists(System.IO.Path.Combine(alignmentDirectory, "phones.txt")) &&
                System.IO.File.Exists(System.IO.Path.Combine(alignmentDirectory, "meta.json")) &&
                System.IO.File.Exists(System.IO.Path.Combine(alignmentDirectory, "lexicon.txt"));
        }

        private static bool HasVoskModel(string directory)
        {
            return System.IO.File.Exists(System.IO.Path.Combine(directory, "manifest.json")) &&
                System.IO.File.Exists(System.IO.Path.Combine(directory, "am", "final.mdl")) &&
                System.IO.File.Exists(System.IO.Path.Combine(directory, "conf", "model.conf"));
        }

        private void UpdateFeatureReadiness()
        {
            bool hasMicrophone = MicrophoneSelector.Items.Count > 0;
            RecordButton.IsEnabled = hasMicrophone && (_hasChineseSpeechModel || _hasEnglishSpeechModel);
            CalibrateButton.IsEnabled = hasMicrophone;
            var messages = new List<string>();
            if (!_hasChineseSpeechModel && !_hasEnglishSpeechModel)
                messages.Add("离线中英语音包未安装，录音识别不可用");
            else if (!_hasChineseSpeechModel)
                messages.Add("中文离线语音包未安装");
            else if (!_hasEnglishSpeechModel)
                messages.Add("英语离线语音包未安装");
            if (!_hasTutorModel)
                messages.Add("本地外教模型包未安装，文字转写仍可使用");
            if (!_hasAlignmentModel)
                messages.Add("跟读对齐模型未安装，词音时间提示不可用；本版本不提供发音准确率分数");
            if (!_services.HasEnglishSpeechVoice)
                messages.Add("没有可用的本地英语语音模型或系统英语语音，外教回复将保留字幕");
            messages.Add("发音准确率评测引擎尚未通过验证；跟读只提供识别稿和可选词音时间");
            if (!hasMicrophone)
                messages.Add("没有可用麦克风，可使用文字输入");
            if (messages.Count > 0)
                SessionStatusText.Text = string.Join("；", messages) + "。";
            else
                SessionStatusText.Text = "本地语音、外教和跟读对齐资源已就绪。";
        }

        private void RoleSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RoleSelector.SelectedItem is RoleOption role && !_closing)
                SessionStatusText.Text = role.Role == ClassroomRole.Student
                    ? "学生发言会收到外教回复和语法建议。"
                    : "教师发言会保留双语字幕。";
        }

        private void MicrophoneSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressDeviceChanged || _closing) return;
            if (_audioCapture != null && _audioCapture.IsRecording)
            {
                _suppressDeviceChanged = true;
                MicrophoneSelector.SelectedItem = MicrophoneSelector.Items
                    .OfType<AudioInputDevice>().FirstOrDefault(device => device.DeviceNumber == _activeDeviceNumber);
                _suppressDeviceChanged = false;
                SessionStatusText.Text = "录音结束后才能切换麦克风。";
                return;
            }
            UpdateAudioQualityStatus();
        }

        private void PlacementSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_closing) UpdateAudioQualityStatus();
        }

        private void ShowTranslations_Checked(object sender, RoutedEventArgs e)
        {
            if (_closing || _cards.Count == 0) return;
            StartOperation(async () =>
            {
                foreach (MessageCard card in _cards.ToArray())
                    await TranslateCardSafelyAsync(card, _sessionId, _sessionCancellation.Token);
            });
        }

        private void ShowTranslations_Unchecked(object sender, RoutedEventArgs e)
        {
            foreach (MessageCard card in _cards)
            {
                card.TranslationCancellation?.Cancel();
                card.TranslationPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void RecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (_ignoreNextRecordClick)
            {
                _ignoreNextRecordClick = false;
                return;
            }
            if (_isCalibrating || _closing) return;
            StartOperation(ToggleRecordingAsync);
        }

        private void RecordButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing || _isCalibrating || _services.AudioPlayback.IsPlaying ||
                HoldToTalkCheckBox.IsChecked != true) return;
            if (_audioCapture != null && _audioCapture.IsRecording) return;
            if (!Mouse.Capture(RecordButton)) return;
            _holdPointerActive = true;
            SuppressPromotedRecordClick();
            e.Handled = true;
            StartOperation(StartRecordingAsync);
        }

        private void RecordButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_holdPointerActive) return;
            _holdPointerActive = false;
            SuppressPromotedRecordClick();
            e.Handled = true;
            if (Mouse.Captured == RecordButton) Mouse.Capture(null);
            if (_audioCapture != null && _audioCapture.IsRecording)
                StartOperation(FinishRecordingAsync);
        }

        private void RecordButton_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_holdPointerActive) return;
            _holdPointerActive = false;
            SuppressPromotedRecordClick();
            StartOperation(CancelRecordingAfterCaptureLossAsync);
        }

        private void RecordButton_PreviewTouchDown(object sender, TouchEventArgs e)
        {
            if (_closing || _isCalibrating || HoldToTalkCheckBox.IsChecked != true ||
                _audioCapture != null && _audioCapture.IsRecording)
                return;
            if (!e.TouchDevice.Capture(RecordButton)) return;
            _holdPointerActive = true;
            SuppressPromotedRecordClick();
            e.Handled = true;
            StartOperation(StartRecordingAsync);
        }

        private void RecordButton_PreviewTouchUp(object sender, TouchEventArgs e)
        {
            if (!_holdPointerActive) return;
            _holdPointerActive = false;
            SuppressPromotedRecordClick();
            e.Handled = true;
            if (_audioCapture != null && _audioCapture.IsRecording)
                StartOperation(FinishRecordingAsync);
        }

        private void RecordButton_LostTouchCapture(object sender, TouchEventArgs e)
        {
            if (!_holdPointerActive) return;
            _holdPointerActive = false;
            SuppressPromotedRecordClick();
            StartOperation(CancelRecordingAfterCaptureLossAsync);
        }

        private void SuppressPromotedRecordClick()
        {
            _ignoreNextRecordClick = true;
            Dispatcher.BeginInvoke(new Action(() => _ignoreNextRecordClick = false), DispatcherPriority.ContextIdle);
        }

        private async Task CancelRecordingAfterCaptureLossAsync()
        {
            _previewTimer.Stop();
            _recordingLimitTimer.Stop();
            _previewCancellation?.Cancel();
            _audioCapture?.CancelRecording();
            await StopCaptureAndDiscardAsync();
            if (_closing) return;
            RestoreRecordControls();
            RecordButton.Content = "重试录音";
            AudioLevelBar.Width = 0;
            TranscriptPreviewText.Text = "录音中断，录音内容已丢弃，请重试。";
            SessionStatusText.Text = "录音中断，请再次开始。";
            TutorAvatar.SetState(TutorAvatarState.Idle);
        }

        private Task ToggleRecordingAsync()
        {
            if (_services.AudioPlayback.IsPlaying)
            {
                _services.AudioPlayback.Stop();
                _playbackTimer.Stop();
                TutorAvatar.SetState(TutorAvatarState.Idle);
                RecordButton.Content = "回声保护中…";
                RecordButton.IsEnabled = false;
                SessionStatusText.Text = "外教语音已停止，正在等待教室回声消退。";
                return Task.CompletedTask;
            }
            if (_tutorReplyInProgress)
            {
                SessionStatusText.Text = "外教语音处理完成前，录音暂不可用。";
                return Task.CompletedTask;
            }
            if (_audioCapture != null && (_audioCapture.IsRecording ||
                string.Equals(RecordButton.Content as string, "停止并识别", StringComparison.Ordinal)))
                return FinishRecordingAsync();
            return StartRecordingAsync();
        }

        private async Task StartRecordingAsync()
        {
            if (_closing || _isCalibrating) return;
            if (_tutorReplyInProgress)
            {
                SessionStatusText.Text = "外教语音处理完成前，录音暂不可用。";
                return;
            }
            if (SelectedLanguage == SpeechLanguage.Auto &&
                (!_hasChineseSpeechModel || !_hasEnglishSpeechModel) ||
                SelectedLanguage == SpeechLanguage.Chinese && !_hasChineseSpeechModel ||
                SelectedLanguage == SpeechLanguage.English && !_hasEnglishSpeechModel)
            {
                SessionStatusText.Text = "当前选择的语言识别模型未安装。";
                return;
            }
            if (_services.AudioPlayback.IsPlaying)
            {
                SessionStatusText.Text = "外教语音播放期间请先等待播放结束。";
                return;
            }
            if (!(MicrophoneSelector.SelectedItem is AudioInputDevice device))
            {
                SessionStatusText.Text = "没有可用麦克风，请连接设备后重试。";
                return;
            }

            try
            {
                EnsureCaptureDevice(device);
                _previewCancellation?.Dispose();
                _previewCancellation = CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token);
                _recordingRole = SelectedRole;
                _recordingLanguage = SelectedLanguage;
                _practiceReference = PracticeReferenceText.Visibility == Visibility.Visible
                    ? _practiceReference
                    : null;
                _audioCapture.StartRecording();
                SetCaptureControlsEnabled(false);
                _previewTimer.Start();
                _recordingLimitTimer.Stop();
                _recordingLimitTimer.Start();
                RecordButton.Content = "停止并识别";
                RecordButton.IsEnabled = true;
                CalibrateButton.IsEnabled = false;
                TranscriptPreviewText.Text = "正在录音，转写预览会间歇更新。";
                SessionStatusText.Text = _practiceReference == null ? "正在收音…" : "跟读目标句，然后停止录音。";
                TutorAvatar.SetState(TutorAvatarState.Listening);
                AudioQualityStatusText.Text = _practiceReference == null
                    ? "录音中，当前话语会用于转写和课堂反馈。"
                    : "跟读录音中，评测将检查录音质量和可用引擎状态。";
            }
            catch (Exception exception)
            {
                SessionStatusText.Text = "无法开始录音，请检查麦克风权限和连接。";
                AudioQualityStatusText.Text = exception.Message;
                ApplicationLog.Error("Unable to start classroom microphone capture.", exception);
                await StopCaptureAndDiscardAsync();
                RestoreRecordControls();
            }
        }

        private void EnsureCaptureDevice(AudioInputDevice device)
        {
            if (_audioCapture != null && _activeDeviceNumber == device.DeviceNumber) return;
            if (_audioCapture != null)
            {
                _audioCapture.LevelChanged -= AudioCapture_LevelChanged;
                _audioCapture.Dispose();
            }
            _audioCapture = _services.CreateAudioCapture(device.DeviceNumber);
            _audioCapture.LevelChanged += AudioCapture_LevelChanged;
            _activeDeviceNumber = device.DeviceNumber;
        }

        private void AudioCapture_LevelChanged(object sender, AudioLevelChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closing || !IsVisible) return;
                double width = Math.Max(0, AudioLevelBar.Parent is FrameworkElement parent ? parent.ActualWidth : 0);
                AudioLevelBar.Width = Math.Min(width, e.RootMeanSquare * width * 5.0);
                AudioLevelBar.Background = e.Peak > 0.985 ? Brushes.IndianRed : Brushes.SeaGreen;
            }), DispatcherPriority.Background);
        }

        private async Task FinishRecordingAsync()
        {
            _previewTimer.Stop();
            _recordingLimitTimer.Stop();
            _previewCancellation?.Cancel();
            RecordButton.Content = "处理中…";
            RecordButton.IsEnabled = false;
            CalibrateButton.IsEnabled = false;
            TutorAvatar.SetState(TutorAvatarState.Thinking);
            AudioClip audio;
            try
            {
                audio = await _audioCapture.StopRecordingAsync(CancellationToken.None);
                if (_previewTask != null)
                {
                    try { await _previewTask; }
                    catch (OperationCanceledException) { }
                    catch (ObjectDisposedException) { }
                }
            }
            catch (Exception exception)
            {
                if (!_closing)
                {
                    SessionStatusText.Text = "录音未能正常结束，请重试。";
                    AudioQualityStatusText.Text = exception.Message;
                    ApplicationLog.Error("Classroom microphone capture failed while stopping.", exception);
                }
                RestoreRecordControls();
                return;
            }

            if (_closing) return;
            try
            {
                AudioQualityProfile profile = null;
                try
                {
                    profile = FindCurrentProfile();
                }
                catch (Exception exception)
                {
                    AudioQualityStatusText.Text = "收音配置无法读取，本次跟读不生成发音分数。";
                    ApplicationLog.Error("Unable to load an audio profile for the current recording.", exception);
                }
                AudioQualityReport quality = AudioQualityAnalyzer.Analyze(audio, profile);
                UpdateQualityAfterRecording(quality);
                var request = new SpeechRecognitionRequest(audio, _recordingLanguage, _sessionId, Guid.NewGuid(), 1);
                SpeechRecognitionResult result = await _services.SpeechRecognition.TranscribeAsync(
                    request, _sessionCancellation.Token);
                if (_closing) return;
                if (string.IsNullOrWhiteSpace(result.Text))
                {
                    TranscriptPreviewText.Text = "没有识别到可用语音，请调整麦克风后重试。";
                    SessionStatusText.Text = "没有识别到语音。";
                    RestoreRecordControls();
                    return;
                }

                if (_practiceReference != null)
                    await ProcessPracticeAsync(result.Text, audio, quality, _practiceReference, request);
                else
                {
                    ClassroomRole role = _recordingRole;
                    SpeechLanguage detectedLanguage = _recordingLanguage;
                    Guid turnId = request.TurnId;
                    audio = null;
                    request = null;
                    MessageCard card = AddMessageCard(role, result.Text, editable: true, rawTranscript: result.Text);
                    card.TurnId = turnId;
                    await ProcessIncomingAsync(card, detectedLanguage, _sessionId);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                if (_closing) return;
                TranscriptPreviewText.Text = "语音识别不可用。";
                SessionStatusText.Text = "语音识别失败，可重新录音或输入文字。";
                AudioQualityStatusText.Text = exception.Message;
                ApplicationLog.Error("Classroom speech recognition failed.", exception);
            }
            finally
            {
                if (!_closing)
                {
                    _practiceReference = null;
                    PracticeReferenceText.Text = string.Empty;
                    PracticeReferenceText.Visibility = Visibility.Collapsed;
                    RestoreRecordControls();
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                }
            }
        }

        private void RestoreRecordControls()
        {
            SetCaptureControlsEnabled(true);
            RecordButton.IsEnabled = MicrophoneSelector.Items.Count > 0 &&
                (_hasChineseSpeechModel || _hasEnglishSpeechModel);
            RecordButton.Content = _practiceReference == null ? "开始说话" : "开始跟读";
            CalibrateButton.IsEnabled = MicrophoneSelector.Items.Count > 0 && !_isCalibrating;
            AudioLevelBar.Width = 0;
        }

        private void SetCaptureControlsEnabled(bool enabled)
        {
            RoleSelector.IsEnabled = enabled;
            LanguageSelector.IsEnabled = enabled;
            MicrophoneSelector.IsEnabled = enabled;
            PlacementSelector.IsEnabled = enabled;
            HoldToTalkCheckBox.IsEnabled = enabled;
        }

        private void PreviewTimer_Tick(object sender, EventArgs e)
        {
            if (_closing || _audioCapture == null || !_audioCapture.IsRecording ||
                _previewTask != null && !_previewTask.IsCompleted)
                return;
            Guid sessionId = _sessionId;
            _previewTask = UpdateTranscriptPreviewAsync(sessionId, _previewCancellation?.Token ?? CancellationToken.None);
            TrackBackgroundTask(_previewTask);
        }

        private void RecordingLimitTimer_Tick(object sender, EventArgs e)
        {
            _recordingLimitTimer.Stop();
            if (_audioCapture == null ||
                !string.Equals(RecordButton.Content as string, "停止并识别", StringComparison.Ordinal)) return;
            SessionStatusText.Text = "单次录音已达到 45 秒上限，正在处理。";
            StartOperation(FinishRecordingAsync);
        }

        private async Task UpdateTranscriptPreviewAsync(Guid sessionId, CancellationToken cancellationToken)
        {
            try
            {
                AudioClip snapshot = await _audioCapture.GetSnapshotAsync(cancellationToken);
                if (snapshot.Duration < TimeSpan.FromSeconds(1)) return;
                var request = new SpeechRecognitionRequest(snapshot, SelectedLanguage, sessionId,
                    Guid.NewGuid(), revision: 0);
                SpeechRecognitionResult result = await _services.SpeechRecognition.TranscribeAsync(request, cancellationToken);
                if (!IsCurrentSession(sessionId) || string.IsNullOrWhiteSpace(result.Text)) return;
                TranscriptPreviewText.Text = result.Text;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                if (!IsCurrentSession(sessionId)) return;
                _previewTimer.Stop();
                TranscriptPreviewText.Text = "实时预览暂不可用，停止录音后仍会尝试识别。";
                ApplicationLog.Error("Classroom speech preview failed.", exception);
            }
        }

        private async Task ProcessIncomingAsync(MessageCard card, SpeechLanguage language, Guid sessionId)
        {
            CancellationToken token = _sessionCancellation.Token;
            await _turnQueue.WaitAsync(token);
            card.IsProcessing = true;
            bool recordButtonWasEnabled = RecordButton.IsEnabled;
            RecordButton.IsEnabled = false;
            CalibrateButton.IsEnabled = false;
            try
            {
                string text = card.SourceTextBox.Text.Trim();
                if (text.Length == 0 || !IsCurrentSession(sessionId)) return;
                card.StatusText.Text = "正在处理…";

                if (ShowTranslationsCheckBox.IsChecked == true)
                    await TranslateCardSafelyAsync(card, sessionId, token, language);
                if (!IsCurrentSession(sessionId)) return;

                if (card.Role == ClassroomRole.Student)
                    await ReviewGrammarAsync(card, sessionId, token);
                if (!IsCurrentSession(sessionId)) return;

                if (card.Role == ClassroomRole.Student)
                {
                    IReadOnlyList<ConversationMessage> previousMessages = BuildConversationHistory();
                    _history.Add(new ConversationHistoryEntry(card.TurnId, ClassroomRole.Student, text, DateTimeOffset.UtcNow));
                    var request = new TutorRequest(text, _services.ClassroomTopic, previousMessages, sessionId, card.TurnId);
                    TutorReply reply;
                    try
                    {
                        reply = await _services.Conversation.ReplyAsync(request, token);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        card.StatusText.Text = "外教模型暂不可用，原文和译文仍已保留。";
                        SessionStatusText.Text = "无法生成外教回复，请检查本地模型包。";
                        AudioQualityStatusText.Text = exception.Message;
                        ApplicationLog.Error("The local English tutor could not generate a reply.", exception);
                        return;
                    }
                    if (!IsCurrentSession(sessionId)) return;
                    AddHistoryEntry(reply.TurnId, ClassroomRole.Tutor, reply.Text);
                    MessageCard tutorCard = AddMessageCard(ClassroomRole.Tutor, reply.Text, editable: false, rawTranscript: null);
                    tutorCard.TurnId = reply.TurnId;
                    tutorCard.StatusText.Text = $"本机外教 · {reply.Elapsed.TotalMilliseconds:F0} ms";
                    if (ShowTranslationsCheckBox.IsChecked == true)
                        await TranslateCardSafelyAsync(tutorCard, sessionId, token, SpeechLanguage.English);
                    if (!IsCurrentSession(sessionId)) return;
                    await SpeakReplyAsync(reply.Text, sessionId, token);
                }
                else
                {
                    AddHistoryEntry(card.TurnId, ClassroomRole.Teacher, text);
                    card.StatusText.Text = "教师发言已保留。";
                }

                if (IsCurrentSession(sessionId))
                    SessionStatusText.Text = card.Role == ClassroomRole.Student
                        ? "学生发言已处理，可以继续对话或进入跟读练习。"
                        : "教师发言已加入本次课堂对话。";
            }
            finally
            {
                card.IsProcessing = false;
                if (!_closing)
                {
                    RecordButton.IsEnabled = recordButtonWasEnabled;
                    CalibrateButton.IsEnabled = !_isCalibrating;
                }
                _turnQueue.Release();
            }
        }

        private async Task TranslateCardAsync(MessageCard card, Guid sessionId, CancellationToken token,
            SpeechLanguage? language = null)
        {
            string text = card.SourceTextBox.Text.Trim();
            if (text.Length == 0) return;
            long revision = ++card.Revision;
            TranslationDirection direction = GetTranslationDirection(card.Role, language);
            var request = new TranslationRequest(text, direction, sessionId, card.TurnId, revision);
            CancellationTokenSource previousCancellation = card.TranslationCancellation;
            previousCancellation?.Cancel();
            var translationCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            card.TranslationCancellation = translationCancellation;
            card.TranslationStatusText.Text = "正在翻译…";
            card.TranslationPanel.Visibility = Visibility.Visible;
            try
            {
                TranslationResult result = await _services.Translation.TranslateAsync(request, translationCancellation.Token);
                if (_closing || !IsCurrentSession(sessionId) || result.TurnId != card.TurnId || result.Revision != revision)
                    return;
                card.TranslationText.Text = result.TranslatedText;
                card.TranslationStatusText.Text = result.Status == TranslationStatus.PhraseMatched
                    ? "课堂审核短语"
                    : result.Status == TranslationStatus.DirectionRequired
                        ? "请选择明确方向"
                        : result.Status == TranslationStatus.Unchanged
                            ? "原样保留"
                            : $"离线翻译 · {result.Elapsed.TotalMilliseconds:F0} ms";
                card.TranslationPanel.Visibility = ShowTranslationsCheckBox.IsChecked == true
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            finally
            {
                if (ReferenceEquals(card.TranslationCancellation, translationCancellation))
                    card.TranslationCancellation = null;
                translationCancellation.Dispose();
            }
        }

        private TranslationDirection GetTranslationDirection(ClassroomRole role, SpeechLanguage? language)
        {
            if (role == ClassroomRole.Tutor) return TranslationDirection.EnglishToChinese;
            SpeechLanguage effectiveLanguage = language ?? SelectedLanguage;
            if (effectiveLanguage == SpeechLanguage.English) return TranslationDirection.EnglishToChinese;
            if (effectiveLanguage == SpeechLanguage.Chinese) return TranslationDirection.ChineseToEnglish;
            return TranslationDirection.Auto;
        }

        private async Task ReviewGrammarAsync(MessageCard card, Guid sessionId, CancellationToken token)
        {
            string source = card.SourceTextBox.Text.Trim();
            var request = new GrammarFeedbackRequest(source, BuildContextString(), sessionId, card.TurnId);
            GrammarFeedbackResult result;
            try
            {
                result = await _services.GrammarFeedback.ReviewAsync(request, token);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                card.StatusText.Text = "语法建议暂不可用，原始识别稿仍保留。";
                ApplicationLog.Error("Local grammar feedback failed.", exception);
                return;
            }
            if (_closing || !IsCurrentSession(sessionId)) return;
            IReadOnlyList<GrammarCorrection> valid = GrammarCorrectionValidator.KeepMatchingRanges(
                source, result.Corrections);
            card.FeedbackPanel.Children.Clear();
            if (valid.Count == 0)
            {
                card.StatusText.Text = "语法检查未发现可复核的修改建议。";
                return;
            }

            card.FeedbackPanel.Children.Add(new TextBlock
            {
                Text = "语法建议 · 请人工确认",
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(102, 69, 26)),
                Margin = new Thickness(0, 4, 0, 3)
            });
            foreach (GrammarCorrection correction in valid)
            {
                card.FeedbackPanel.Children.Add(new TextBlock
                {
                    Text = $"{correction.OriginalFragment} → {correction.SuggestedFragment}  ·  {correction.Explanation}",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.FromRgb(102, 69, 26)),
                    Margin = new Thickness(0, 2, 0, 2)
                });
            }
            card.StatusText.Text = "语法建议基于识别稿生成，可订正后重新处理。";
        }

        private async Task SpeakReplyAsync(string text, Guid sessionId, CancellationToken token)
        {
            _tutorReplyInProgress = true;
            SetCaptureControlsEnabled(false);
            RecordButton.Content = "外教正在准备语音…";
            RecordButton.IsEnabled = false;
            try
            {
                SpeechSynthesisResult speech = await _services.SpeechSynthesis.SynthesizeAsync(text, token);
                if (_closing || !IsCurrentSession(sessionId)) return;
                TutorAvatar.SetState(TutorAvatarState.Speaking);
                RecordButton.Content = "停止外教语音";
                RecordButton.IsEnabled = true;
                SessionStatusText.Text = "外教正在播放，播放结束后会等待回声消退。";
                _playbackTimer.Start();
                using (token.Register(_services.AudioPlayback.Stop))
                    await _services.AudioPlayback.PlayAsync(speech.Audio, token);
                if (_closing || !IsCurrentSession(sessionId)) return;
                await Task.Delay(TimeSpan.FromMilliseconds(700), token);
                SessionStatusText.Text = "外教语音已播放，按住说话或点击开始继续对话。";
            }
            catch (OperationCanceledException)
            {
            }
            catch (SpeechSynthesisUnavailableException exception)
            {
                if (_closing) return;
                SessionStatusText.Text = "外教回复已有字幕，本机没有可用的英语语音。";
                AudioQualityStatusText.Text = exception.Message;
            }
            catch (Exception exception)
            {
                if (_closing) return;
                SessionStatusText.Text = "外教回复已有字幕，本地语音播放暂不可用。";
                AudioQualityStatusText.Text = exception.Message;
                ApplicationLog.Error("Local English tutor speech output failed.", exception);
            }
            finally
            {
                _playbackTimer.Stop();
                _tutorReplyInProgress = false;
                if (!_closing)
                {
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                    RestoreRecordControls();
                }
            }
        }

        private void PlaybackTimer_Tick(object sender, EventArgs e)
        {
            if (!_services.AudioPlayback.IsPlaying)
            {
                TutorAvatar.SetSpeakingLevel(0);
                return;
            }
            TimeSpan duration = _services.AudioPlayback.PlaybackDuration;
            TimeSpan position = _services.AudioPlayback.PlaybackPosition;
            double progress = duration <= TimeSpan.Zero ? 0 : position.TotalSeconds / duration.TotalSeconds;
            double pulse = 0.18 + 0.72 * Math.Abs(Math.Sin(position.TotalSeconds * 12.0));
            double envelope = progress < 0.04 || progress > 0.96 ? 0.18 : pulse;
            TutorAvatar.SetSpeakingLevel(envelope);
        }

        private async Task ProcessPracticeAsync(string recognizedText, AudioClip audio,
            AudioQualityReport quality, string referenceText, SpeechRecognitionRequest speechRequest)
        {
            Guid sessionId = _sessionId;
            MessageCard card = AddMessageCard(ClassroomRole.Student, recognizedText, editable: false, rawTranscript: null);
            card.TurnId = speechRequest.TurnId;
            card.StatusText.Text = "跟读识别稿 · 仅作文本对照";
            card.FeedbackPanel.Children.Add(new TextBlock
            {
                Text = "目标句：" + referenceText,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(36, 88, 166)),
                Margin = new Thickness(0, 3, 0, 2)
            });
            card.FeedbackPanel.Children.Add(new TextBlock
            {
                Text = "语音识别稿与目标句的对照不等于发音评分。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                Margin = new Thickness(0, 2, 0, 3)
            });

            if (_services.PronunciationAssessment != null)
            {
                var request = new PronunciationAssessmentRequest(referenceText, audio, quality,
                    sessionId, speechRequest.TurnId);
                PronunciationAssessmentResult assessment = await _services.PronunciationAssessment.AssessAsync(
                    request, _sessionCancellation.Token);
                if (_closing || !IsCurrentSession(sessionId)) return;
                card.FeedbackPanel.Children.Add(new TextBlock
                {
                    Text = assessment.StatusMessage,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                    Margin = new Thickness(0, 2, 0, 3)
                });
                foreach (PronunciationFeedback feedback in assessment.Feedback)
                {
                    string label = feedback.Category == PronunciationFeedbackCategory.Acceptable
                        ? "可接受"
                        : feedback.Category == PronunciationFeedbackCategory.NeedsPractice
                            ? "需练习"
                            : "无法判定";
                    card.FeedbackPanel.Children.Add(new TextBlock
                    {
                        Text = $"{label}：{feedback.ReferenceFragment} · {feedback.Explanation}",
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                        Margin = new Thickness(0, 2, 0, 2)
                    });
                }
            }

            if (quality.Status != AudioQualityStatus.Usable)
            {
                card.FeedbackPanel.Children.Add(new TextBlock
                {
                    Text = "本次录音未通过已校准的收音质量门槛，因此没有发音分数。",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brushes.DarkRed,
                    Margin = new Thickness(0, 3, 0, 2)
                });
                return;
            }

            if (_services.ForcedAlignment == null) return;
            ForcedAlignmentResult alignment = await _services.ForcedAlignment.AlignAsync(
                new ForcedAlignmentRequest(referenceText, audio, sessionId, speechRequest.TurnId),
                _sessionCancellation.Token);
            if (_closing || !IsCurrentSession(sessionId)) return;
            if (alignment.Status != ForcedAlignmentStatus.Completed)
            {
                card.FeedbackPanel.Children.Add(new TextBlock
                {
                    Text = "词音对齐未完成：" + alignment.Message,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                    Margin = new Thickness(0, 2, 0, 3)
                });
                return;
            }

            card.FeedbackPanel.Children.Add(new TextBlock
            {
                Text = "词音时间对齐 · 不代表发音准确率",
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(36, 88, 166)),
                Margin = new Thickness(0, 4, 0, 3)
            });
            foreach (AlignedSpeechUnit word in alignment.Words)
            {
                card.FeedbackPanel.Children.Add(new TextBlock
                {
                    Text = $"{word.Text}  {word.Start.TotalSeconds:F2}–{word.End.TotalSeconds:F2}s",
                    Foreground = new SolidColorBrush(Color.FromRgb(52, 64, 84)),
                    Margin = new Thickness(0, 1, 0, 1)
                });
            }
        }

        private void SendTextButton_Click(object sender, RoutedEventArgs e)
        {
            SendManualText();
        }

        private void ManualInputText_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
            {
                SendManualText();
                e.Handled = true;
            }
        }

        private void SendManualText()
        {
            if (_closing || string.IsNullOrWhiteSpace(ManualInputText.Text)) return;
            if (_isCalibrating)
            {
                SessionStatusText.Text = "收音校准期间请等待完成后再发送文字。";
                return;
            }
            if (_audioCapture != null && _audioCapture.IsRecording)
            {
                SessionStatusText.Text = "请先停止录音，再发送文字。";
                return;
            }
            string text = ManualInputText.Text.Trim();
            ManualInputText.Clear();
            MessageCard card = AddMessageCard(SelectedRole, text, editable: true, rawTranscript: null);
            StartOperation(() => ProcessIncomingAsync(card, SpeechLanguage.Auto, _sessionId));
        }

        private void ApplyCorrection_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing || card.IsProcessing) return;
            if (string.IsNullOrWhiteSpace(card.SourceTextBox.Text)) return;
            RemoveHistoryFromTurn(card.TurnId, card);
            card.TurnId = Guid.NewGuid();
            card.TranslationCancellation?.Cancel();
            card.FeedbackPanel.Children.Clear();
            card.TranslationText.Text = string.Empty;
            card.StatusText.Text = "已采用修订文本，正在重新处理…";
            StartOperation(() => ProcessIncomingAsync(card, card.Language, _sessionId));
        }

        private void FollowAlong_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing) return;
            if (_isCalibrating || _audioCapture != null && _audioCapture.IsRecording)
            {
                SessionStatusText.Text = "当前录音结束后才能开始新的跟读练习。";
                return;
            }
            string reference = card.SourceTextBox.Text.Trim();
            if (reference.Length == 0) return;
            _practiceReference = reference;
            PracticeReferenceText.Text = "跟读目标句  ·  " + reference;
            PracticeReferenceText.Visibility = Visibility.Visible;
            LanguageSelector.SelectedValue = SpeechLanguage.English;
            RoleSelector.SelectedValue = ClassroomRole.Student;
            TranscriptPreviewText.Text = "完成收音校准后，跟读练习可检查录音条件并展示词音对齐。";
            SessionStatusText.Text = "请按住说话，或点击开始跟读。";
            RecordButton.Content = "开始跟读";
            RecordButton.Focus();
        }

        private void CalibrateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _isCalibrating) return;
            StartOperation(CalibrateMicrophoneAsync);
        }

        private async Task CalibrateMicrophoneAsync()
        {
            if (!(MicrophoneSelector.SelectedItem is AudioInputDevice device))
            {
                SessionStatusText.Text = "请先选择麦克风。";
                return;
            }
            if (PlacementSelector.SelectedValue == null) return;
            var answer = MessageBox.Show(this,
                "请将麦克风放在准备使用的位置，保持教室环境原样。点击“确定”后会录制 2 秒环境底噪。",
                "校准环境噪声", MessageBoxButton.OKCancel, MessageBoxImage.Information);
            if (answer != MessageBoxResult.OK) return;

            _isCalibrating = true;
            CalibrateButton.IsEnabled = false;
            RecordButton.IsEnabled = false;
            SetCaptureControlsEnabled(false);
            try
            {
                EnsureCaptureDevice(device);
                SessionStatusText.Text = "正在记录环境底噪…";
                TutorAvatar.SetState(TutorAvatarState.Listening);
                AudioClip ambience = await CaptureCalibrationSampleAsync(TimeSpan.FromSeconds(2));
                if (_closing || ambience == null) return;

                answer = MessageBox.Show(this,
                    "现在请用课堂中正常的音量清楚读出：\n\nThe quick brown fox jumps over the lazy dog.\n\n点击“确定”后开始录制 5 秒。",
                    "校准说话音量", MessageBoxButton.OKCancel, MessageBoxImage.Information);
                if (answer != MessageBoxResult.OK) return;

                SessionStatusText.Text = "请以准备使用的音量读出校准句…";
                AudioClip spokenPhrase = await CaptureCalibrationSampleAsync(TimeSpan.FromSeconds(5));
                if (_closing || spokenPhrase == null) return;

                var profile = AudioQualityCalibration.CreateProfile(CreateDeviceId(device), device.Name,
                    (string)PlacementSelector.SelectedValue, ambience, spokenPhrase);
                _services.AudioProfiles.SaveProfile(profile);
                UpdateAudioQualityStatus();
                SessionStatusText.Text = "收音校准已保存。环境、设备或摆放距离改变后请重新校准。";
            }
            catch (Exception exception)
            {
                if (!_closing)
                {
                    SessionStatusText.Text = "收音校准未完成，请检查设备和摆放位置后重试。";
                    AudioQualityStatusText.Text = exception.Message;
                    ApplicationLog.Error("Classroom microphone calibration failed.", exception);
                }
            }
            finally
            {
                _isCalibrating = false;
                if (!_closing)
                {
                    RestoreRecordControls();
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                }
            }
        }

        private async Task<AudioClip> CaptureCalibrationSampleAsync(TimeSpan duration)
        {
            _audioCapture.StartRecording();
            try
            {
                await Task.Delay(duration, _sessionCancellation.Token);
                return await _audioCapture.StopRecordingAsync(CancellationToken.None);
            }
            catch
            {
                _audioCapture.CancelRecording();
                await StopCaptureAndDiscardAsync();
                throw;
            }
        }

        private AudioQualityProfile FindCurrentProfile()
        {
            if (!(MicrophoneSelector.SelectedItem is AudioInputDevice device) || PlacementSelector.SelectedValue == null)
                return null;
            string deviceId = CreateDeviceId(device);
            return _services.AudioProfiles.LoadProfiles().FirstOrDefault(profile =>
                string.Equals(profile.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.Placement, (string)PlacementSelector.SelectedValue, StringComparison.OrdinalIgnoreCase));
        }

        private void UpdateAudioQualityStatus()
        {
            if (_closing) return;
            try
            {
                AudioQualityProfile profile = FindCurrentProfile();
                AudioQualityStatusText.Text = profile == null
                    ? "该麦克风和摆放方式尚未校准。语音可转写，发音评测不会给出分数。"
                    : $"收音配置已校准 · {profile.DeviceName} · {profile.Placement} · {profile.CalibratedAt.LocalDateTime:g}";
            }
            catch (Exception exception)
            {
                AudioQualityStatusText.Text = "收音配置无法读取，发音评测不可用。";
                ApplicationLog.Error("Unable to load a microphone quality profile.", exception);
            }
        }

        private void UpdateQualityAfterRecording(AudioQualityReport quality)
        {
            if (quality.Status == AudioQualityStatus.Usable)
            {
                AudioQualityStatusText.Text = $"录音质量通过当前校准门槛 · 电平 {quality.OverallRms:P1} · 削波 {quality.ClippedSampleRatio:P2}";
                return;
            }
            if (quality.Status == AudioQualityStatus.Uncalibrated)
            {
                AudioQualityStatusText.Text = "当前录音可用于转写。麦克风摆放方式尚未校准，跟读发音评测不可用。";
                return;
            }
            AudioQualityStatusText.Text = "录音质量检查未通过：" + DescribeQualityIssues(quality.Issues);
        }

        private static string DescribeQualityIssues(IReadOnlyList<AudioQualityIssue> issues)
        {
            return string.Join("、", issues.Select(issue => issue switch
            {
                AudioQualityIssue.EmptyRecording => "录音为空",
                AudioQualityIssue.TooShort => "录音过短",
                AudioQualityIssue.NoSpeechDetected => "没有检测到足够语音",
                AudioQualityIssue.LowInputLevel => "输入音量过低",
                AudioQualityIssue.Clipping => "录音削波",
                AudioQualityIssue.ExcessNoise => "噪声超出校准范围",
                AudioQualityIssue.OverlappingSpeakers => "检测到多人重叠",
                AudioQualityIssue.UnsupportedAudioFormat => "音频格式不支持",
                AudioQualityIssue.ProfileNotCalibrated => "未校准",
                _ => "音频质量不可用"
            }));
        }

        private async Task StopCaptureAndDiscardAsync()
        {
            if (_audioCapture == null) return;
            try
            {
                if (_audioCapture.IsRecording) _audioCapture.CancelRecording();
                await _audioCapture.StopRecordingAsync(CancellationToken.None);
            }
            catch (InvalidOperationException) { }
            catch (Exception exception)
            {
                ApplicationLog.Error("Unable to finish discarded microphone audio.", exception);
            }
        }

        private void NewSession_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            Task task = RunGuardedAsync(RestartSessionAsync);
            _restartTask = task;
            TrackBackgroundTask(task);
        }

        private async Task RestartSessionAsync()
        {
            CancellationTokenSource previousCancellation = _sessionCancellation;
            previousCancellation.Cancel();
            _previewTimer.Stop();
            _previewCancellation?.Cancel();
            _services.AudioPlayback.Stop();
            if (_audioCapture != null)
            {
                _audioCapture.CancelRecording();
                await StopCaptureAndDiscardAsync();
            }
            Task[] pending = _backgroundTasks.Where(task => !task.IsCompleted &&
                !ReferenceEquals(task, _restartTask)).ToArray();
            if (pending.Length > 0)
            {
                try { await Task.WhenAll(pending); }
                catch (OperationCanceledException) { }
                catch (Exception exception) { ApplicationLog.Error("A classroom AI operation stopped during session reset.", exception); }
            }
            if (_closing) return;

            _sessionCancellation = new CancellationTokenSource();
            previousCancellation.Dispose();
            _previewCancellation?.Dispose();
            _previewCancellation = null;
            _sessionId = Guid.NewGuid();
            _previewTask = Task.CompletedTask;
            _history.Clear();
            _cards.Clear();
            ConversationPanel.Children.Clear();
            _practiceReference = null;
            PracticeReferenceText.Text = string.Empty;
            PracticeReferenceText.Visibility = Visibility.Collapsed;
            TranscriptPreviewText.Text = "实时转写预览会显示在这里。";
            SetConversationPlaceholder();
            RestoreRecordControls();
            TutorAvatar.SetState(TutorAvatarState.Idle);
            SessionStatusText.Text = "新课堂对话已开始。";
            UpdateAudioQualityStatus();
        }

        private void StartOperation(Func<Task> operation)
        {
            if (_closing) return;
            Task task = RunGuardedAsync(operation);
            TrackBackgroundTask(task);
        }

        private async Task RunGuardedAsync(Func<Task> operation)
        {
            try
            {
                await operation();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                if (_closing) return;
                SessionStatusText.Text = "AI 教室操作失败，可重试。";
                AudioQualityStatusText.Text = exception.Message;
                ApplicationLog.Error("A classroom AI operation failed.", exception);
            }
        }

        private void TrackBackgroundTask(Task task)
        {
            _backgroundTasks.RemoveAll(existing => existing.IsCompleted);
            _backgroundTasks.Add(task);
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            _closing = true;
            _sessionCancellation.Cancel();
            _previewCancellation?.Cancel();
            _services.AudioPlayback.Stop();
            base.OnClosing(e);
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            _ = CleanupAsync();
        }

        private async Task CleanupAsync()
        {
            _previewTimer.Stop();
            _playbackTimer.Stop();
            _recordingLimitTimer.Stop();
            _sessionCancellation.Cancel();
            _previewCancellation?.Cancel();
            foreach (MessageCard card in _cards)
                card.TranslationCancellation?.Cancel();
            _services.AudioPlayback.Stop();
            if (_audioCapture != null)
            {
                _audioCapture.CancelRecording();
                await StopCaptureAndDiscardAsync();
                _audioCapture.LevelChanged -= AudioCapture_LevelChanged;
                _audioCapture.Dispose();
                _audioCapture = null;
            }

            Task[] pending = _backgroundTasks.Where(task => !task.IsCompleted).ToArray();
            if (pending.Length > 0)
            {
                try { await Task.WhenAll(pending); }
                catch (OperationCanceledException) { }
                catch (Exception exception) { ApplicationLog.Error("A classroom AI task failed during shutdown.", exception); }
            }
            try
            {
                await _services.DisposeAsync();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Unable to release the classroom AI session.", exception);
            }
            _previewCancellation?.Dispose();
            _sessionCancellation.Dispose();
        }

        private MessageCard AddMessageCard(ClassroomRole role, string text, bool editable, string rawTranscript)
        {
            if (ConversationPanel.Children.Count == 1 && ConversationPanel.Children[0] is TextBlock placeholder &&
                placeholder.Text.StartsWith("本次对话只保存在当前窗口内", StringComparison.Ordinal))
                ConversationPanel.Children.RemoveAt(0);
            var card = new MessageCard(role, Guid.NewGuid(), SelectedLanguage);
            var border = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(220, 226, 235)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 9)
            };
            var content = new StackPanel();
            var header = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var roleText = new TextBlock
            {
                Text = RoleLabel(role),
                FontWeight = FontWeights.SemiBold,
                Foreground = RoleBrush(role)
            };
            Grid.SetColumn(roleText, 0);
            header.Children.Add(roleText);
            card.StatusText = new TextBlock
            {
                Text = "",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                HorizontalAlignment = HorizontalAlignment.Right,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(card.StatusText, 1);
            header.Children.Add(card.StatusText);
            content.Children.Add(header);

            if (!string.IsNullOrWhiteSpace(rawTranscript))
            {
                card.RawTranscriptText = new TextBlock
                {
                    Text = "识别稿：" + rawTranscript,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 5)
                };
                content.Children.Add(card.RawTranscriptText);
            }

            card.SourceTextBox = new TextBox
            {
                Text = text ?? string.Empty,
                IsReadOnly = !editable,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 28,
                MaxHeight = 110,
                FontSize = role == ClassroomRole.Tutor ? 17 : 16,
                Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 51)),
                Background = editable ? Brushes.White : Brushes.Transparent,
                BorderBrush = editable ? new SolidColorBrush(Color.FromRgb(216, 223, 234)) : Brushes.Transparent,
                BorderThickness = editable ? new Thickness(1) : new Thickness(0),
                Padding = editable ? new Thickness(7, 4, 7, 4) : new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            content.Children.Add(card.SourceTextBox);

            card.TranslationPanel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            card.TranslationStatusText = new TextBlock
            {
                Text = "",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                Margin = new Thickness(0, 0, 0, 2)
            };
            card.TranslationText = new TextBlock
            {
                Text = "",
                FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromRgb(36, 88, 166)),
                TextWrapping = TextWrapping.Wrap
            };
            card.TranslationPanel.Children.Add(card.TranslationStatusText);
            card.TranslationPanel.Children.Add(card.TranslationText);
            card.TranslationPanel.Visibility = Visibility.Collapsed;
            content.Children.Add(card.TranslationPanel);

            card.FeedbackPanel = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
            content.Children.Add(card.FeedbackPanel);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
            if (editable)
            {
                var applyButton = new Button
                {
                    Content = "采用修订并重新处理",
                    Style = (Style)FindResource("ActionButton"),
                    Height = 32,
                    Padding = new Thickness(11, 0, 11, 0),
                    Tag = card,
                    Margin = new Thickness(0, 0, 7, 0)
                };
                applyButton.Click += ApplyCorrection_Click;
                actions.Children.Add(applyButton);
            }
            if (role == ClassroomRole.Tutor)
            {
                var practiceButton = new Button
                {
                    Content = "跟读练习",
                    Style = (Style)FindResource("ActionButton"),
                    Height = 32,
                    Padding = new Thickness(11, 0, 11, 0),
                    Tag = card
                };
                practiceButton.Click += FollowAlong_Click;
                actions.Children.Add(practiceButton);
            }
            content.Children.Add(actions);

            border.Child = content;
            card.Container = border;
            ConversationPanel.Children.Add(border);
            _cards.Add(card);
            ConversationScrollViewer.ScrollToEnd();
            return card;
        }

        private async Task TranslateCardSafelyAsync(MessageCard card, Guid sessionId,
            CancellationToken token, SpeechLanguage? language = null)
        {
            try { await TranslateCardAsync(card, sessionId, token, language); }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                card.TranslationStatusText.Text = "翻译失败，可重试：" + exception.Message;
                card.TranslationPanel.Visibility = ShowTranslationsCheckBox.IsChecked == true
                    ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private IReadOnlyList<ConversationMessage> BuildConversationHistory()
        {
            return _history.Select(entry => new ConversationMessage(entry.Role, entry.Text, entry.Timestamp)).ToArray();
        }

        private string BuildContextString()
        {
            return string.Join("\n", _history.Skip(Math.Max(0, _history.Count - 6))
                .Select(entry => RoleLabel(entry.Role) + ": " + entry.Text));
        }

        private void AddHistoryEntry(Guid turnId, ClassroomRole role, string text)
        {
            _history.Add(new ConversationHistoryEntry(turnId, role, text, DateTimeOffset.UtcNow));
        }

        private void RemoveHistoryFromTurn(Guid turnId, MessageCard retainedCard)
        {
            int firstEntry = _history.FindIndex(entry => entry.TurnId == turnId);
            if (firstEntry < 0) return;
            var removedTurnIds = new HashSet<Guid>();
            for (int index = firstEntry; index < _history.Count; index++)
                removedTurnIds.Add(_history[index].TurnId);
            _history.RemoveRange(firstEntry, _history.Count - firstEntry);

            for (int index = _cards.Count - 1; index >= 0; index--)
            {
                MessageCard card = _cards[index];
                if (ReferenceEquals(card, retainedCard) || !removedTurnIds.Contains(card.TurnId)) continue;
                if (card.Container != null) ConversationPanel.Children.Remove(card.Container);
                _cards.RemoveAt(index);
            }
        }

        private SpeechLanguage SelectedLanguage => LanguageSelector.SelectedValue is SpeechLanguage language
            ? language
            : SpeechLanguage.Auto;

        private ClassroomRole SelectedRole => RoleSelector.SelectedValue is ClassroomRole role
            ? role
            : ClassroomRole.Student;

        private bool IsCurrentSession(Guid sessionId) => !_closing && sessionId == _sessionId;

        private static string CreateDeviceId(AudioInputDevice device)
        {
            return "winmm:" + device.StableId;
        }

        private static string RoleLabel(ClassroomRole role)
        {
            return role == ClassroomRole.Student ? "学生" : role == ClassroomRole.Teacher ? "教师" : "AI 外教";
        }

        private static Brush RoleBrush(ClassroomRole role)
        {
            return role == ClassroomRole.Tutor
                ? new SolidColorBrush(Color.FromRgb(36, 88, 166))
                : role == ClassroomRole.Student
                    ? new SolidColorBrush(Color.FromRgb(54, 118, 88))
                    : new SolidColorBrush(Color.FromRgb(135, 89, 43));
        }

        private void SetConversationPlaceholder()
        {
            if (ConversationPanel.Children.Count != 0) return;
            ConversationPanel.Children.Add(new TextBlock
            {
                Text = "本次对话只保存在当前窗口内。使用麦克风或输入框开始交流。",
                Margin = new Thickness(4),
                Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 133)),
                TextWrapping = TextWrapping.Wrap
            });
        }

        private sealed class RoleOption
        {
            public string Label { get; }
            public ClassroomRole Role { get; }
            public RoleOption(string label, ClassroomRole role) { Label = label; Role = role; }
        }

        private sealed class LanguageOption
        {
            public string Label { get; }
            public SpeechLanguage Language { get; }
            public LanguageOption(string label, SpeechLanguage language) { Label = label; Language = language; }
        }

        private sealed class PlacementOption
        {
            public string Label { get; }
            public string Value { get; }
            public PlacementOption(string label, string value) { Label = label; Value = value; }
        }

        private sealed class ConversationHistoryEntry
        {
            public Guid TurnId { get; }
            public ClassroomRole Role { get; }
            public string Text { get; }
            public DateTimeOffset Timestamp { get; }
            public ConversationHistoryEntry(Guid turnId, ClassroomRole role, string text, DateTimeOffset timestamp)
            {
                TurnId = turnId;
                Role = role;
                Text = text ?? string.Empty;
                Timestamp = timestamp;
            }
        }

        private sealed class MessageCard
        {
            public ClassroomRole Role { get; }
            public Guid TurnId { get; set; }
            public long Revision { get; set; }
            public bool IsProcessing { get; set; }
            public CancellationTokenSource TranslationCancellation { get; set; }
            public SpeechLanguage Language { get; }
            public Border Container { get; set; }
            public TextBox SourceTextBox { get; set; }
            public TextBlock RawTranscriptText { get; set; }
            public TextBlock StatusText { get; set; }
            public StackPanel TranslationPanel { get; set; }
            public TextBlock TranslationStatusText { get; set; }
            public TextBlock TranslationText { get; set; }
            public StackPanel FeedbackPanel { get; set; }
            public MessageCard(ClassroomRole role, Guid turnId, SpeechLanguage language)
            {
                Role = role;
                TurnId = turnId;
                Language = language;
            }
        }
    }
}

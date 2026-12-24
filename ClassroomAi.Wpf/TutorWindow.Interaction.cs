using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace ClassroomAi.Wpf
{
    public partial class TutorWindow
    {
        private CompanionDockMode _dockMode = CompanionDockMode.FloatingCenter;
        private bool _suppressDockToggle;
        private bool _continuousDialogueMode;
        private bool _continuousSpeechDetected;
        private bool _continuousAutoSubmitting;
        private DateTime _continuousLastVoiceUtc;
        private double _continuousVoiceRmsThreshold = 0.015;
        private double _continuousVoicePeakThreshold = 0.045;
        private CancellationTokenSource _continuousAutoListenCts;
        private bool _stageSubtitleMode;
        private bool _coursewareContextEnabled;

        public CompanionDockMode DockMode => _dockMode;
        internal bool IsContinuousDialogueEnabled => _continuousDialogueMode;
        internal bool IsStageSubtitleMode => _stageSubtitleMode;
        internal bool IsCoursewareContextEnabled => _coursewareContextEnabled;

        private void InitializeClassroomInteractionControls()
        {
            if (TutorSwitchToTranslationButton != null)
                TutorSwitchToTranslationButton.Visibility = _services.OpenTranslationWindow != null
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            if (TutorMinimizeToOrbButton != null)
                TutorMinimizeToOrbButton.Visibility = _services.OnMinimizedToOrb != null
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            if (BottomPinToBoardButton != null)
                BottomPinToBoardButton.Visibility = _services.InsertSummaryToWhiteboard != null
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            if (CoursewareContextToggle != null)
            {
                CoursewareContextToggle.Visibility = _services.GetCoursewareContext != null
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                UpdateCoursewareContextToggleState();
            }
        }

        private void CoursewareContextToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            _coursewareContextEnabled = CoursewareContextToggle != null && CoursewareContextToggle.IsChecked == true;
            UpdateCoursewareContextToggleState();

            if (!_coursewareContextEnabled)
            {
                SessionStatusText.Text = "已关闭课件关联，外教恢复纯自由对话模式（最快响应）。";
                return;
            }

            bool isOnline = _services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled();
            string modeLabel = isOnline ? "在线全课件全文模式" : "离线当前页+跨页智能检索";
            if (_services.GetCoursewareStatus != null)
            {
                var status = _services.GetCoursewareStatus();
                if (status.PageCount > 0)
                {
                    SessionStatusText.Text =
                        $"📖 已开启关联课件（第 {status.ActivePageNumber}/{status.PageCount} 页 · {modeLabel}，随白板翻页自动同步）。";
                    return;
                }
            }
            SessionStatusText.Text = $"📖 已开启关联课件（{modeLabel}）。";
        }

        private void UpdateCoursewareContextToggleState()
        {
            if (CoursewareContextToggle == null) return;
            bool isOnline = _services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled();
            CoursewareContextToggle.ToolTip = _coursewareContextEnabled
                ? (isOnline
                    ? "已开启：当前使用在线大模型，自动附带整份白板课件全文与当前页标记（点击可随时关闭）"
                    : "已开启：当前使用离线本地模型，自动读取白板当前页并按需跨页检索 Top 1-2 相关页（点击可随时关闭）")
                : "默认关闭（不占用上下文）。开启后外教自动读取白板课件：在线大模型全课件直出，离线模式按当前页+跨页智能检索。";
        }

        // ==================== Three-State Docking & Cross-Tool Navigation ====================

        public void SetDockMode(CompanionDockMode mode)
        {
            _dockMode = mode;
            if (mode == CompanionDockMode.MinimizedToOrb)
            {
                CancelContinuousAutoListen();
                Hide();
                _services.OnMinimizedToOrb?.Invoke();
                return;
            }

            _suppressDockToggle = true;
            try
            {
                if (TutorDockRightToggle != null)
                    TutorDockRightToggle.IsChecked = mode == CompanionDockMode.DockedRight;
            }
            finally
            {
                _suppressDockToggle = false;
            }

            if (mode == CompanionDockMode.DockedRight)
                TutorDockLayoutHelper.ApplyDockedRight(this, Owner, widthRatio: 0.44);
            else
                TutorDockLayoutHelper.ApplyFloatingCenter(this, Owner, 1180, 740);
        }

        private void TutorDockRightToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressDockToggle || _closing) return;
            SetDockMode(TutorDockRightToggle.IsChecked == true
                ? CompanionDockMode.DockedRight
                : CompanionDockMode.FloatingCenter);
        }

        private void TutorMinimizeToOrb_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            SetDockMode(CompanionDockMode.MinimizedToOrb);
        }

        private void TutorSwitchToTranslation_Click(object sender, RoutedEventArgs e)
        {
            _services.OpenTranslationWindow?.Invoke();
        }

        internal void EnterPracticeModeFromExternal(string sentence)
        {
            if (_closing || string.IsNullOrWhiteSpace(sentence)) return;
            EnterPracticeMode(sentence.Trim());
            UpdateStageSubtitle("🎯 目标跟读句", sentence.Trim(), "点击下方麦克风朗读此句，系统将给出 0–100 准确度评分");
        }

        internal void LoadOcrLessonSentencesFromExternal(IReadOnlyList<string> sentences)
        {
            if (_closing || sentences == null || sentences.Count == 0) return;
            StartLessonReaderMode(sentences);
            EnterPracticeMode(sentences[0].Trim());
            UpdateStageSubtitle("🖼️ 图片识字逐句跟读", sentences[0].Trim(),
                $"已从白板图片识别 {sentences.Count} 句英文，可点上方「◀ 上一句 / 下一句 ▶」逐句领读或跟读打分");
            SessionStatusText.Text = $"🖼️ 已从白板图片识别 {sentences.Count} 句英文，已开启逐句领读与跟读打分！";
        }

        private void OpenPreflightCheck_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_services.OpenClassroomPreflight != null)
            {
                _services.OpenClassroomPreflight(this);
                return;
            }
            SessionStatusText.Text = "🩺 课前自检仅在宿主提供自检窗口时可用。";
        }

        internal void OpenClassroomReviewIfReady()
        {
            if (_closing) return;
            if (_cards.Count == 0)
            {
                SessionStatusText.Text = "本节课还没有对话记录，先开口说几句后再看学情复盘吧！";
                return;
            }
            ShowClassroomReview_Click(this, new RoutedEventArgs());
        }

        // ==================== Virtual Tutor Proactive Ice-Breaker Greeting ====================

        internal static string BuildAutoGreetingSentence(
            string tutorName, string scenarioLabel, TutorDifficultyLevel difficulty)
        {
            string name = string.IsNullOrWhiteSpace(tutorName) ? "Emma" : tutorName.Trim();
            string label = (scenarioLabel ?? string.Empty).Trim();

            if (difficulty == TutorDifficultyLevel.Beginner)
            {
                if (label.Contains("水果") || label.Contains("颜色"))
                    return $"Hello! I am {name}. I like red apples! What fruit do you like?";
                if (label.Contains("动物") || label.Contains("家人"))
                    return $"Hi! I am {name}. I love cute pandas! What animal do you like?";
                if (label.Contains("天气") || label.Contains("校园"))
                    return $"Good morning! I am {name}. It is sunny today! How are you?";
                return $"Hello! I am {name}. Nice to meet you! What is your name?";
            }

            if (difficulty == TutorDifficultyLevel.HighSchool)
            {
                if (label.Contains("高考") || label.Contains("观点"))
                    return $"Welcome to our senior high speaking practice! I am {name}. In your opinion, what makes a study habit truly effective?";
                if (label.Contains("人工智能") || label.Contains("科技"))
                    return $"Hello everyone! I am {name}. Artificial intelligence is reshaping classrooms worldwide. How do you think students should use AI responsibly?";
                if (label.Contains("可持续") || label.Contains("社会"))
                    return $"Good day, class! I am {name}. Building sustainable cities takes effort from everyone. What practical change could teenagers start with?";
                if (label.Contains("跨文化") || label.Contains("大学"))
                    return $"Hi there! I am {name}. Looking ahead to university and global communication, which major or cultural topic interests you most?";
                return $"Hello everyone! I am {name}. What thought-provoking topic or opinion would you like to explore in English today?";
            }

            if (difficulty == TutorDifficultyLevel.Advanced)
            {
                if (label.Contains("中考"))
                    return $"Welcome to our oral exam practice! I am {name}. Could you tell me about a hobby that helps you relax after school?";
                if (label.Contains("环保") || label.Contains("科技"))
                    return $"Hello everyone! I am {name}. Today let's talk about green living and technology. What small habit helps protect our earth?";
                if (label.Contains("旅行") || label.Contains("梦想"))
                    return $"Hi there! I am {name}. If you could travel anywhere during the holiday, where would you love to visit and why?";
                return $"Hello class! I am {name}. What interesting topic or school activity would you like to discuss with me today?";
            }

            if (label.Contains("点餐") || label.Contains("购物"))
                return $"Welcome! I am {name}. Here is our menu today. What food or drink would you like to order?";
            if (label.Contains("兴趣") || label.Contains("周末"))
                return $"Hi! I am {name}. I love playing sports on weekends. What do you like to do after school?";
            if (label.Contains("四季") || label.Contains("出行"))
                return $"Hello! I am {name}. Spring is my favorite season! Which season do you like best?";
            if (label.Contains("校园"))
                return $"Good morning, class! I am {name}. My favorite subject is English. What is your favorite subject at school?";
            return $"Hello, everyone! I am {name}, your English tutor. How are you feeling today?";
        }

        private void TriggerGreetingButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _processingTurn || _tutorReplyInProgress || _isCalibrating)
            {
                SessionStatusText.Text = "请等待当前语音或对话结束后再触发外教开场。";
                return;
            }
            TriggerAutoGreeting(speakAloud: true);
        }

        internal void TriggerAutoGreeting(bool speakAloud = true)
        {
            if (_closing) return;
            ScenarioOption scenario = ScenarioSelector?.SelectedItem as ScenarioOption;
            string greeting = BuildAutoGreetingSentence(_activeTutorName, scenario?.Label, _difficulty);

            MessageCard tutorCard = AddMessageCard(ClassroomRole.Tutor, greeting, editable: false, rawTranscript: null, SpeechLanguage.English);
            PopulateClickableEnglishWords(tutorCard, greeting);
            tutorCard.StatusText.Text = "👋 破冰开场";
            AddHistoryEntry(tutorCard.TurnId, ClassroomRole.Tutor, greeting);
            UpdateReplyHintChips(greeting);
            UpdateStageSubtitle($"🤖 {_activeTutorName}", greeting, string.Empty);

            if (ShowTranslationsCheckBox.IsChecked == true)
            {
                tutorCard.TranslationExpanded = true;
                StartOperation(() => TranslateCardSafelyAsync(tutorCard, _sessionId, _sessionCancellation.Token, SpeechLanguage.English));
            }

            ConversationScrollViewer.ScrollToEnd();
            SessionStatusText.Text = $"👋 {_activeTutorName} 已主动开场问好！按下方麦克风回答或点「🔄 连续对话」。";

            if (speakAloud && _services.HasEnglishSpeechVoice)
            {
                Guid sessionId = _sessionId;
                StartOperation(async () =>
                {
                    await SpeakReplyAsync(greeting, sessionId, _sessionCancellation.Token);
                    if (!_playbackInterruptedByUser)
                        ScheduleContinuousAutoListenIfEnabled(sessionId);
                });
            }
        }

        // ==================== Continuous Hands-Free Multi-Turn Dialogue ====================

        private void ContinuousDialogueToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            _continuousDialogueMode = ContinuousDialogueToggle.IsChecked == true;
            if (!_continuousDialogueMode)
            {
                CancelContinuousAutoListen();
                SessionStatusText.Text = "已关闭连续对话模式，恢复手动点击麦克风控制。";
            }
            else
            {
                SessionStatusText.Text = "🔄 已开启连续对话：外教说完自动开始聆听，停顿 2.2 秒自动提交！";
            }
        }

        private void ResetContinuousSilenceTracking(AudioQualityProfile calibratedProfile = null)
        {
            _continuousSpeechDetected = false;
            _continuousAutoSubmitting = false;
            _continuousLastVoiceUtc = DateTime.UtcNow;
            if (calibratedProfile != null && calibratedProfile.IsCalibrated && calibratedProfile.SpeechFrameRmsThreshold > 0)
            {
                _continuousVoiceRmsThreshold = Math.Max(0.008, Math.Min(0.18, calibratedProfile.SpeechFrameRmsThreshold));
                _continuousVoicePeakThreshold = Math.Max(0.025, Math.Min(0.45, _continuousVoiceRmsThreshold * 2.8));
            }
            else
            {
                _continuousVoiceRmsThreshold = 0.015;
                _continuousVoicePeakThreshold = 0.045;
            }
        }

        private void OnContinuousDialogueLevelChanged(double rms, double peak)
        {
            if (!_continuousDialogueMode || _continuousAutoSubmitting || _holdPointerActive)
                return;
            if (_audioCapture == null || !_audioCapture.IsRecording)
                return;

            DateTime now = DateTime.UtcNow;
            if (rms >= _continuousVoiceRmsThreshold || peak >= _continuousVoicePeakThreshold)
            {
                _continuousSpeechDetected = true;
                _continuousLastVoiceUtc = now;
                return;
            }

            // Once valid speech has been heard, auto-submit after 2.2s of steady classroom quiet
            if (_continuousSpeechDetected &&
                (now - _recordingStartedUtc).TotalSeconds >= 1.2 &&
                (now - _continuousLastVoiceUtc).TotalSeconds >= 2.2)
            {
                _continuousAutoSubmitting = true;
                SessionStatusText.Text = "🔄 检测到停顿，正在自动提交本轮发言…";
                StartOperation(FinishRecordingAsync);
            }
        }

        private void ScheduleContinuousAutoListenIfEnabled(Guid sessionId)
        {
            if (!_continuousDialogueMode || _closing || !IsCurrentSession(sessionId))
                return;
            if (!HasAnySpeechModel || MicrophoneSelector.Items.Count == 0 || _isCalibrating || _isRestarting)
                return;

            CancelContinuousAutoListen();
            var cts = CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token);
            _continuousAutoListenCts = cts;

            StartOperation(async () =>
            {
                try
                {
                    await Task.Delay(700, cts.Token);
                    if (_closing || cts.IsCancellationRequested || !IsCurrentSession(sessionId)) return;
                    if (!_continuousDialogueMode || _processingTurn || _tutorReplyInProgress ||
                        (_audioCapture != null && _audioCapture.IsRecording))
                        return;
                    await StartRecordingAsync();
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    if (ReferenceEquals(_continuousAutoListenCts, cts))
                        _continuousAutoListenCts = null;
                    cts.Dispose();
                }
            });
        }

        private void CancelContinuousAutoListen()
        {
            _continuousAutoListenCts?.Cancel();
            _continuousAutoListenCts = null;
        }

        // ==================== Big-Screen Cinema Bilingual Subtitle Stage Mode ====================

        private void StageSubtitleToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            SetStageSubtitleMode(StageSubtitleToggle.IsChecked == true);
        }

        internal void SetStageSubtitleMode(bool enabled)
        {
            _stageSubtitleMode = enabled;
            if (StageSubtitleCard != null)
                StageSubtitleCard.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (enabled)
            {
                RefreshStageSubtitleFromLatestCard();
                SessionStatusText.Text = "🎬 已开启大屏字幕舞台模式，8 米外后排学生也能一眼看清当前句！";
            }
            else
            {
                SessionStatusText.Text = "已退出字幕舞台模式。";
            }
        }

        private void RefreshStageSubtitleFromLatestCard()
        {
            MessageCard latest = _cards.LastOrDefault(c => !string.IsNullOrWhiteSpace(c.SourceTextBox?.Text));
            if (latest == null)
            {
                UpdateStageSubtitle($"🤖 {_activeTutorName}",
                    "Ready for English class! Click 👋 外教开场 or press the microphone.",
                    "准备就绪：点击「👋 外教开场」或下方蓝色麦克风开始对话！");
                return;
            }

            string speaker = latest.Role == ClassroomRole.Tutor
                ? $"🤖 {_activeTutorName}"
                : (latest.Role == ClassroomRole.Teacher ? "👩‍🏫 教师"
                    : (string.IsNullOrWhiteSpace(latest.StudentName) ? "👤 学生" : $"👤 {latest.StudentName}"));
            UpdateStageSubtitle(
                speaker,
                latest.SourceTextBox.Text.Trim(),
                latest.TranslationText?.Text?.Trim() ?? string.Empty,
                latest.PronunciationSummary?.OverallScore);
        }

        internal void UpdateStageSubtitle(string speaker, string english, string chinese, double? score = null)
        {
            if (StageSubtitleEnglishText == null) return;
            StageSubtitleSpeakerText.Text = speaker ?? string.Empty;
            StageSubtitleEnglishText.Text = english ?? string.Empty;
            StageSubtitleChineseText.Text = string.IsNullOrWhiteSpace(chinese) ? string.Empty : chinese;
            StageSubtitleChineseText.Visibility = string.IsNullOrWhiteSpace(chinese)
                ? Visibility.Collapsed
                : Visibility.Visible;

            if (StageSubtitleScoreBadge != null && StageSubtitleScoreText != null)
            {
                if (score.HasValue)
                {
                    StageSubtitleScoreText.Text = $"🎯 {score.Value:F0} 分";
                    StageSubtitleScoreBadge.Visibility = Visibility.Visible;
                }
                else
                {
                    StageSubtitleScoreBadge.Visibility = Visibility.Collapsed;
                }
            }
        }
    }
}

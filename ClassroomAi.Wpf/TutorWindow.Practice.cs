using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Onnx;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ClassroomAi.Wpf
{
    public partial class TutorWindow
    {
        private static readonly Brush ScoreRedBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 241, 242)));
        private static readonly Brush ScoreRedBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(253, 164, 175)));
        private static readonly Brush ScoreRedTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(190, 18, 60)));
        private static readonly Brush ScoreGreenFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(22, 163, 74)));
        private static readonly Brush ScoreAmberFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(217, 119, 6)));
        private static readonly Brush ScoreRedFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(225, 29, 72)));
        private static readonly Brush ScoreTrackBrush = Freeze(new SolidColorBrush(Color.FromRgb(226, 232, 240)));
        private static readonly Brush StarPillBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(254, 249, 195)));
        private static readonly Brush StarPillBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(250, 204, 21)));
        private static readonly Brush StarPillTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(161, 98, 7)));
        private static readonly Brush EngineTagBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(239, 246, 255)));
        private static readonly Brush EngineTagBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(191, 219, 254)));
        private static readonly Brush EngineTagTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(30, 64, 175)));
        private static readonly Brush TipStripBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(248, 250, 252)));

        private bool _hasPronunciationModel;

        private void CheckPronunciationModel()
        {
            string pronunciationDir = System.IO.Path.Combine(_services.ModelDirectory, "Pronunciation");
            _hasPronunciationModel = LocalPronunciationOptions.IsModelAvailable(pronunciationDir);
        }

        private void InitializePronunciationSettingsSection()
        {
            if (_services.PronunciationSettings == null)
            {
                AzurePronunciationConfigPanel.Visibility = Visibility.Collapsed;
                return;
            }

            AzurePronunciationConfigPanel.Visibility = Visibility.Visible;
            AzurePronunciationOptions current = _services.PronunciationSettings.Load();
            AzurePronunciationEnabledCheckBox.IsChecked = current.Enabled;
            AzureRegionTextBox.Text = current.Region;
            AzureKeyPasswordBox.Password = current.SubscriptionKey ?? string.Empty;
        }

        private string GetPronunciationBackendDescription()
        {
            if (_services.DescribePronunciationBackend != null)
                return _services.DescribePronunciationBackend();
            return string.Empty;
        }

        private void UpdatePronunciationReadinessDisplay()
        {
            if (DrawerPronunciationBackendText == null) return;
            string backendDescription = GetPronunciationBackendDescription();
            bool isOnline = !string.IsNullOrEmpty(TutorK12Helpers.FormatOnlineEngineTag(backendDescription));
            string displayTag = TutorK12Helpers.FormatEngineDisplayTag(backendDescription);
            DrawerPronunciationBackendText.Text = displayTag;
            if (DrawerPronunciationBackendBanner != null)
                DrawerPronunciationBackendBanner.Visibility = string.IsNullOrEmpty(displayTag)
                    ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SavePronunciationSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            if (_services.PronunciationSettings == null) return;
            try
            {
                bool enabled = AzurePronunciationEnabledCheckBox.IsChecked == true;
                string region = (AzureRegionTextBox.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(region)) region = AzurePronunciationOptions.DefaultRegion;
                string key = (AzureKeyPasswordBox.Password ?? string.Empty).Trim();

                if (enabled && string.IsNullOrEmpty(key))
                {
                    PronunciationSettingsHintText.Foreground = ScoreRedTextBrush;
                    PronunciationSettingsHintText.Text = "请填写 Azure Speech Subscription Key，或取消勾选以使用本地离线评测。";
                    PronunciationSettingsHintText.Visibility = Visibility.Visible;
                    return;
                }

                var updated = new AzurePronunciationOptions(enabled, region, key);
                _services.PronunciationSettings.Save(updated);
                AzureRegionTextBox.Text = updated.Region;
                UpdateFeatureReadiness();

                PronunciationSettingsHintText.Foreground = SuccessTextBrush;
                PronunciationSettingsHintText.Text = enabled
                    ? "已保存！在线评测（online）已启用，断网将自动回退。"
                    : "已保存！当前默认使用本地评测。";
                PronunciationSettingsHintText.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                ClassroomAiLog.Error("Failed to save Azure pronunciation settings.", ex);
                PronunciationSettingsHintText.Foreground = ScoreRedTextBrush;
                PronunciationSettingsHintText.Text = "保存失败：" + ex.Message;
                PronunciationSettingsHintText.Visibility = Visibility.Visible;
            }
        }

        private Task<bool> ProcessPracticeAsync(string recognizedText, AudioClip audio,
            AudioQualityReport quality, string referenceText, SpeechRecognitionRequest speechRequest)
        {
            return ProcessRecordedPracticeAsync(recognizedText, audio, quality, referenceText,
                speechRequest, _practiceRevision, GetActiveStudentDisplayName(), _pkRoundId);
        }

        private async Task<bool> ProcessRecordedPracticeAsync(string recognizedText, AudioClip audio,
            AudioQualityReport quality, string referenceText, SpeechRecognitionRequest speechRequest,
            long practiceRevision, string studentName, Guid pkRoundId)
        {
            Guid sessionId = _sessionId;
            if (pkRoundId != _pkRoundId) return false;
            FollowAlongMatchResult matchResult = TutorK12Helpers.EvaluateFollowAlong(referenceText, recognizedText);

            MessageCard card = AddMessageCardWithStudent(ClassroomRole.Student, recognizedText,
                editable: false, rawTranscript: null, SpeechLanguage.English, studentName);
            card.TurnId = speechRequest.TurnId;

            PronunciationAssessmentResult assessment = null;
            if (_services.PronunciationAssessment != null)
            {
                card.StatusText.Text = "🎯 正在进行发音准确性评分…";
                SessionStatusText.Text = "🎯 正在分析音素发音准确度…";
                try
                {
                    var request = new PronunciationAssessmentRequest(
                        referenceText, audio, quality, sessionId, speechRequest.TurnId, recognizedText, _difficulty);
                    assessment = await _services.PronunciationAssessment.AssessAsync(
                        request, _sessionCancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    ClassroomAiLog.Error("Pronunciation assessment failed unexpectedly.", ex);
                    assessment = null;
                }
                if (_closing || !IsCurrentSession(sessionId)) return false;
                if (practiceRevision != _practiceRevision)
                {
                    card.StatusText.Text = "跟读目标已切换，本次评分已取消。";
                    return false;
                }
            }

            if (pkRoundId != _pkRoundId)
            {
                card.StatusText.Text = "PK 轮次已切换，本次评分已取消。";
                return false;
            }

            // Case 1: Real Acoustic / Cloud Pronunciation Assessment succeeded
            if (assessment != null && assessment.Status == PronunciationAssessmentStatus.Completed &&
                assessment.ScoreSummary != null)
            {
                PronunciationScoreSummary summary = assessment.ScoreSummary;
                card.PronunciationSummary = summary;
                card.PracticeReferenceText = referenceText;
                card.RecordedPracticeAudio = audio;
                TrimOldPracticeAudioClips();
                bool passed = summary.IsPassing;
                int stars = summary.RewardStars;
                if (passed && matchResult.MatchRatio < 1.0 && !string.IsNullOrWhiteSpace(referenceText))
                {
                    // Acoustic scoring confirmed the target word/sentence (ASR on isolated short words
                    // like "thing" can drift to "sing"/"see"); show the verified target text cleanly.
                    card.SourceTextBox.Text = referenceText;
                }

                card.StatusText.Text = passed
                    ? $"🎯 发音 {summary.OverallScore:F1} 分（准确 {summary.AccuracyScore:F0} · 完整 {summary.CompletenessScore:F0} · 流利 {summary.FluencyScore:F0}）✓"
                    : $"🎯 发音 {summary.OverallScore:F1} 分（准确 {summary.AccuracyScore:F0} · 完整 {summary.CompletenessScore:F0} · 流利 {summary.FluencyScore:F0}）";

                RenderPronunciationPracticeTiles(summary);
                PracticeMatchSummaryText.Text = passed && summary.WeakOrOmittedWordCount == 0
                    ? $"✓ {summary.GradeTitle} · 总分 {summary.OverallScore:F1} 分（准确 {summary.AccuracyScore:F1} / 完整 {summary.CompletenessScore:F1} / 流利 {summary.FluencyScore:F1}，+{stars}⭐）"
                    : (passed
                        ? $"✓ {summary.GradeTitle} · 总分 {summary.OverallScore:F1} 分（{summary.WeakOrOmittedWordCount} 个词需继续打磨，点击词块听慢速示范重读，+{stars}⭐）"
                        : (summary.WeakOrOmittedWordCount > 0
                            ? $"⚠️ {summary.GradeTitle} · 总分 {summary.OverallScore:F1} 分（{summary.WeakOrOmittedWordCount} 个词未达标，请点击红/黄词听慢速示范并重读）"
                            : $"· {summary.GradeTitle} · 总分 {summary.OverallScore:F1} 分（准确 {summary.AccuracyScore:F1} / 完整 {summary.CompletenessScore:F1} / 流利 {summary.FluencyScore:F1}，点击词块听示范重读）"));

                Border scoreCard = BuildPronunciationScoreCard(summary, referenceText, audio, isFreeSpeaking: false,
                    asrTranscriptNote: matchResult.MatchRatio < 1.0 ? recognizedText : null);
                if (card.PronunciationPanel != null)
                {
                    card.PronunciationPanel.Children.Clear();
                    card.PronunciationPanel.Children.Add(scoreCard);
                }
                else
                {
                    card.FeedbackPanel.Children.Add(scoreCard);
                }
                string spkLabel = string.IsNullOrWhiteSpace(card.StudentName) ? "👤 学生" : $"👤 {card.StudentName}";
                UpdateStageSubtitle(spkLabel, referenceText, $"总分 {summary.OverallScore:F0} 分（{summary.GradeTitle}）", summary.OverallScore);

                if (passed && summary.OverallScore >= 90.0)
                {
                    TutorAvatar.TriggerCelebration(2200);
                    AwardEnergyStars(stars, $"🌟 {summary.GradeTitle} · 总分 {summary.OverallScore:F0} 分，全词达标，奖励 +{stars} 颗能量星。");
                }
                else if (passed)
                {
                    TutorAvatar.TriggerCelebration(1800);
                    AwardEnergyStars(stars, summary.WeakOrOmittedWordCount > 0
                        ? $"✓ {summary.GradeTitle} · 总分 {summary.OverallScore:F0} 分，{summary.WeakOrOmittedWordCount} 个词待打磨，奖励 +{stars} 颗能量星。"
                        : $"✓ {summary.GradeTitle} · 总分 {summary.OverallScore:F0} 分，全词达标，奖励 +{stars} 颗能量星。");
                }
                else if (summary.WeakOrOmittedWordCount > 0)
                {
                    TutorAvatar.SetState(TutorAvatarState.Encouraging);
                    SessionStatusText.Text = $"⚠️ {summary.GradeTitle}（总分 {summary.OverallScore:F0} 分）：有 {summary.WeakOrOmittedWordCount} 个词未达标（<60分/漏读），请点红词听慢速示范重读。";
                }
                else if (summary.CompletenessScore < 100.0)
                {
                    TutorAvatar.SetState(TutorAvatarState.Encouraging);
                    SessionStatusText.Text = $"🔁 完整度 {summary.CompletenessScore:F1}%（总分 {summary.OverallScore:F0} 分），请完整朗读目标句后重试。";
                }
                else
                {
                    TutorAvatar.SetState(TutorAvatarState.Encouraging);
                    SessionStatusText.Text = $"🔁 {summary.GradeTitle}（总分 {summary.OverallScore:F0} 分，未达到 75 分及格线），请点击词块听慢速示范重读。";
                }

                bool keepOpenForPk = RecordPkAttemptForRound(card.StudentName, summary, referenceText, pkRoundId);
                ConversationScrollViewer.ScrollToEnd();
                return passed && !keepOpenForPk;
            }

            // Case 2: Audio rejected (silence / clipped / too short) — never fabricate a score or award stars
            if (assessment != null && assessment.Status == PronunciationAssessmentStatus.AudioRejected)
            {
                card.PracticeReferenceText = referenceText;
                card.RecordedPracticeAudio = audio;
                TrimOldPracticeAudioClips();
                RenderPracticeWordTiles(matchResult.Words);
                card.StatusText.Text = "🎤 录音未通过音量检测";
                PracticeMatchSummaryText.Text = "· 未检测到清晰人声，请靠近麦克风重新跟读";
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                SessionStatusText.Text = assessment.StatusMessage;

                var rejectedStack = new StackPanel();
                rejectedStack.Children.Add(new TextBlock
                {
                    Text = "🎤 " + assessment.StatusMessage,
                    FontSize = 12.5,
                    Foreground = ScoreRedTextBrush,
                    TextWrapping = TextWrapping.Wrap
                });
                WrapPanel rejectedActions = BuildListenAndCompareActionBar(referenceText, audio, new Thickness(0, 6, 0, 0));
                if (rejectedActions.Children.Count > 0)
                    rejectedStack.Children.Add(rejectedActions);

                var rejectedBox = new Border
                {
                    Background = ScoreRedBgBrush,
                    BorderBrush = ScoreRedBorderBrush,
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 6, 0, 0),
                    Child = rejectedStack
                };
                card.FeedbackPanel.Children.Add(rejectedBox);
                ConversationScrollViewer.ScrollToEnd();
                return false;
            }

            // Case 3: Graceful fallback when pronunciation scorer model is not installed
            card.PracticeReferenceText = referenceText;
            card.RecordedPracticeAudio = audio;
            TrimOldPracticeAudioClips();
            RenderPracticeWordTiles(matchResult.Words);
            bool fallbackPassed = matchResult.TotalCount > 0 && matchResult.MatchRatio >= 0.85;
            PracticeMatchSummaryText.Text = fallbackPassed
                ? $"✓ 识别对照匹配 {matchResult.MatchedCount}/{matchResult.TotalCount} 词（+1 能量星，未启用声学打分）"
                : $"· 识别对照未达标：{matchResult.MatchedCount}/{matchResult.TotalCount} 词（点击黄色词听示范重读）";

            card.StatusText.Text = fallbackPassed
                ? $"🎯 跟读通关 {matchResult.MatchedCount}/{matchResult.TotalCount} ✓"
                : $"🎯 跟读对照 {matchResult.MatchedCount}/{matchResult.TotalCount}";

            var box = new Border
            {
                Background = fallbackPassed ? SuccessBgBrush : TutorBubbleBg,
                BorderBrush = fallbackPassed ? SuccessBorderBrush : TutorBubbleBorder,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 6, 0, 0)
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = "🎯 目标句：" + referenceText,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Foreground = fallbackPassed ? SuccessTextBrush : TranslationTextBrush
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"识别匹配 {matchResult.MatchedCount}/{matchResult.TotalCount} 词（当前未启用声学打分模型，仅供参考）。",
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = SecondaryTextBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            if (assessment != null && !string.IsNullOrWhiteSpace(assessment.StatusMessage))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = assessment.StatusMessage,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = SecondaryTextBrush,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }
            WrapPanel fallbackActions = BuildListenAndCompareActionBar(referenceText, audio, new Thickness(0, 6, 0, 0));
            if (fallbackActions.Children.Count > 0)
                stack.Children.Add(fallbackActions);
            box.Child = stack;
            card.FeedbackPanel.Children.Add(box);

            if (fallbackPassed)
            {
                TutorAvatar.TriggerCelebration(1800);
                AwardEnergyStars(1, $"✓ 跟读识别对照达标（{matchResult.MatchedCount}/{matchResult.TotalCount} 词），奖励 +1 颗能量星。");
            }
            else
            {
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                SessionStatusText.Text = $"未达标（匹配 {matchResult.MatchedCount}/{matchResult.TotalCount} 词），请点击顶部黄色词块听示范后重读。";
            }

            if (quality.Status == AudioQualityStatus.Usable && _services.ForcedAlignment != null)
            {
                ForcedAlignmentResult alignment = await _services.ForcedAlignment.AlignAsync(
                    new ForcedAlignmentRequest(referenceText, audio, sessionId, speechRequest.TurnId),
                    _sessionCancellation.Token);
                if (_closing || !IsCurrentSession(sessionId)) return fallbackPassed;
                if (practiceRevision != _practiceRevision) return false;
                if (alignment.Status == ForcedAlignmentStatus.Completed && alignment.Words.Count > 0)
                {
                    var wordsWrap = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                    foreach (AlignedSpeechUnit word in alignment.Words)
                    {
                        wordsWrap.Children.Add(new Border
                        {
                            Background = Brushes.White,
                            BorderBrush = TutorBubbleBorder,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(10),
                            Padding = new Thickness(8, 3, 8, 3),
                            Margin = new Thickness(0, 0, 5, 5),
                            Child = new TextBlock
                            {
                                Text = $"{word.Text} {word.Start.TotalSeconds:F1}s",
                                FontSize = 11.5,
                                Foreground = PrimaryTextBrush
                            }
                        });
                    }
                    stack.Children.Add(wordsWrap);
                }
            }

            ConversationScrollViewer.ScrollToEnd();
            return fallbackPassed;
        }

        private void TrimOldPracticeAudioClips()
        {
            const int maxRetainedClips = 6;
            var withAudio = _cards.Where(c => c.RecordedPracticeAudio != null).ToList();
            for (int i = 0; i < withAudio.Count - maxRetainedClips; i++)
                withAudio[i].RecordedPracticeAudio = null;
        }

        private void RefreshStudentCardStatusText(MessageCard card)
        {
            if (card == null || card.StatusText == null) return;
            var parts = new List<string>();
            if (card.PronunciationSummary != null)
                parts.Add($"🎯 发音 {card.PronunciationSummary.OverallScore:F1} 分");
            if (!string.IsNullOrWhiteSpace(card.GrammarStatusLabel))
                parts.Add(card.GrammarStatusLabel);
            if (parts.Count > 0)
                card.StatusText.Text = string.Join(" · ", parts);
            card.StatusText.Foreground = (card.GrammarResult != null && card.GrammarResult.Corrections.Count > 0)
                ? ErrorTitleBrush
                : SecondaryTextBrush;
        }

        private void PreparePendingSpokenCardActionBar(MessageCard card, bool scoringImmediately)
        {
            if (card == null || card.RecordedPracticeAudio == null || card.PronunciationPanel == null)
                return;
            string text = (card.SourceTextBox?.Text ?? string.Empty).Trim();
            bool hasEnglish = ContainsEnglishWord(text);
            if (!hasEnglish || _services.PronunciationAssessment == null)
            {
                RenderFallbackPronunciationBar(card, hasEnglish ? text : null, card.RecordedPracticeAudio, statusMessage: null);
                return;
            }

            string pendingHint = scoringImmediately
                ? "正在分析音素发音准确度…"
                : "已收音，外教开口朗读时自动完成发音打分…";
            RenderPendingPronunciationBar(card, text, card.RecordedPracticeAudio, pendingHint);
        }

        private void RenderPendingPronunciationBar(MessageCard card, string referenceText, AudioClip studentAudio, string statusHint)
        {
            if (card == null || card.PronunciationPanel == null) return;
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = statusHint,
                FontSize = 11.5,
                Foreground = SecondaryTextBrush,
                TextWrapping = TextWrapping.Wrap
            });
            WrapPanel compareRow = BuildListenAndCompareActionBar(referenceText, studentAudio, new Thickness(0, 6, 0, 0));
            if (compareRow.Children.Count > 0)
                stack.Children.Add(compareRow);

            card.PronunciationPanel.Children.Clear();
            card.PronunciationPanel.Children.Add(new Border
            {
                Background = TipStripBgBrush,
                BorderBrush = DividerBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 6, 0, 0),
                Child = stack
            });
            if (IsConversationNearBottom())
                ConversationScrollViewer.ScrollToEnd();
        }

        private bool IsConversationNearBottom()
        {
            if (ConversationScrollViewer == null) return true;
            return ConversationScrollViewer.ScrollableHeight <= 0 ||
                   ConversationScrollViewer.VerticalOffset >= ConversationScrollViewer.ScrollableHeight - 60;
        }

        private async Task ScoreSpokenConversationCardAsync(MessageCard card, Guid sessionId, System.Threading.CancellationToken token)
        {
            if (!IsCurrentSession(sessionId) || token.IsCancellationRequested || card == null || !_cards.Contains(card) ||
                card.Role != ClassroomRole.Student || card.RecordedPracticeAudio == null)
                return;

            using var cancellation = LinkBackgroundTurnToSession(token);
            token = cancellation.Token;

            string text = card.SourceTextBox.Text.Trim();
            Guid turnId = card.TurnId;
            AudioClip audio = card.RecordedPracticeAudio;
            bool hasEnglish = ContainsEnglishWord(text);

            if (!hasEnglish || _services.PronunciationAssessment == null)
            {
                RenderFallbackPronunciationBar(card, hasEnglish ? text : null, audio, statusMessage: null);
                return;
            }

            if (card.PronunciationSummary == null)
                RenderPendingPronunciationBar(card, text, audio, "正在分析音素发音准确度…");

            AudioQualityReport quality = card.RecordedAudioQuality ?? AudioQualityAnalyzer.Analyze(audio, null);
            var request = new PronunciationAssessmentRequest(
                text, audio, quality, sessionId, card.TurnId, text, _difficulty);

            PronunciationAssessmentResult assessment;
            try
            {
                assessment = await _services.PronunciationAssessment.AssessAsync(request, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                ClassroomAiLog.Error("Free-speaking pronunciation assessment failed.", ex);
                assessment = null;
            }

            if (_closing || token.IsCancellationRequested || !IsCurrentSession(sessionId) || !_cards.Contains(card) ||
                card.TurnId != turnId || !string.Equals(card.SourceTextBox.Text.Trim(), text, StringComparison.Ordinal) ||
                !ReferenceEquals(card.RecordedPracticeAudio, audio))
                return;

            if (assessment == null || assessment.Status != PronunciationAssessmentStatus.Completed ||
                assessment.ScoreSummary == null)
            {
                RenderFallbackPronunciationBar(card, text, audio, assessment?.StatusMessage);
                return;
            }

            PronunciationScoreSummary summary = assessment.ScoreSummary;
            card.PronunciationSummary = summary;
            card.PracticeReferenceText = text;
            RefreshStudentCardStatusText(card);

            Border scoreCard = BuildPronunciationScoreCard(summary, text, audio, isFreeSpeaking: true);
            if (card.PronunciationPanel != null)
            {
                card.PronunciationPanel.Children.Clear();
                card.PronunciationPanel.Children.Add(scoreCard);
            }
            else
            {
                card.FeedbackPanel.Children.Add(scoreCard);
            }
            if (IsConversationNearBottom())
                ConversationScrollViewer.ScrollToEnd();
        }

        private Border BuildPronunciationScoreCard(PronunciationScoreSummary summary, string referenceText,
            AudioClip studentAudio = null, bool isFreeSpeaking = false, string asrTranscriptNote = null)
        {
            bool hasWeakWords = summary.WeakOrOmittedWordCount > 0;
            bool severeWeak = summary.OverallScore < 60.0 ||
                              (summary.Words.Count > 0 && summary.WeakOrOmittedWordCount * 2 >= summary.Words.Count);
            Brush cardBg = (!hasWeakWords && summary.OverallScore >= 85.0)
                ? SuccessBgBrush
                : (severeWeak ? ScoreRedBgBrush : GrammarCardBg);
            Brush cardBorder = (!hasWeakWords && summary.OverallScore >= 85.0)
                ? SuccessBorderBrush
                : (severeWeak ? ScoreRedBorderBrush : GrammarCardBorder);
            Brush badgeFill = (!hasWeakWords && summary.OverallScore >= 85.0)
                ? ScoreGreenFillBrush
                : (severeWeak ? ScoreRedFillBrush : ScoreAmberFillBrush);

            var root = new Border
            {
                Background = Brushes.White,
                BorderBrush = cardBorder,
                BorderThickness = new Thickness(1.6),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 8, 0, 0)
            };

            var stack = new StackPanel();

            // 1. Header: Score circle + Grade title + Star reward + Mode/Engine badge
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var scoreBadge = new Border
            {
                Width = 68,
                Height = 68,
                CornerRadius = new CornerRadius(34),
                Background = badgeFill,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var badgeStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            string overallText = summary.OverallScore >= 99.95 ? "100" : $"{summary.OverallScore:F1}";
            badgeStack.Children.Add(new TextBlock
            {
                Text = overallText,
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -1, 0, -2)
            });
            badgeStack.Children.Add(new TextBlock
            {
                Text = "/ 100 分",
                FontSize = 10,
                Foreground = Brushes.White,
                Opacity = 0.92,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            scoreBadge.Child = badgeStack;
            Grid.SetColumn(scoreBadge, 0);
            headerGrid.Children.Add(scoreBadge);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var badgesRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };

            string gradeIcon = !hasWeakWords && summary.OverallScore >= 90 ? "🌟 "
                : (summary.IsPassing ? "✓ "
                : (severeWeak ? "✗ " : "⚠️ "));
            badgesRow.Children.Add(new Border
            {
                Background = cardBg,
                BorderBrush = cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(0, 0, 6, 3),
                Child = new TextBlock
                {
                    Text = $"{gradeIcon}{summary.GradeTitle} · {summary.OverallScore:F1} 分",
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = badgeFill
                }
            });

            if (summary.RewardStars > 0)
            {
                badgesRow.Children.Add(new Border
                {
                    Background = StarPillBgBrush,
                    BorderBrush = StarPillBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(0, 0, 6, 3),
                    Child = new TextBlock
                    {
                        Text = $"+{summary.RewardStars} ⭐",
                        FontSize = 12,
                        FontWeight = FontWeights.Bold,
                        Foreground = StarPillTextBrush
                    }
                });
            }

            string engineTag = TutorK12Helpers.FormatEngineDisplayTag(summary.EngineName);
            if (!string.IsNullOrWhiteSpace(engineTag))
            {
                badgesRow.Children.Add(new Border
                {
                    Background = EngineTagBgBrush,
                    BorderBrush = EngineTagBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(0, 0, 0, 3),
                    Child = new TextBlock
                    {
                        Text = engineTag,
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = EngineTagTextBrush
                    }
                });
            }

            titleStack.Children.Add(badgesRow);
            titleStack.Children.Add(new TextBlock
            {
                Text = $"准确度 {summary.AccuracyScore:F1} 分 · 完整度 {summary.CompletenessScore:F1} 分 · 流利度 {summary.FluencyScore:F1} 分",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = PrimaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 2)
            });
            if (hasWeakWords)
            {
                titleStack.Children.Add(new TextBlock
                {
                    Text = $"⚠️ {summary.WeakOrOmittedWordCount}/{summary.Words.Count} 个词未达标（<60分或漏读），请点下方红色词块纠正",
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ScoreRedTextBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 2)
                });
            }
            string referenceLine = (isFreeSpeaking ? "🎤 评测原句：" : "🎯 目标句：") + referenceText;
            if (!isFreeSpeaking && !string.IsNullOrWhiteSpace(asrTranscriptNote))
                referenceLine += $"（听写参考：{asrTranscriptNote} · 已按目标音素声学打分）";
            titleStack.Children.Add(new TextBlock
            {
                Text = referenceLine,
                FontSize = 11.5,
                Foreground = SecondaryTextBrush,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(titleStack, 1);
            headerGrid.Children.Add(titleStack);
            stack.Children.Add(headerGrid);

            // 2. Three dimension progress bars (Accuracy / Completeness / Fluency)
            var barsPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            barsPanel.Children.Add(BuildScoreProgressRow("准确度", summary.AccuracyScore));
            barsPanel.Children.Add(BuildScoreProgressRow("完整度", summary.CompletenessScore));
            barsPanel.Children.Add(BuildScoreProgressRow("流利度", summary.FluencyScore));
            stack.Children.Add(barsPanel);

            // 2.5. K12 A/B Listen-and-Compare Action Bar (Student Original Recording vs Slow Standard Demo)
            WrapPanel compareRow = BuildListenAndCompareActionBar(referenceText, studentAudio, new Thickness(0, 0, 0, 8));
            if (compareRow.Children.Count > 0)
                stack.Children.Add(compareRow);

            // 3. Inline phoneme articulation tip strip (updated dynamically when a word chip is clicked)
            var tipText = new TextBlock
            {
                FontSize = _largeTextMode ? 13.5 : 11.8,
                Foreground = PrimaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = _largeTextMode ? 20 : 17
            };
            var tipStrip = new Border
            {
                Background = TipStripBgBrush,
                BorderBrush = DividerBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 6, 0, 0),
                Child = tipText
            };

            string defaultTip = BuildDefaultArticulationSummaryTip(summary);
            tipText.Text = defaultTip;

            // 4. Word-level red/yellow/green clickable chips
            var wordsWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            foreach (WordPronunciationScore wordScore in summary.Words)
            {
                Button chip = CreatePronunciationWordChip(wordScore, tipText);
                wordsWrap.Children.Add(chip);
            }
            stack.Children.Add(wordsWrap);
            stack.Children.Add(tipStrip);

            root.Child = stack;
            return root;
        }

        private void RenderFallbackPronunciationBar(MessageCard card, string referenceText, AudioClip studentAudio, string statusMessage)
        {
            if (card == null || card.PronunciationPanel == null) return;
            WrapPanel compareRow = BuildListenAndCompareActionBar(referenceText, studentAudio,
                new Thickness(0, string.IsNullOrWhiteSpace(statusMessage) ? 6 : 6, 0, 0));
            bool hasTip = !string.IsNullOrWhiteSpace(statusMessage);
            if (!hasTip && compareRow.Children.Count == 0) return;

            card.PronunciationPanel.Children.Clear();
            if (hasTip)
            {
                var tipStack = new StackPanel();
                tipStack.Children.Add(new TextBlock
                {
                    Text = "🎤 发音评测提示：" + statusMessage,
                    FontSize = 11.5,
                    Foreground = SecondaryTextBrush,
                    TextWrapping = TextWrapping.Wrap
                });
                if (compareRow.Children.Count > 0)
                    tipStack.Children.Add(compareRow);

                card.PronunciationPanel.Children.Add(new Border
                {
                    Background = TipStripBgBrush,
                    BorderBrush = DividerBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 6, 0, 0),
                    Child = tipStack
                });
            }
            else
            {
                card.PronunciationPanel.Children.Add(compareRow);
            }
            if (IsConversationNearBottom())
                ConversationScrollViewer.ScrollToEnd();
        }

        private WrapPanel BuildListenAndCompareActionBar(string referenceText, AudioClip studentAudio, Thickness margin)
        {
            var compareRow = new WrapPanel { Margin = margin };
            var actionChipStyle = (Style)FindResource("BubbleActionButton");
            double iconSize = _largeTextMode ? 16 : 14;
            if (studentAudio != null)
            {
                var replayMineBtn = new Button
                {
                    Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Headphones, "听我的录音", withBadge: true, iconSize: iconSize),
                    Style = actionChipStyle,
                    Height = _largeTextMode ? 36 : 30,
                    FontSize = _largeTextMode ? 13 : 12,
                    Padding = new Thickness(7, 0, 11, 0),
                    Margin = new Thickness(0, 0, 8, 4),
                    Background = Brushes.White,
                    BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(191, 219, 254))),
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(30, 64, 175))),
                    ToolTip = "回放刚才自己的原声录音，和标准音做听辨对比"
                };
                replayMineBtn.Click += (s, e) => PlayStudentPracticeAudio(studentAudio);
                compareRow.Children.Add(replayMineBtn);
            }
            if (!string.IsNullOrWhiteSpace(referenceText))
            {
                var slowDemoBtn = new Button
                {
                    Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.StandardDemo, "听标准示范", withBadge: true, iconSize: iconSize),
                    Style = actionChipStyle,
                    Height = _largeTextMode ? 36 : 30,
                    FontSize = _largeTextMode ? 13 : 12,
                    Padding = new Thickness(7, 0, 11, 0),
                    Margin = new Thickness(0, 0, 0, 4),
                    Background = Brushes.White,
                    BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(167, 243, 208))),
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(6, 95, 70))),
                    ToolTip = "0.78x 慢速播放整句标准发音"
                };
                slowDemoBtn.Click += (s, e) =>
                {
                    if (_closing || _processingTurn || _isCalibrating || _isRestarting) return;
                    if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
                    {
                        StopTutorPlayback();
                        return;
                    }
                    SessionStatusText.Text = "正在慢速示范标准读音…";
                    StartOperation(() => SpeakReplyAsync(referenceText, _sessionId, _sessionCancellation.Token, speedOverride: 0.78f));
                };
                compareRow.Children.Add(slowDemoBtn);
            }
            return compareRow;
        }

        private static UIElement BuildScoreProgressRow(string label, double score)
        {
            double clamped = Math.Max(0.0, Math.Min(100.0, score));
            Brush fillBrush = GetScoreAccentBrush(clamped);

            var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });

            var nameText = new TextBlock
            {
                Text = label,
                FontSize = 12,
                Foreground = SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(nameText, 0);
            row.Children.Add(nameText);

            var track = new Border
            {
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = ScoreTrackBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 8, 0),
                ClipToBounds = true
            };
            var fillGrid = new Grid();
            fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, clamped), GridUnitType.Star) });
            fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 100.0 - clamped), GridUnitType.Star) });
            if (clamped > 0.5)
            {
                var fillBar = new Border
                {
                    Background = fillBrush,
                    CornerRadius = new CornerRadius(4)
                };
                Grid.SetColumn(fillBar, 0);
                fillGrid.Children.Add(fillBar);
            }
            track.Child = fillGrid;
            Grid.SetColumn(track, 1);
            row.Children.Add(track);

            var valText = new TextBlock
            {
                Text = $"{clamped:F1} 分",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = fillBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(valText, 2);
            row.Children.Add(valText);

            return row;
        }

        private Button CreatePronunciationWordChip(WordPronunciationScore wordScore, TextBlock inlineTipTarget)
        {
            Brush bg;
            Brush border;
            Brush fg;
            string subLabel;

            switch (wordScore.Status)
            {
                case PronunciationWordStatus.Good:
                    bg = SuccessBgBrush;
                    border = SuccessBorderBrush;
                    fg = SuccessTextBrush;
                    subLabel = $"{wordScore.AccuracyScore:F0}分";
                    break;
                case PronunciationWordStatus.Fair:
                    bg = MissBgBrush;
                    border = MissBorderBrush;
                    fg = MissTextBrush;
                    subLabel = $"{wordScore.AccuracyScore:F0}分";
                    break;
                case PronunciationWordStatus.Omitted:
                    bg = ScoreRedBgBrush;
                    border = ScoreRedBorderBrush;
                    fg = ScoreRedTextBrush;
                    subLabel = "0分(漏读)";
                    break;
                default:
                    bg = ScoreRedBgBrush;
                    border = ScoreRedBorderBrush;
                    fg = ScoreRedTextBrush;
                    subLabel = $"{wordScore.AccuracyScore:F0}分";
                    break;
            }

            string wordTip = BuildWordArticulationTip(wordScore);
            string ipaText = BuildWordIpaLabel(wordScore);
            var chipOuter = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var topLine = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            topLine.Children.Add(new TextBlock
            {
                Text = wordScore.Word,
                FontSize = _largeTextMode ? 16.0 : 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });
            topLine.Children.Add(new TextBlock
            {
                Text = " " + subLabel,
                FontSize = _largeTextMode ? 12.5 : 11.0,
                FontWeight = FontWeights.Bold,
                Foreground = fg,
                Opacity = 0.85,
                Margin = new Thickness(3, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            chipOuter.Children.Add(topLine);
            if (!string.IsNullOrEmpty(ipaText))
            {
                chipOuter.Children.Add(new TextBlock
                {
                    Text = ipaText,
                    FontSize = _largeTextMode ? 11.5 : 10.0,
                    Foreground = fg,
                    Opacity = 0.72,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0)
                });
            }

            var chipStyle = (Style)FindResource("BubbleActionButton");
            var btn = new Button
            {
                Content = chipOuter,
                Style = chipStyle,
                MinHeight = string.IsNullOrEmpty(ipaText) ? (_largeTextMode ? 36 : 32) : (_largeTextMode ? 46 : 40),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 6),
                Background = bg,
                BorderBrush = border,
                Foreground = fg,
                ToolTip = wordTip + "\n（点击可听 0.78x 慢速标准示范）"
            };

            btn.Click += (s, e) =>
            {
                if (inlineTipTarget != null)
                    inlineTipTarget.Text = wordTip;
                PlayPronunciationWordDemo(wordScore, wordTip);
            };
            return btn;
        }

        private static string BuildWordIpaLabel(WordPronunciationScore wordScore)
        {
            if (wordScore?.Phonemes == null || wordScore.Phonemes.Count == 0)
                return string.Empty;
            string joined = string.Concat(wordScore.Phonemes.Select(p => p.Phoneme).Where(p => !string.IsNullOrWhiteSpace(p)));
            return joined.Length > 0 ? "/" + joined + "/" : string.Empty;
        }

        private void PlayStudentPracticeAudio(AudioClip studentAudio)
        {
            if (studentAudio == null || _closing || _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;

            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }

            Guid sessionId = _sessionId;
            CancellationToken sessionToken = _sessionCancellation.Token;
            StartOperation(() => PlayStudentPracticeAudioAsync(studentAudio, sessionId, sessionToken));
        }

        private async Task PlayStudentPracticeAudioAsync(AudioClip studentAudio, Guid sessionId, CancellationToken sessionToken)
        {
            if (_closing || !IsCurrentSession(sessionId)) return;

            using (var speechCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken))
            {
                _activeSpeechCancellation = speechCts;
                _tutorReplyInProgress = true;
                _playbackInterruptedByUser = false;
                SetCaptureControlsEnabled(false);
                ApplyRecordButtonVisual(RecordButtonVisualState.TutorSpeaking);
                RecordButton.IsEnabled = true;
                SessionStatusText.Text = "🎧 正在回放你的跟读原声，点击按钮可随时停止…";
                try
                {
                    await _services.AudioPlayback.PlayAsync(studentAudio, speechCts.Token);
                    if (!_closing && IsCurrentSession(sessionId))
                    {
                        if (_playbackInterruptedByUser)
                        {
                            ApplyRecordButtonVisual(RecordButtonVisualState.EchoGuard);
                            RecordButton.IsEnabled = false;
                            try { await Task.Delay(TimeSpan.FromMilliseconds(450), _sessionCancellation.Token); }
                            catch (OperationCanceledException) { }
                            if (!_closing && IsCurrentSession(sessionId))
                                SessionStatusText.Text = "已停止回放，点击麦克风继续跟读或对话吧！";
                        }
                        else
                        {
                            SessionStatusText.Text = "🎧 回放完成，点「🐢 听标准示范」或红/黄单词做听辨对比吧！";
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (!_closing && IsCurrentSession(sessionId))
                    {
                        ApplyRecordButtonVisual(RecordButtonVisualState.EchoGuard);
                        RecordButton.IsEnabled = false;
                        try { await Task.Delay(TimeSpan.FromMilliseconds(450), _sessionCancellation.Token); }
                        catch (OperationCanceledException) { }
                        if (!_closing && IsCurrentSession(sessionId))
                            SessionStatusText.Text = "已停止回放，点击麦克风继续跟读或对话吧！";
                    }
                }
                catch (Exception ex)
                {
                    ClassroomAiLog.Error("Failed to replay student practice audio.", ex);
                    if (!_closing && IsCurrentSession(sessionId))
                        SessionStatusText.Text = "回放录音失败，可稍后重试。";
                }
                finally
                {
                    if (ReferenceEquals(_activeSpeechCancellation, speechCts))
                        _activeSpeechCancellation = null;
                    _playbackTimer.Stop();
                    _speechLevels = null;
                    _tutorReplyInProgress = false;
                    if (!_closing)
                    {
                        TutorAvatar.SetState(TutorAvatarState.Idle);
                        if (!_processingTurn && IsCurrentSession(sessionId))
                            RestoreRecordControls();
                    }
                }
            }
        }

        private void RenderPronunciationPracticeTiles(PronunciationScoreSummary summary)
        {
            PracticeWordTilesPanel.Children.Clear();
            if (summary == null || summary.Words == null) return;
            foreach (WordPronunciationScore wordScore in summary.Words)
            {
                Button tile = CreatePronunciationWordChip(wordScore, inlineTipTarget: null);
                PracticeWordTilesPanel.Children.Add(tile);
            }
        }

        private void PlayPronunciationWordDemo(WordPronunciationScore wordScore, string wordTip)
        {
            if (wordScore == null || string.IsNullOrWhiteSpace(wordScore.Word) || _closing ||
                _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;

            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }

            SessionStatusText.Text = $"🐢 慢速单词示范「{wordScore.Word}」 · {wordTip}";
            StartOperation(() => SpeakReplyAsync(wordScore.Word, _sessionId, _sessionCancellation.Token, speedOverride: 0.78f));
        }

        private static string BuildDefaultArticulationSummaryTip(PronunciationScoreSummary summary)
        {
            WordPronunciationScore weakestWord = summary.Words
                .Where(w => w.Status != PronunciationWordStatus.Good)
                .OrderBy(w => w.Status == PronunciationWordStatus.Omitted ? -1.0 : w.AccuracyScore)
                .FirstOrDefault();

            if (weakestWord == null)
            {
                WordPronunciationScore lowestGood = summary.Words
                    .OrderBy(w => w.AccuracyScore)
                    .FirstOrDefault();
                string detail = lowestGood != null ? BuildWordArticulationTip(lowestGood).Replace("💡 ", string.Empty) : string.Empty;
                return string.IsNullOrEmpty(detail)
                    ? $"💡 全部 {summary.Words.Count} 个单词均达标（均分 {summary.AccuracyScore:F1} 分）。点击任意词块可查看音素分并听慢速示范。"
                    : $"💡 全部 {summary.Words.Count} 词发音清晰（均分 {summary.AccuracyScore:F1} 分）｜{detail}";
            }

            return BuildWordArticulationTip(weakestWord) + "（点击任意词块可看该词音素分并听 0.78x 慢速示范）";
        }

        private static string BuildPhonemeScoreBreakdown(WordPronunciationScore wordScore)
        {
            if (wordScore?.Phonemes == null || wordScore.Phonemes.Count == 0)
                return string.Empty;
            var parts = wordScore.Phonemes
                .Where(p => !string.IsNullOrWhiteSpace(p.Phoneme))
                .Select(p => $"/{p.Phoneme}/ {p.Score:F0}分")
                .ToList();
            return parts.Count > 0 ? "音素分：" + string.Join(" · ", parts) : string.Empty;
        }

        private static string BuildWordArticulationTip(WordPronunciationScore wordScore)
        {
            string phonemeBreakdown = BuildPhonemeScoreBreakdown(wordScore);
            string phonemePart = string.IsNullOrEmpty(phonemeBreakdown) ? string.Empty : " ｜ " + phonemeBreakdown;

            if (wordScore.Status == PronunciationWordStatus.Omitted)
                return $"💡 「{wordScore.Word}」0 分（漏读）{phonemePart}，请跟着慢速示范完整读出来。";

            if (wordScore.Status == PronunciationWordStatus.Good)
                return $"💡 「{wordScore.Word}」{wordScore.AccuracyScore:F1} 分（发音标准）{phonemePart}";

            PhonemePronunciationScore weakest = wordScore.Phonemes
                .OrderBy(p => p.Score)
                .FirstOrDefault();

            if (weakest != null && !string.IsNullOrWhiteSpace(weakest.Tip))
                return $"💡 「{wordScore.Word}」{wordScore.AccuracyScore:F1} 分{phonemePart} ｜ 重点 /{weakest.Phoneme}/：{weakest.Tip}";

            if (weakest != null && !string.IsNullOrWhiteSpace(weakest.Phoneme))
            {
                string tip = PhonemeArticulationTips.GetTip(weakest.Phoneme);
                if (!string.IsNullOrWhiteSpace(tip))
                    return $"💡 「{wordScore.Word}」{wordScore.AccuracyScore:F1} 分{phonemePart} ｜ 重点 /{weakest.Phoneme}/：{tip}";
            }

            return $"💡 「{wordScore.Word}」{wordScore.AccuracyScore:F1} 分{phonemePart}，点击可听 0.78x 慢速标准示范。";
        }

        private static Brush GetScoreAccentBrush(double score)
        {
            if (score >= 85.0) return ScoreGreenFillBrush;
            if (score >= 60.0) return ScoreAmberFillBrush;
            return ScoreRedFillBrush;
        }
    }
}

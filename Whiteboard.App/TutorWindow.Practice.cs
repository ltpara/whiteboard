using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Onnx;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Whiteboard.App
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
            return _hasPronunciationModel
                ? "本地离线 Wav2Vec2-GOP 声学评测"
                : "未安装发音评测模型";
        }

        private void UpdatePronunciationReadinessDisplay()
        {
            if (DrawerPronunciationBackendText == null) return;
            DrawerPronunciationBackendText.Text = "当前引擎：" + GetPronunciationBackendDescription();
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
                    ? $"已保存！在线 Azure ({updated.Region}) 已启用，断网将自动回退本地模型。"
                    : "已保存！当前默认使用本地离线 Wav2Vec2-GOP 声学评测。";
                PronunciationSettingsHintText.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Failed to save Azure pronunciation settings.", ex);
                PronunciationSettingsHintText.Foreground = ScoreRedTextBrush;
                PronunciationSettingsHintText.Text = "保存失败：" + ex.Message;
                PronunciationSettingsHintText.Visibility = Visibility.Visible;
            }
        }

        private async Task<bool> ProcessPracticeAsync(string recognizedText, AudioClip audio,
            AudioQualityReport quality, string referenceText, SpeechRecognitionRequest speechRequest)
        {
            Guid sessionId = _sessionId;
            FollowAlongMatchResult matchResult = TutorK12Helpers.EvaluateFollowAlong(referenceText, recognizedText);

            MessageCard card = AddMessageCard(ClassroomRole.Student, recognizedText, editable: false, rawTranscript: null);
            card.TurnId = speechRequest.TurnId;

            PronunciationAssessmentResult assessment = null;
            if (_services.PronunciationAssessment != null)
            {
                card.StatusText.Text = "🎯 正在进行发音准确性评分…";
                SessionStatusText.Text = "🎯 正在分析音素发音准确度…";
                try
                {
                    var request = new PronunciationAssessmentRequest(
                        referenceText, audio, quality, sessionId, speechRequest.TurnId, recognizedText);
                    assessment = await _services.PronunciationAssessment.AssessAsync(
                        request, _sessionCancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    ApplicationLog.Error("Pronunciation assessment failed unexpectedly.", ex);
                    assessment = null;
                }
                if (_closing || !IsCurrentSession(sessionId)) return false;
            }

            // Case 1: Real Acoustic / Cloud Pronunciation Assessment succeeded
            if (assessment != null && assessment.Status == PronunciationAssessmentStatus.Completed &&
                assessment.ScoreSummary != null)
            {
                PronunciationScoreSummary summary = assessment.ScoreSummary;
                card.PronunciationSummary = summary;
                card.PracticeReferenceText = referenceText;
                bool passed = summary.OverallScore >= 75.0;
                int stars = summary.RewardStars;

                card.StatusText.Text = passed
                    ? $"🎯 发音评分 {summary.OverallScore:F0} 分 · {summary.GradeTitle} ✓"
                    : $"🎯 发音评分 {summary.OverallScore:F0} 分 · {summary.GradeTitle}";

                RenderPronunciationPracticeTiles(summary);
                PracticeMatchSummaryText.Text = passed
                    ? $"🎉 {summary.GradeTitle}！总分 {summary.OverallScore:F0} 分（+{stars} 能量星）"
                    : $"· 总分 {summary.OverallScore:F0} 分（点击红/黄色单词听慢速示范，再跟读一次冲刺 75+！）";

                Border scoreCard = BuildPronunciationScoreCard(summary, referenceText);
                card.FeedbackPanel.Children.Add(scoreCard);

                if (summary.OverallScore >= 90.0)
                {
                    TutorAvatar.TriggerCelebration(2400);
                    AwardEnergyStars(stars, $"🌟 {summary.GradeTitle}！总分 {summary.OverallScore:F0} 分，奖励 +{stars} 颗能量星！");
                }
                else if (summary.OverallScore >= 75.0)
                {
                    TutorAvatar.TriggerCelebration(2000);
                    AwardEnergyStars(stars, $"👍 {summary.GradeTitle}！总分 {summary.OverallScore:F0} 分，奖励 +{stars} 颗能量星！");
                }
                else if (summary.OverallScore >= 60.0)
                {
                    TutorAvatar.SetState(TutorAvatarState.Encouraging);
                    AwardEnergyStars(stars, $"💪 {summary.GradeTitle}（{summary.OverallScore:F0} 分，+{stars} 能量星）！点击红/黄色词听慢速示范再试一次吧！");
                }
                else
                {
                    TutorAvatar.SetState(TutorAvatarState.Encouraging);
                    SessionStatusText.Text = $"🔁 这次得了 {summary.OverallScore:F0} 分，点红/黄色单词听慢速示范，再练一遍一定更棒！";
                }

                ConversationScrollViewer.ScrollToEnd();
                return passed;
            }

            // Case 2: Audio rejected (silence / clipped / too short) — never fabricate a score or award stars
            if (assessment != null && assessment.Status == PronunciationAssessmentStatus.AudioRejected)
            {
                RenderPracticeWordTiles(matchResult.Words);
                card.StatusText.Text = "🎤 录音未通过音量检测";
                PracticeMatchSummaryText.Text = "· 未检测到清晰人声，请靠近麦克风重新跟读";
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                SessionStatusText.Text = assessment.StatusMessage;

                var rejectedBox = new Border
                {
                    Background = ScoreRedBgBrush,
                    BorderBrush = ScoreRedBorderBrush,
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 6, 0, 0),
                    Child = new TextBlock
                    {
                        Text = "🎤 " + assessment.StatusMessage,
                        FontSize = 12.5,
                        Foreground = ScoreRedTextBrush,
                        TextWrapping = TextWrapping.Wrap
                    }
                };
                card.FeedbackPanel.Children.Add(rejectedBox);
                ConversationScrollViewer.ScrollToEnd();
                return false;
            }

            // Case 3: Graceful fallback when pronunciation scorer model is not installed
            RenderPracticeWordTiles(matchResult.Words);
            bool fallbackPassed = matchResult.TotalCount > 0 && matchResult.MatchRatio >= 0.80;
            PracticeMatchSummaryText.Text = fallbackPassed
                ? $"🎉 识别对照匹配 {matchResult.MatchedCount}/{matchResult.TotalCount} 词（+2 能量星）"
                : $"· 识别对照匹配 {matchResult.MatchedCount}/{matchResult.TotalCount} 词（点击黄色词可听发音再试）";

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
            box.Child = stack;
            card.FeedbackPanel.Children.Add(box);

            if (fallbackPassed)
            {
                TutorAvatar.TriggerCelebration(2200);
                AwardEnergyStars(2, "🎉 跟读小挑战成功！奖励 +2 颗能量星！");
            }
            else
            {
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                SessionStatusText.Text = "很接近啦！点击顶部黄色词块听发音，再试一次吧！";
            }

            if (quality.Status == AudioQualityStatus.Usable && _services.ForcedAlignment != null)
            {
                ForcedAlignmentResult alignment = await _services.ForcedAlignment.AlignAsync(
                    new ForcedAlignmentRequest(referenceText, audio, sessionId, speechRequest.TurnId),
                    _sessionCancellation.Token);
                if (_closing || !IsCurrentSession(sessionId)) return fallbackPassed;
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

        private Border BuildPronunciationScoreCard(PronunciationScoreSummary summary, string referenceText)
        {
            Brush cardBg = summary.OverallScore >= 85.0
                ? SuccessBgBrush
                : (summary.OverallScore >= 60.0 ? GrammarCardBg : ScoreRedBgBrush);
            Brush cardBorder = summary.OverallScore >= 85.0
                ? SuccessBorderBrush
                : (summary.OverallScore >= 60.0 ? GrammarCardBorder : ScoreRedBorderBrush);
            Brush badgeFill = GetScoreAccentBrush(summary.OverallScore);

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

            // 1. Header: Score circle + Grade title + Star reward + Engine badge
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var scoreBadge = new Border
            {
                Width = 60,
                Height = 60,
                CornerRadius = new CornerRadius(30),
                Background = badgeFill,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var badgeStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            badgeStack.Children.Add(new TextBlock
            {
                Text = $"{summary.OverallScore:F0}",
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -2, 0, -3)
            });
            badgeStack.Children.Add(new TextBlock
            {
                Text = "总分",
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

            string gradeIcon = summary.OverallScore >= 90 ? "🌟 "
                : (summary.OverallScore >= 75 ? "👍 "
                : (summary.OverallScore >= 60 ? "💪 " : "🔁 "));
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
                    Text = gradeIcon + summary.GradeTitle,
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

            if (!string.IsNullOrWhiteSpace(summary.EngineName))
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
                        Text = summary.EngineName,
                        FontSize = 10.5,
                        Foreground = EngineTagTextBrush
                    }
                });
            }

            titleStack.Children.Add(badgesRow);
            titleStack.Children.Add(new TextBlock
            {
                Text = "🎯 目标句：" + referenceText,
                FontSize = 12,
                Foreground = SecondaryTextBrush,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(titleStack, 1);
            headerGrid.Children.Add(titleStack);
            stack.Children.Add(headerGrid);

            // 2. Three dimension progress bars (Accuracy / Completeness / Fluency)
            var barsPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            barsPanel.Children.Add(BuildScoreProgressRow("准确度", summary.AccuracyScore));
            barsPanel.Children.Add(BuildScoreProgressRow("完整度", summary.CompletenessScore));
            barsPanel.Children.Add(BuildScoreProgressRow("流利度", summary.FluencyScore));
            stack.Children.Add(barsPanel);

            // 3. Inline phoneme articulation tip strip (updated dynamically when a word chip is clicked)
            var tipText = new TextBlock
            {
                FontSize = 11.8,
                Foreground = PrimaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17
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

        private static UIElement BuildScoreProgressRow(string label, double score)
        {
            double clamped = Math.Max(0.0, Math.Min(100.0, score));
            Brush fillBrush = GetScoreAccentBrush(clamped);

            var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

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
                Text = $"{clamped:F0}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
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
                    subLabel = $"{wordScore.AccuracyScore:F0}";
                    break;
                case PronunciationWordStatus.Fair:
                    bg = MissBgBrush;
                    border = MissBorderBrush;
                    fg = MissTextBrush;
                    subLabel = $"{wordScore.AccuracyScore:F0}";
                    break;
                case PronunciationWordStatus.Omitted:
                    bg = ScoreRedBgBrush;
                    border = ScoreRedBorderBrush;
                    fg = ScoreRedTextBrush;
                    subLabel = "漏读";
                    break;
                default:
                    bg = ScoreRedBgBrush;
                    border = ScoreRedBorderBrush;
                    fg = ScoreRedTextBrush;
                    subLabel = $"{wordScore.AccuracyScore:F0}";
                    break;
            }

            string wordTip = BuildWordArticulationTip(wordScore);
            var chipContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            chipContent.Children.Add(new TextBlock
            {
                Text = wordScore.Word,
                FontSize = _largeTextMode ? 15.5 : 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });
            chipContent.Children.Add(new TextBlock
            {
                Text = " " + subLabel,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = fg,
                Opacity = 0.85,
                Margin = new Thickness(3, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var chipStyle = (Style)FindResource("BubbleActionButton");
            var btn = new Button
            {
                Content = chipContent,
                Style = chipStyle,
                Height = 32,
                Padding = new Thickness(10, 0, 10, 0),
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
                return "💡 所有单词发音都很清晰！点击任意单词可随时听 0.78x 慢速示范。";

            return BuildWordArticulationTip(weakestWord) + "（点击任意词块可听 0.78x 慢速示范）";
        }

        private static string BuildWordArticulationTip(WordPronunciationScore wordScore)
        {
            if (wordScore.Status == PronunciationWordStatus.Omitted)
                return $"💡 「{wordScore.Word}」漏读啦，请跟着慢速示范完整读出来。";

            if (wordScore.Status == PronunciationWordStatus.Good)
                return $"💡 「{wordScore.Word}」发音清晰标准（{wordScore.AccuracyScore:F0} 分）！";

            PhonemePronunciationScore weakest = wordScore.Phonemes
                .OrderBy(p => p.Score)
                .FirstOrDefault();

            if (weakest != null && !string.IsNullOrWhiteSpace(weakest.Tip))
                return $"💡 「{wordScore.Word}」({wordScore.AccuracyScore:F0} 分) · 重点音素 /{weakest.Phoneme}/：{weakest.Tip}";

            if (weakest != null && !string.IsNullOrWhiteSpace(weakest.Phoneme))
            {
                string tip = PhonemeArticulationTips.GetTip(weakest.Phoneme);
                if (!string.IsNullOrWhiteSpace(tip))
                    return $"💡 「{wordScore.Word}」({wordScore.AccuracyScore:F0} 分) · 重点音素 /{weakest.Phoneme}/：{tip}";
            }

            return $"💡 「{wordScore.Word}」得分 {wordScore.AccuracyScore:F0} 分，点击可听 0.78x 慢速标准示范。";
        }

        private static Brush GetScoreAccentBrush(double score)
        {
            if (score >= 85.0) return ScoreGreenFillBrush;
            if (score >= 60.0) return ScoreAmberFillBrush;
            return ScoreRedFillBrush;
        }
    }
}

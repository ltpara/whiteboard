using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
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
        internal sealed class PkChallengerScore
        {
            public string StudentName { get; }
            public double OverallScore { get; }
            public double AccuracyScore { get; }
            public double CompletenessScore { get; }
            public double FluencyScore { get; }
            public PronunciationScoreSummary Summary { get; }

            public PkChallengerScore(string studentName, PronunciationScoreSummary summary)
            {
                StudentName = string.IsNullOrWhiteSpace(studentName) ? "参赛同学" : studentName.Trim();
                Summary = summary;
                OverallScore = summary?.OverallScore ?? 0;
                AccuracyScore = summary?.AccuracyScore ?? 0;
                CompletenessScore = summary?.CompletenessScore ?? 0;
                FluencyScore = summary?.FluencyScore ?? 0;
            }
        }

        private bool _isPkModeActive;
        private string _pkReference;
        private Guid _pkRoundId;
        private readonly List<PkChallengerScore> _pkScores = new List<PkChallengerScore>();

        private void TogglePkModeButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_isPkModeActive)
            {
                ExitPkMode();
                return;
            }
            if (string.IsNullOrWhiteSpace(_practiceReference))
            {
                SessionStatusText.Text = "请先点击任意外教句子的「🎯 跟读」进入跟读模式后再开启同句 PK。";
                return;
            }
            StartPkMode();
        }

        internal void StartPkMode()
        {
            if (_closing || string.IsNullOrWhiteSpace(_practiceReference)) return;
            _pkReference = _practiceReference;
            _pkRoundId = Guid.NewGuid();
            _isPkModeActive = true;
            _pkScores.Clear();
            if (string.IsNullOrWhiteSpace(GetActiveStudentDisplayName()))
                PickNextStudentButton_Click(this, new RoutedEventArgs());
            if (TogglePkModeButton != null)
                TogglePkModeButton.Content = "🏆 PK 进行中";
            if (PkChallengeStrip != null)
                PkChallengeStrip.Visibility = Visibility.Visible;
            RenderPkScoreboard();
            SessionStatusText.Text = $"🏆 已开启多人同句 PK！第一位挑战者「{GetActiveStudentDisplayName()}」请按麦克风朗读！";
        }

        private void ExitPkMode()
        {
            _isPkModeActive = false;
            _pkReference = null;
            _pkRoundId = Guid.Empty;
            _pkScores.Clear();
            if (TogglePkModeButton != null)
                TogglePkModeButton.Content = "🏆 同句 PK";
            if (PkChallengeStrip != null)
                PkChallengeStrip.Visibility = Visibility.Collapsed;
            if (PkScoreboardPanel != null)
                PkScoreboardPanel.Children.Clear();
        }

        internal bool RecordPkAttempt(string studentName, PronunciationScoreSummary summary)
        {
            return RecordPkAttemptForReference(studentName, summary, _practiceReference);
        }

        private bool RecordPkAttemptForReference(string studentName, PronunciationScoreSummary summary, string referenceText)
        {
            return RecordPkAttemptForRound(studentName, summary, referenceText, _pkRoundId);
        }

        private bool RecordPkAttemptForRound(string studentName, PronunciationScoreSummary summary,
            string referenceText, Guid expectedRoundId)
        {
            if (!_isPkModeActive || summary == null ||
                expectedRoundId == Guid.Empty || expectedRoundId != _pkRoundId ||
                !string.Equals(_pkReference, referenceText, StringComparison.Ordinal)) return false;
            string name = string.IsNullOrWhiteSpace(studentName)
                ? $"挑战者 {_pkScores.Count + 1}"
                : studentName.Trim();

            // Keep best score if the same student retries in PK
            PkChallengerScore existing = _pkScores.FirstOrDefault(s =>
                string.Equals(s.StudentName, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                if (summary.OverallScore >= existing.OverallScore)
                {
                    _pkScores.Remove(existing);
                    _pkScores.Add(new PkChallengerScore(name, summary));
                }
            }
            else
            {
                _pkScores.Add(new PkChallengerScore(name, summary));
            }

            RenderPkScoreboard();
            SessionStatusText.Text = $"🏆 「{name}」获得 {summary.OverallScore:F0} 分！点「🎲 下一位」继续 PK，或点「🏆 颁奖」展示颁奖台！";
            return true;
        }

        private void RenderPkScoreboard()
        {
            if (PkScoreboardPanel == null) return;
            PkScoreboardPanel.Children.Clear();

            var ranked = _pkScores.OrderByDescending(s => s.OverallScore).ToList();
            if (ranked.Count == 0)
            {
                PkScoreboardPanel.Children.Add(new TextBlock
                {
                    Text = "等待第一位同学上台朗读打分…",
                    FontSize = 12,
                    Foreground = SecondaryTextBrush,
                    VerticalAlignment = VerticalAlignment.Center
                });
                return;
            }

            string[] medals = { "🥇", "🥈", "🥉" };
            for (int i = 0; i < ranked.Count; i++)
            {
                PkChallengerScore item = ranked[i];
                string prefix = i < medals.Length ? medals[i] : $"#{i + 1}";
                var pill = new Border
                {
                    Background = i == 0 ? StarPillBgBrush : Brushes.White,
                    BorderBrush = i == 0 ? StarPillBorderBrush : TutorBubbleBorder,
                    BorderThickness = new Thickness(1.2),
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(9, 3, 9, 3),
                    Margin = new Thickness(0, 0, 6, 4),
                    Child = new TextBlock
                    {
                        Text = $"{prefix} {item.StudentName}  {item.OverallScore:F0}分",
                        FontSize = 12,
                        FontWeight = i == 0 ? FontWeights.Bold : FontWeights.SemiBold,
                        Foreground = i == 0 ? StarPillTextBrush : PrimaryTextBrush
                    }
                };
                PkScoreboardPanel.Children.Add(pill);
            }
        }

        private void PkNextChallengerButton_Click(object sender, RoutedEventArgs e)
        {
            PickNextStudentButton_Click(sender, e);
        }

        private void PkFinishAndAwardButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_pkScores.Count == 0)
            {
                SessionStatusText.Text = "还没有同学完成 PK 朗读哦，先请 1–2 位同学上台打分吧！";
                return;
            }

            TutorTranscriptDocument pkDoc = BuildPkAwardDocument();
            TutorAvatar.TriggerCelebration(2600);
            var reviewWindow = new TutorClassroomReviewWindow(
                pkDoc,
                _services.InsertSummaryToWhiteboard,
                $"🏆 同句口语 PK 颁奖台 · 「{_practiceReference}」")
            {
                Owner = this
            };
            reviewWindow.ShowDialog();
            ExitPkMode();
        }

        internal TutorTranscriptDocument BuildPkAwardDocument()
        {
            var doc = new TutorTranscriptDocument
            {
                Title = "同句口语 PK 颁奖台报告",
                ScenarioLabel = string.IsNullOrWhiteSpace(_pkReference) ? "同句 PK" : _pkReference,
                TutorName = _activeTutorName,
                DifficultyLabel = _difficulty == TutorDifficultyLevel.Beginner ? "启蒙"
                    : (_difficulty == TutorDifficultyLevel.HighSchool ? "高中"
                        : (_difficulty == TutorDifficultyLevel.Advanced ? "初中" : "进阶")),
                EnergyStars = _energyStars,
                ExportedAt = DateTimeOffset.Now
            };

            foreach (PkChallengerScore item in _pkScores.OrderByDescending(s => s.OverallScore))
            {
                var turn = new TutorTranscriptTurn
                {
                    Role = "Student",
                    SpeakerLabel = $"学生 · {item.StudentName}",
                    StudentName = item.StudentName,
                    Text = _pkReference ?? string.Empty,
                    PracticeReference = _pkReference ?? string.Empty,
                    PronunciationOverallScore = item.OverallScore,
                    PronunciationAccuracyScore = item.AccuracyScore,
                    PronunciationCompletenessScore = item.CompletenessScore,
                    PronunciationFluencyScore = item.FluencyScore,
                    PronunciationEngineName = item.Summary?.EngineName ?? "本地声学评测"
                };
                if (item.Summary?.Words != null)
                {
                    foreach (WordPronunciationScore w in item.Summary.Words)
                    {
                        if (w.Status == PronunciationWordStatus.NeedsPractice || w.Status == PronunciationWordStatus.Omitted)
                            turn.PronunciationWeakWords.Add($"{w.Word}({w.AccuracyScore:F0})");
                    }
                }
                doc.Turns.Add(turn);
            }
            return doc;
        }

        // ==================== Offline Student WAV Audio Import Grading ====================

        private void ImportWavForAssessment_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _processingTurn || _tutorReplyInProgress || _isCalibrating || IsCaptureOrRecognitionBusy())
            {
                SessionStatusText.Text = "请等待当前录音、语音识别或对话处理结束后再导入音频打分。";
                return;
            }
            if (_services.PronunciationAssessment == null)
            {
                SessionStatusText.Text = "当前未启用发音评测服务。";
                return;
            }

            string reference = ResolveReferenceSentenceForOfflineGrading();
            if (string.IsNullOrWhiteSpace(reference))
            {
                SessionStatusText.Text = "请先进入跟读模式、导入课文，或进行一轮外教对话以确定目标评测句。";
                return;
            }

            var dialog = new OpenFileDialog
            {
                Title = $"导入学生 WAV 作业录音进行发音评测（可多选，目标句：{reference}）",
                Filter = "WAV 录音文件 (*.wav)|*.wav",
                Multiselect = true,
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true || dialog.FileNames.Length == 0) return;

            StartOperation(() => AssessOfflineWavFilesAsync(dialog.FileNames, reference, loadOffUiThread: true));
        }

        private string ResolveReferenceSentenceForOfflineGrading()
        {
            if (!string.IsNullOrWhiteSpace(_practiceReference))
                return _practiceReference.Trim();
            if (_lessonReaderSentences.Count > 0 && _lessonReaderIndex < _lessonReaderSentences.Count)
                return _lessonReaderSentences[_lessonReaderIndex].Trim();
            MessageCard lastTutor = _cards.LastOrDefault(c => c.Role == ClassroomRole.Tutor && !string.IsNullOrWhiteSpace(c.SourceTextBox?.Text));
            if (lastTutor != null)
                return lastTutor.SourceTextBox.Text.Trim();
            return string.Empty;
        }

        internal Task<int> AssessOfflineWavFilesAsync(string[] filePaths, string referenceText) =>
            AssessOfflineWavFilesAsync(filePaths, referenceText, loadOffUiThread: false);

        internal async Task<int> AssessOfflineWavFilesAsync(string[] filePaths, string referenceText, bool loadOffUiThread)
        {
            if (_closing || _processingTurn || _tutorReplyInProgress || _isCalibrating || _isRestarting ||
                IsCaptureOrRecognitionBusy() ||
                filePaths == null || filePaths.Length == 0 || string.IsNullOrWhiteSpace(referenceText))
                return 0;

            Guid sessionId = _sessionId;
            Guid pkRoundId = _pkRoundId;
            CancellationToken sessionToken = _sessionCancellation.Token;
            int gradedCount = 0;
            _processingTurn = true;
            SetCaptureControlsEnabled(false);
            RecordButton.IsEnabled = false;
            CalibrateButton.IsEnabled = false;
            ApplyRecordButtonVisual(RecordButtonVisualState.Busy);
            SessionStatusText.Text = $"🎵 正在批量评测 {filePaths.Length} 份离线 WAV 录音…";

            try
            {
                foreach (string path in filePaths)
                {
                    if (_closing || !IsCurrentSession(sessionId)) break;
                    string studentName = Path.GetFileNameWithoutExtension(path);
                    try
                    {
                        AudioClip clip = loadOffUiThread
                            ? await Task.Run(() => WavAudioClipLoader.LoadFromFile(path), sessionToken)
                            : WavAudioClipLoader.LoadFromFile(path);
                        if (_closing || !IsCurrentSession(sessionId)) break;
                        AudioQualityReport quality = AudioQualityAnalyzer.Analyze(clip, null);

                        string recognizedText = string.Empty;
                        if (HasAnySpeechModel && _services.SpeechRecognition != null)
                        {
                            try
                            {
                                SpeechRecognitionResult asr = await _services.SpeechRecognition.TranscribeAsync(
                                    new SpeechRecognitionRequest(clip, SpeechLanguage.English, sessionId, Guid.NewGuid(), 1),
                                    sessionToken);
                                recognizedText = (asr?.Text ?? string.Empty).Trim();
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch
                            {
                            }
                        }
                        if (_closing || !IsCurrentSession(sessionId)) break;

                        var request = new PronunciationAssessmentRequest(
                            referenceText, clip, quality, sessionId, Guid.NewGuid(), recognizedText, _difficulty);
                        PronunciationAssessmentResult assessment = await _services.PronunciationAssessment.AssessAsync(
                            request, sessionToken);
                        if (_closing || !IsCurrentSession(sessionId)) break;

                        string prevStudent = ActiveStudentTextBox?.Text;
                        if (ActiveStudentTextBox != null) ActiveStudentTextBox.Text = studentName;
                        MessageCard card = AddMessageCard(ClassroomRole.Student,
                            string.IsNullOrWhiteSpace(recognizedText) ? $"[离线作业录音：{Path.GetFileName(path)}]" : recognizedText,
                            editable: false, rawTranscript: null, SpeechLanguage.English);
                        if (ActiveStudentTextBox != null) ActiveStudentTextBox.Text = prevStudent;

                        card.StudentName = studentName;
                        card.PracticeReferenceText = referenceText;
                        card.RecordedPracticeAudio = clip;
                        TrimOldPracticeAudioClips();

                        if (assessment.Status == PronunciationAssessmentStatus.Completed && assessment.ScoreSummary != null)
                        {
                            card.PronunciationSummary = assessment.ScoreSummary;
                            card.StatusText.Text = $"🎵 离线作业评分 {assessment.ScoreSummary.OverallScore:F0} 分 · {assessment.ScoreSummary.GradeTitle}";
                            card.FeedbackPanel.Children.Add(BuildPronunciationScoreCard(assessment.ScoreSummary, referenceText, clip));
                            RecordPkAttemptForRound(studentName, assessment.ScoreSummary, referenceText, pkRoundId);
                            gradedCount++;
                        }
                        else
                        {
                            card.StatusText.Text = "🎵 音频未通过评分";
                            card.FeedbackPanel.Children.Add(new TextBlock
                            {
                                Text = assessment.StatusMessage,
                                FontSize = 12,
                                Foreground = ScoreRedTextBrush,
                                TextWrapping = TextWrapping.Wrap,
                                Margin = new Thickness(0, 4, 0, 0)
                            });
                            WrapPanel fallbackActions = BuildListenAndCompareActionBar(referenceText, clip, new Thickness(0, 6, 0, 0));
                            if (fallbackActions.Children.Count > 0)
                                card.FeedbackPanel.Children.Add(fallbackActions);
                        }
                    }
                    catch (OperationCanceledException) when (!IsCurrentSession(sessionId))
                    {
                        break;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        ClassroomAiLog.Error($"Offline WAV grading failed for '{path}'.", ex);
                    }
                }

                if (!_closing && IsCurrentSession(sessionId))
                {
                    ConversationScrollViewer.ScrollToEnd();
                    SessionStatusText.Text = gradedCount > 0
                        ? $"✅ 离线录音评测完成（成功 {gradedCount}/{filePaths.Length} 份），点击「📄 记录 → 本课学情复盘」可查看排行榜！"
                        : "未完成有效评分，请确认 WAV 文件包含清晰英文人声且已安装发音模型。";
                }

                return gradedCount;
            }
            finally
            {
                _processingTurn = false;
                if (!_closing && IsCurrentSession(sessionId))
                    RestoreRecordControls();
            }
        }
    }
}

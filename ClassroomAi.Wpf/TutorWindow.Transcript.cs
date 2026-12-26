using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Safety;
using ClassroomAi.Core.Speech;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ClassroomAi.Wpf
{
    public partial class TutorWindow
    {
        private readonly Random _studentPickerRandom = new Random();
        private readonly List<string> _lessonReaderSentences = new List<string>();
        private int _lessonReaderIndex;
        private int _fallbackStudentSlotIndex;

        private string GetActiveStudentDisplayName()
        {
            return (ActiveStudentTextBox?.Text ?? string.Empty).Trim();
        }

        private void PickNextStudentButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            IReadOnlyList<string> roster = _services.GetClassRosterNames != null
                ? _services.GetClassRosterNames()
                : Array.Empty<string>();
            string current = GetActiveStudentDisplayName();
            string picked;
            if (roster != null && roster.Count > 0)
            {
                if (roster.Count == 1)
                {
                    picked = roster[0];
                }
                else
                {
                    var candidates = roster.Where(n => !string.Equals(n, current, StringComparison.Ordinal)).ToList();
                    picked = candidates.Count > 0
                        ? candidates[_studentPickerRandom.Next(candidates.Count)]
                        : roster[_studentPickerRandom.Next(roster.Count)];
                }
            }
            else
            {
                _fallbackStudentSlotIndex = (_fallbackStudentSlotIndex % 6) + 1;
                picked = $"{_fallbackStudentSlotIndex}号同学";
            }

            ActiveStudentTextBox.Text = picked;
            StudentRoleRadio.IsChecked = true;
            SessionStatusText.Text = $"🎲 请「{picked}」上台与 {_activeTutorName} 对话或跟读打分！";
        }

        internal void StartLessonReaderMode(IEnumerable<string> sentences)
        {
            _lessonReaderSentences.Clear();
            if (sentences != null)
            {
                foreach (string s in sentences)
                {
                    string cleaned = (s ?? string.Empty).Trim();
                    if (cleaned.Length > 0) _lessonReaderSentences.Add(cleaned);
                }
            }
            if (_lessonReaderSentences.Count == 0)
            {
                if (LessonReaderBanner != null) LessonReaderBanner.Visibility = Visibility.Collapsed;
                return;
            }
            _lessonReaderIndex = 0;
            UpdateLessonReaderDisplay();
            if (LessonReaderBanner != null) LessonReaderBanner.Visibility = Visibility.Visible;
        }

        private void UpdateLessonReaderDisplay()
        {
            if (_lessonReaderSentences.Count == 0 || LessonReaderSentenceText == null) return;
            _lessonReaderIndex = Math.Max(0, Math.Min(_lessonReaderSentences.Count - 1, _lessonReaderIndex));
            LessonReaderProgressText.Text = $"· 第 {_lessonReaderIndex + 1} / {_lessonReaderSentences.Count} 句";
            LessonReaderSentenceText.Text = _lessonReaderSentences[_lessonReaderIndex];
            LessonReaderSentenceText.FontSize = _largeTextMode ? 21 : 17;
            LessonPrevButton.IsEnabled = _lessonReaderIndex > 0;
            LessonNextButton.IsEnabled = _lessonReaderIndex < _lessonReaderSentences.Count - 1;
        }

        private void LessonPrevButton_Click(object sender, RoutedEventArgs e)
        {
            if (_lessonReaderIndex <= 0) return;
            _lessonReaderIndex--;
            UpdateLessonReaderDisplay();
        }

        private void LessonNextButton_Click(object sender, RoutedEventArgs e)
        {
            if (_lessonReaderIndex >= _lessonReaderSentences.Count - 1) return;
            _lessonReaderIndex++;
            UpdateLessonReaderDisplay();
        }

        private void LessonReadSlowButton_Click(object sender, RoutedEventArgs e)
        {
            if (_lessonReaderSentences.Count == 0 || _closing || _processingTurn || _isCalibrating || _isRestarting)
                return;
            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            string sentence = _lessonReaderSentences[_lessonReaderIndex];
            SessionStatusText.Text = $"🐢 课文慢速领读（第 {_lessonReaderIndex + 1}/{_lessonReaderSentences.Count} 句）";
            StartOperation(() => SpeakReplyAsync(sentence, _sessionId, _sessionCancellation.Token, speedOverride: 0.80f));
        }

        private void LessonPracticeCurrentButton_Click(object sender, RoutedEventArgs e)
        {
            if (_lessonReaderSentences.Count == 0 || _closing || _processingTurn || _tutorReplyInProgress || _isCalibrating)
                return;
            EnterPracticeMode(_lessonReaderSentences[_lessonReaderIndex]);
        }

        private void LessonExitButton_Click(object sender, RoutedEventArgs e)
        {
            ClearLessonReaderMode();
            SessionStatusText.Text = "已退出课文逐句领读模式。";
        }

        private void ClearLessonReaderMode()
        {
            _lessonReaderSentences.Clear();
            _lessonReaderIndex = 0;
            if (LessonReaderBanner != null) LessonReaderBanner.Visibility = Visibility.Collapsed;
        }

        private void TranscriptMenuButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            var menu = new ContextMenu();

            var reviewItem = new MenuItem { Header = "📊 本课学情复盘与错题本…" };
            reviewItem.Click += ShowClassroomReview_Click;
            reviewItem.IsEnabled = _cards.Count > 0;
            menu.Items.Add(reviewItem);

            var exportItem = new MenuItem { Header = "💾 导出课堂记录（Word .docx / .txt / .json / .md）…" };
            exportItem.Click += ExportTranscript_Click;
            exportItem.IsEnabled = _cards.Count > 0;
            menu.Items.Add(exportItem);

            var worksheetItem = new MenuItem { Header = "📝 导出可打印课后巩固练习单（Word .docx）…" };
            worksheetItem.Click += ExportWorksheet_Click;
            worksheetItem.IsEnabled = _cards.Count > 0;
            menu.Items.Add(worksheetItem);

            menu.Items.Add(new Separator());

            var importItem = new MenuItem { Header = "📂 导入记录或英语教案素材（.docx / .txt / .json）…" };
            importItem.Click += ImportTranscript_Click;
            menu.Items.Add(importItem);

            var sampleMenu = new MenuItem { Header = "📚 加载内置 K12 示范教案（3 套）" };
            IReadOnlyList<SampleLessonDescriptor> samples = SampleLessonCatalog.EnsureAndListLessons();
            foreach (SampleLessonDescriptor sample in samples)
            {
                SampleLessonDescriptor captured = sample;
                var sub = new MenuItem
                {
                    Header = captured.DisplayTitle
                };
                sub.Click += (s, args) => LoadSampleLesson(captured);
                sampleMenu.Items.Add(sub);
            }
            menu.Items.Add(sampleMenu);

            var wavGradeItem = new MenuItem { Header = "🎵 导入学生 WAV 录音批量打分…" };
            wavGradeItem.Click += ImportWavForAssessment_Click;
            menu.Items.Add(wavGradeItem);

            if (_services.InsertSummaryToWhiteboard != null)
            {
                menu.Items.Add(new Separator());
                var pinItem = new MenuItem { Header = "📌 汇总重点对话到白板页" };
                pinItem.Click += PinSummaryToBoard_Click;
                pinItem.IsEnabled = _cards.Count > 0;
                menu.Items.Add(pinItem);
            }

            menu.Items.Add(new Separator());
            var preflightItem = new MenuItem { Header = "🩺 一键课堂体检（麦克风 / 模型 / 网络 / OCR）…" };
            preflightItem.Click += OpenPreflightCheck_Click;
            menu.Items.Add(preflightItem);

            if (sender is Button btn)
            {
                menu.PlacementTarget = btn;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            }
            menu.IsOpen = true;
        }

        private void ShowClassroomReview_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_cards.Count == 0)
            {
                SessionStatusText.Text = "本节课还没有对话记录，开始对话后可查看学情复盘。";
                return;
            }

            TutorTranscriptDocument doc = BuildTranscriptDocument();
            var reviewWindow = new TutorClassroomReviewWindow(doc, _services.InsertSummaryToWhiteboard)
            {
                Owner = this
            };
            reviewWindow.ShowDialog();
        }

        internal static string BuildClassroomReviewSummaryText(TutorTranscriptDocument doc)
        {
            var sb = new System.Text.StringBuilder();
            string avgScore = doc.AveragePronunciationScore.HasValue ? $"{doc.AveragePronunciationScore.Value:F1} 分" : "暂无跟读评分";
            sb.AppendLine($"场景：{doc.ScenarioLabel}　|　难度：{doc.DifficultyLabel}　|　外教：{doc.TutorName}");
            sb.AppendLine($"总互动：{doc.Turns.Count} 轮　|　能量星：{doc.EnergyStars} ⭐　|　平均发音分：{avgScore}");
            sb.AppendLine();

            List<TutorStudentAnalytics> students = doc.BuildStudentLeaderboard();
            if (students.Count > 0)
            {
                sb.AppendLine("【分学生课堂表现】");
                foreach (TutorStudentAnalytics s in students)
                {
                    string scoreStr = s.AveragePronunciationScore.HasValue ? $"平均发音 {s.AveragePronunciationScore.Value:F1} 分" : "自由对话";
                    sb.AppendLine($"• {s.StudentName}：发言 {s.TurnCount} 轮｜{scoreStr}｜语法润色 {s.GrammarMistakeCount} 处");
                }
                sb.AppendLine();
            }

            Dictionary<string, int> cats = doc.BuildGrammarCategoryCounts();
            if (cats.Count > 0)
            {
                sb.AppendLine("【高频语法考点分布】");
                sb.AppendLine(string.Join("　|　", cats.OrderByDescending(k => k.Value).Select(k => $"{k.Key}：{k.Value} 次")));
                sb.AppendLine();
            }

            List<string> weakWords = doc.CollectAllWeakWords();
            if (weakWords.Count > 0)
            {
                sb.AppendLine("【本课发音薄弱词汇总】");
                sb.AppendLine(string.Join("、", weakWords.Take(12)));
                sb.AppendLine();
            }

            sb.AppendLine("提示：点击「📄 记录 → 导出可打印课后巩固练习单」可一键生成带参考答案页的 Word (.docx) 作业纸！");
            return sb.ToString();
        }

        private void ExportWorksheet_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_cards.Count == 0)
            {
                SessionStatusText.Text = "当前还没有可生成巩固练习单的课堂内容。";
                return;
            }

            TutorTranscriptDocument doc = BuildTranscriptDocument();
            string safeScenario = SanitizeFileNameSegment(doc.ScenarioLabel);
            var dialog = new SaveFileDialog
            {
                Title = "导出可打印课后巩固练习单（Word .docx）",
                FileName = $"英语课后巩固练习单_{safeScenario}_{DateTime.Now:yyyyMMdd}.docx",
                DefaultExt = ".docx",
                Filter = "Word 练习单 (*.docx)|*.docx"
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                TutorTranscriptCodec.ExportPrintableWorksheetDocx(doc, dialog.FileName);
                SessionStatusText.Text = $"📝 已生成可打印课后巩固练习单：{Path.GetFileName(dialog.FileName)}";
            }
            catch (Exception ex)
            {
                ClassroomAiLog.Error("Failed to export printable K12 worksheet.", ex);
                SessionStatusText.Text = "导出练习单失败：" + ex.Message;
                MessageBox.Show(this, "导出练习单失败：" + ex.Message, "导出失败",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ExportTranscript_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_cards.Count == 0)
            {
                SessionStatusText.Text = "当前还没有可导出的课堂对话记录。";
                return;
            }

            TutorTranscriptDocument doc = BuildTranscriptDocument();
            string safeScenario = SanitizeFileNameSegment(doc.ScenarioLabel);
            var dialog = new SaveFileDialog
            {
                Title = "导出 AI 英语外教课堂记录（默认 Word .docx）",
                FileName = $"AI英语外教记录_{safeScenario}_{DateTime.Now:yyyyMMdd_HHmm}.docx",
                DefaultExt = ".docx",
                Filter = "Word 教案与报告 (*.docx)|*.docx|纯文本记录 (*.txt)|*.txt|结构化归档 (*.json)|*.json|Markdown 文档 (*.md)|*.md",
                FilterIndex = 1
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                TutorTranscriptCodec.ExportToFile(doc, dialog.FileName);
                SessionStatusText.Text = $"✅ 已导出课堂记录：{Path.GetFileName(dialog.FileName)}";
            }
            catch (Exception ex)
            {
                ClassroomAiLog.Error("Failed to export tutor classroom transcript.", ex);
                SessionStatusText.Text = "导出失败：" + ex.Message;
                MessageBox.Show(this, "导出课堂记录失败：" + ex.Message, "导出失败",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ImportTranscript_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _processingTurn || _tutorReplyInProgress || _isCalibrating || IsCaptureOrRecognitionBusy())
            {
                SessionStatusText.Text = "请等待当前录音、语音识别或对话处理结束后再导入记录。";
                return;
            }

            var dialog = new OpenFileDialog
            {
                Title = "导入课堂记录或英语教案素材（支持 .docx / .txt / .json）",
                Filter = "支持的文档 (*.docx;*.txt;*.json;*.md)|*.docx;*.txt;*.json;*.md|Word 文档 (*.docx)|*.docx|纯文本 (*.txt)|*.txt|结构化归档 (*.json)|*.json|Markdown (*.md)|*.md",
                CheckFileExists = true
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                TutorTranscriptDocument imported = TutorTranscriptCodec.ImportFromFile(dialog.FileName);
                int filteredCount = imported.Turns.Count(HasSensitiveTranscriptContent);
                int count = LoadImportedTranscript(imported);
                if (count == 0)
                {
                    SessionStatusText.Text = filteredCount > 0
                        ? $"🛡️ 记录中有 {filteredCount} 条含课堂不适宜内容，已全部跳过。"
                        : "未在所选文件中识别到可导入的英文对话或句子内容。";
                    return;
                }

                string filteredNotice = filteredCount > 0
                    ? $"（另跳过 {filteredCount} 条含课堂不适宜内容的记录）"
                    : string.Empty;
                SessionStatusText.Text = imported.ImportedAsLessonMaterial
                    ? $"📂 已导入英语教案素材（共 {count} 句）：点击任意句子可「🔊 朗读」或「🎯 跟读打分」！{filteredNotice}"
                    : $"📂 已恢复课堂对话档案（共 {count} 轮），可继续对话或点任意句子跟读！{filteredNotice}";
            }
            catch (Exception ex)
            {
                ClassroomAiLog.Error("Failed to import tutor transcript or lesson material.", ex);
                SessionStatusText.Text = "导入失败：" + ex.Message;
                MessageBox.Show(this, "导入失败：" + ex.Message, "导入失败",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void LoadSampleLessonButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            int index = 0;
            if (sender is FrameworkElement fe && fe.Tag != null)
                int.TryParse(fe.Tag.ToString(), out index);
            IReadOnlyList<SampleLessonDescriptor> lessons = SampleLessonCatalog.EnsureAndListLessons();
            if (lessons.Count == 0) return;
            SampleLessonDescriptor descriptor = lessons[Math.Max(0, Math.Min(lessons.Count - 1, index))];
            if (LoadSampleLesson(descriptor) && SettingsOverlay != null)
                SettingsOverlay.Visibility = Visibility.Collapsed;
        }

        internal bool LoadSampleLesson(SampleLessonDescriptor descriptor)
        {
            if (descriptor == null || _closing || _processingTurn || _tutorReplyInProgress || _isCalibrating)
            {
                SessionStatusText.Text = "请等待当前语音或对话结束后再加载示范教案。";
                return false;
            }

            // Automatically match grade-level difficulty (speed 0.85x / 0.95x / 1.00x / 1.05x + bilingual hints)
            if (descriptor.RecommendedDifficulty == TutorDifficultyLevel.Beginner && DifficultyBeginnerRadio != null)
                DifficultyBeginnerRadio.IsChecked = true;
            else if (descriptor.RecommendedDifficulty == TutorDifficultyLevel.HighSchool && DifficultyHighSchoolRadio != null)
                DifficultyHighSchoolRadio.IsChecked = true;
            else if (descriptor.RecommendedDifficulty == TutorDifficultyLevel.Advanced && DifficultyAdvancedRadio != null)
                DifficultyAdvancedRadio.IsChecked = true;
            else if (DifficultyIntermediateRadio != null)
                DifficultyIntermediateRadio.IsChecked = true;

            TutorTranscriptDocument doc = SampleLessonCatalog.BuildLessonDocument(descriptor);
            int count = LoadImportedTranscript(doc);
            if (count <= 0) return false;

            string firstSentence = doc.Turns.Count > 0 ? doc.Turns[0].Text : string.Empty;
            UpdateStageSubtitle($"📚 {descriptor.DisplayTitle}", firstSentence,
                "已自动匹配适龄语速并开启「课文逐句领读栏」，可直接慢速领读或点任意句子跟读打分");
            SessionStatusText.Text = $"📚 已加载内置示范教案「{descriptor.DisplayTitle}」（共 {count} 句）：可逐句慢速领读或跟读打分！";
            return true;
        }

        private void PinSummaryToBoard_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _services.InsertSummaryToWhiteboard == null) return;
            if (_cards.Count == 0)
            {
                SessionStatusText.Text = "当前还没有可汇总到白板的对话内容。";
                return;
            }

            try
            {
                TutorTranscriptDocument doc = BuildTranscriptDocument();
                _services.InsertSummaryToWhiteboard(doc);
                SessionStatusText.Text = "📌 已将本轮外教重点对话与学情汇总插入当前白板页！";
            }
            catch (Exception ex)
            {
                ClassroomAiLog.Error("Failed to insert tutor summary to whiteboard.", ex);
                SessionStatusText.Text = "汇总到白板失败：" + ex.Message;
            }
        }

        internal TutorTranscriptDocument BuildTranscriptDocument()
        {
            ScenarioOption scenario = ScenarioSelector?.SelectedItem as ScenarioOption;
            string difficultyLabel = _difficulty == TutorDifficultyLevel.Beginner
                ? "启蒙（1-3年级）"
                : (_difficulty == TutorDifficultyLevel.HighSchool
                    ? "高中（10-12年级）"
                    : (_difficulty == TutorDifficultyLevel.Advanced ? "初中（7-9年级）" : "进阶（4-6年级）"));

            var doc = new TutorTranscriptDocument
            {
                Title = "AI 英语外教课堂互动与评测记录",
                ScenarioLabel = scenario?.Label ?? "自由对话",
                Topic = CurrentTopic ?? string.Empty,
                TutorName = _activeTutorName,
                DifficultyLabel = difficultyLabel,
                EnergyStars = _energyStars,
                ExportedAt = DateTimeOffset.Now
            };

            foreach (MessageCard card in _cards)
            {
                string text = (card.SourceTextBox?.Text ?? string.Empty).Trim();
                if (text.Length == 0) continue;

                string speakerLabel = card.Role == ClassroomRole.Student
                    ? (string.IsNullOrWhiteSpace(card.StudentName) ? "学生" : $"学生 · {card.StudentName}")
                    : (card.Role == ClassroomRole.Teacher ? "教师" : $"外教 {_activeTutorName}");

                var turn = new TutorTranscriptTurn
                {
                    Role = card.Role.ToString(),
                    SpeakerLabel = speakerLabel,
                    StudentName = card.StudentName ?? string.Empty,
                    Timestamp = card.Timestamp,
                    Text = text,
                    Translation = (card.TranslationText?.Text ?? string.Empty).Trim(),
                    PracticeReference = card.PracticeReferenceText ?? string.Empty
                };

                if (card.GrammarResult != null && card.GrammarResult.Corrections.Count > 0)
                {
                    turn.GrammarCorrectedText = card.GrammarResult.CorrectedText ?? string.Empty;
                    foreach (GrammarCorrection c in card.GrammarResult.Corrections)
                    {
                        turn.GrammarCorrections.Add(new TutorTranscriptGrammarItem
                        {
                            Original = c.OriginalFragment,
                            Suggestion = c.SuggestedFragment,
                            Category = c.Category,
                            Explanation = c.Explanation
                        });
                    }
                }

                if (card.PronunciationSummary != null)
                {
                    PronunciationScoreSummary p = card.PronunciationSummary;
                    turn.PronunciationOverallScore = p.OverallScore;
                    turn.PronunciationAccuracyScore = p.AccuracyScore;
                    turn.PronunciationCompletenessScore = p.CompletenessScore;
                    turn.PronunciationFluencyScore = p.FluencyScore;
                    turn.PronunciationEngineName = p.EngineName;
                    foreach (WordPronunciationScore w in p.Words)
                    {
                        var serializedWord = new TutorTranscriptWordScore
                        {
                            Word = w.Word,
                            AccuracyScore = w.AccuracyScore,
                            Status = w.Status.ToString()
                        };
                        if (w.Phonemes != null)
                        {
                            foreach (PhonemePronunciationScore ph in w.Phonemes)
                            {
                                serializedWord.Phonemes.Add(new TutorTranscriptPhonemeScore
                                {
                                    Phoneme = ph.Phoneme,
                                    Score = ph.Score,
                                    Tip = ph.Tip
                                });
                            }
                        }
                        turn.PronunciationWords.Add(serializedWord);

                        if (w.Status == PronunciationWordStatus.NeedsPractice || w.Status == PronunciationWordStatus.Omitted)
                        {
                            turn.PronunciationWeakWords.Add(w.Status == PronunciationWordStatus.Omitted
                                ? $"{w.Word}(漏读)"
                                : $"{w.Word}({w.AccuracyScore:F0})");
                        }
                    }
                }

                doc.Turns.Add(turn);
            }

            return doc;
        }

        internal int LoadImportedTranscript(TutorTranscriptDocument imported)
        {
            if (imported == null || imported.Turns == null || imported.Turns.Count == 0)
                return 0;

            var safeTurns = imported.Turns
                .Where(turn => turn != null && !HasSensitiveTranscriptContent(turn) &&
                    !string.IsNullOrWhiteSpace(turn.Text))
                .ToList();
            if (safeTurns.Count == 0)
                return 0;

            DismissPendingVoiceReview(null);
            ExitPracticeMode();
            ClearLessonReaderMode();
            try { _replyHintCancellation?.Cancel(); }
            catch (ObjectDisposedException) { }
            _replyHintCancellation = null;
            try { _translationToggleCancellation?.Cancel(); }
            catch (ObjectDisposedException) { }
            _translationToggleCancellation = null;
            foreach (MessageCard existingCard in _cards)
            {
                try { existingCard.TranslationCancellation?.Cancel(); }
                catch (ObjectDisposedException) { }
                CancelCardGrammarReview(existingCard);
            }
            _sessionId = Guid.NewGuid();
            _history.Clear();
            _cards.Clear();
            ConversationPanel.Children.Clear();

            if (!imported.ImportedAsLessonMaterial)
            {
                _energyStars = Math.Max(0, imported.EnergyStars);
                UpdateEnergyStarDisplay();
            }

            int added = 0;
            foreach (TutorTranscriptTurn turn in safeTurns)
            {
                string text = (turn.Text ?? string.Empty).Trim();

                ClassroomRole role = turn.ParseClassroomRole();
                MessageCard card = AddMessageCardWithStudent(role, text, editable: role != ClassroomRole.Tutor,
                    rawTranscript: null, SpeechLanguage.English, turn.StudentName ?? string.Empty);
                card.Timestamp = turn.Timestamp;
                card.PracticeReferenceText = turn.PracticeReference;

                if (role == ClassroomRole.Tutor)
                {
                    PopulateClickableEnglishWords(card, text);
                    card.StatusText.Text = imported.ImportedAsLessonMaterial
                        ? "📂 导入教案示范 · 点词可听音 / 点「🎯 跟读」评测"
                        : "📂 已导入对话记录";
                }
                else
                {
                    card.StatusText.Text = turn.PronunciationOverallScore.HasValue
                        ? $"🎯 发音评分 {turn.PronunciationOverallScore.Value:F0} 分（已导入）"
                        : "📂 已导入记录";
                }

                if (!string.IsNullOrWhiteSpace(turn.Translation))
                {
                    card.TranslationText.Text = turn.Translation;
                    card.TranslationStatusText.Text = "双语译文";
                    card.TranslationExpanded = true;
                    card.TranslationPanel.Visibility = ShowTranslationsCheckBox.IsChecked == true
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                }

                // Restore pronunciation score card (including word-level red/yellow/green chips & phoneme tips)
                if (turn.PronunciationOverallScore.HasValue)
                {
                    var restoredWords = new List<WordPronunciationScore>();
                    if (turn.PronunciationWords != null)
                    {
                        foreach (TutorTranscriptWordScore sw in turn.PronunciationWords)
                        {
                            if (!Enum.TryParse(sw.Status, true, out PronunciationWordStatus parsedStatus))
                                parsedStatus = WordPronunciationScore.ClassifyScore(sw.AccuracyScore);
                            var phonemes = new List<PhonemePronunciationScore>();
                            if (sw.Phonemes != null)
                            {
                                foreach (TutorTranscriptPhonemeScore sp in sw.Phonemes)
                                    phonemes.Add(new PhonemePronunciationScore(sp.Phoneme, sp.Score, sp.Tip));
                            }
                            restoredWords.Add(new WordPronunciationScore(
                                sw.Word, sw.AccuracyScore, TimeSpan.Zero, TimeSpan.Zero, parsedStatus, phonemes));
                        }
                    }
                    var summary = new PronunciationScoreSummary(
                        turn.PronunciationOverallScore.Value,
                        turn.PronunciationAccuracyScore ?? turn.PronunciationOverallScore.Value,
                        turn.PronunciationCompletenessScore ?? 100.0,
                        turn.PronunciationFluencyScore ?? turn.PronunciationOverallScore.Value,
                        string.IsNullOrWhiteSpace(turn.PronunciationEngineName) ? "已归档评测" : turn.PronunciationEngineName,
                        restoredWords);
                    card.PronunciationSummary = summary;
                    card.FeedbackPanel.Children.Add(BuildPronunciationScoreCard(
                        summary, string.IsNullOrWhiteSpace(turn.PracticeReference) ? text : turn.PracticeReference));
                }

                // Restore grammar corrections summary if present
                if (turn.GrammarCorrections != null && turn.GrammarCorrections.Count > 0)
                {
                    var restoredCorrections = new List<GrammarCorrection>();
                    foreach (TutorTranscriptGrammarItem g in turn.GrammarCorrections)
                    {
                        GrammarCorrection located = GrammarCorrectionValidator.LocateAndNormalize(
                            text, 0, Math.Min(text.Length, Math.Max(1, g.Original?.Length ?? 1)),
                            g.Original, g.Suggestion, g.Category, g.Explanation);
                        if (located != null) restoredCorrections.Add(located);
                    }
                    if (restoredCorrections.Count > 0)
                    {
                        card.GrammarResult = new GrammarFeedbackResult(
                            new GrammarFeedbackRequest(text, string.Empty),
                            restoredCorrections,
                            string.IsNullOrWhiteSpace(turn.GrammarCorrectedText) ? text : turn.GrammarCorrectedText,
                            TimeSpan.Zero);
                    }

                    var grammarNote = new Border
                    {
                        Background = ErrorCardBg,
                        BorderBrush = ErrorCardBorder,
                        BorderThickness = new Thickness(3.5, 1.2, 1.2, 1.2),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(10, 7, 10, 7),
                        Margin = new Thickness(0, 6, 0, 0),
                        Child = new TextBlock
                        {
                            Text = "❌ 语法纠错：" + string.Join("；", turn.GrammarCorrections.Select(g => $"错在「{g.Original}」→ 应改为「{g.Suggestion}」")) +
                                (string.IsNullOrWhiteSpace(turn.GrammarCorrectedText) ? string.Empty : $"（正确说法：{turn.GrammarCorrectedText}）"),
                            FontSize = 12,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = ErrorTitleBrush,
                            TextWrapping = TextWrapping.Wrap
                        }
                    };
                    card.FeedbackPanel.Children.Add(grammarNote);
                }

                _history.Add(new ConversationHistoryEntry(card.TurnId, role, text, turn.Timestamp));
                added++;
            }

            if (added > 0)
            {
                TutorTranscriptTurn lastTutor = safeTurns.LastOrDefault(t => t.ParseClassroomRole() == ClassroomRole.Tutor);
                if (lastTutor != null)
                    UpdateReplyHintChips(lastTutor.Text);
                if (imported.ImportedAsLessonMaterial)
                    StartLessonReaderMode(safeTurns.Select(t => (t.Text ?? string.Empty).Trim()));
                ConversationScrollViewer.ScrollToEnd();
            }

            return added;
        }

        private static bool HasSensitiveTranscriptContent(TutorTranscriptTurn turn)
        {
            if (turn == null) return true;

            string[] textFields =
            {
                turn.Role, turn.SpeakerLabel, turn.StudentName, turn.Text, turn.Translation,
                turn.GrammarCorrectedText, turn.PracticeReference, turn.PronunciationEngineName
            };
            if (textFields.Any(K12ContentGuard.ContainsSensitiveContent)) return true;

            if (turn.GrammarCorrections != null)
            {
                foreach (TutorTranscriptGrammarItem correction in turn.GrammarCorrections)
                {
                    if (correction == null ||
                        K12ContentGuard.ContainsSensitiveContent(correction.Original) ||
                        K12ContentGuard.ContainsSensitiveContent(correction.Suggestion) ||
                        K12ContentGuard.ContainsSensitiveContent(correction.Category) ||
                        K12ContentGuard.ContainsSensitiveContent(correction.Explanation))
                        return true;
                }
            }

            if (turn.PronunciationWeakWords != null &&
                turn.PronunciationWeakWords.Any(K12ContentGuard.ContainsSensitiveContent))
                return true;

            if (turn.PronunciationWords != null)
            {
                foreach (TutorTranscriptWordScore word in turn.PronunciationWords)
                {
                    if (word == null || K12ContentGuard.ContainsSensitiveContent(word.Word) ||
                        K12ContentGuard.ContainsSensitiveContent(word.Status))
                        return true;

                    if (word.Phonemes == null) continue;
                    foreach (TutorTranscriptPhonemeScore phoneme in word.Phonemes)
                    {
                        if (phoneme == null || K12ContentGuard.ContainsSensitiveContent(phoneme.Phoneme) ||
                            K12ContentGuard.ContainsSensitiveContent(phoneme.Tip))
                            return true;
                    }
                }
            }

            return false;
        }

        private static string SanitizeFileNameSegment(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "自由对话";
            char[] invalid = Path.GetInvalidFileNameChars();
            string cleaned = new string(input.Where(c => !invalid.Contains(c)).ToArray()).Trim();
            return cleaned.Length == 0 ? "自由对话" : cleaned;
        }
    }
}

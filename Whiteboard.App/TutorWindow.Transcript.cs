using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Whiteboard.App
{
    public partial class TutorWindow
    {
        private void TranscriptMenuButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            var menu = new ContextMenu();

            var exportItem = new MenuItem { Header = "💾 导出课堂记录（Word .docx / .txt / .json / .md）…" };
            exportItem.Click += ExportTranscript_Click;
            exportItem.IsEnabled = _cards.Count > 0;
            menu.Items.Add(exportItem);

            var importItem = new MenuItem { Header = "📂 导入记录或英语教案素材（.docx / .txt / .json）…" };
            importItem.Click += ImportTranscript_Click;
            menu.Items.Add(importItem);

            if (_services.InsertSummaryToWhiteboard != null)
            {
                menu.Items.Add(new Separator());
                var pinItem = new MenuItem { Header = "📌 汇总重点对话到白板页" };
                pinItem.Click += PinSummaryToBoard_Click;
                pinItem.IsEnabled = _cards.Count > 0;
                menu.Items.Add(pinItem);
            }

            if (sender is Button btn)
            {
                menu.PlacementTarget = btn;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            }
            menu.IsOpen = true;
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
                ApplicationLog.Error("Failed to export tutor classroom transcript.", ex);
                SessionStatusText.Text = "导出失败：" + ex.Message;
                MessageBox.Show(this, "导出课堂记录失败：" + ex.Message, "导出失败",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ImportTranscript_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _processingTurn || _tutorReplyInProgress || _isCalibrating)
            {
                SessionStatusText.Text = "请等待当前对话或语音播报结束后再导入记录。";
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
                int count = LoadImportedTranscript(imported);
                if (count == 0)
                {
                    SessionStatusText.Text = "未在所选文件中识别到可导入的英文对话或句子内容。";
                    return;
                }

                SessionStatusText.Text = imported.ImportedAsLessonMaterial
                    ? $"📂 已导入英语教案素材（共 {count} 句）：点击任意句子可「🔊 朗读」或「🎯 跟读打分」！"
                    : $"📂 已恢复课堂对话档案（共 {count} 轮），可继续对话或点任意句子跟读！";
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Failed to import tutor transcript or lesson material.", ex);
                SessionStatusText.Text = "导入失败：" + ex.Message;
                MessageBox.Show(this, "导入失败：" + ex.Message, "导入失败",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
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
                ApplicationLog.Error("Failed to insert tutor summary to whiteboard.", ex);
                SessionStatusText.Text = "汇总到白板失败：" + ex.Message;
            }
        }

        internal TutorTranscriptDocument BuildTranscriptDocument()
        {
            ScenarioOption scenario = ScenarioSelector?.SelectedItem as ScenarioOption;
            string difficultyLabel = _difficulty == TutorDifficultyLevel.Beginner
                ? "启蒙（1-3年级）"
                : (_difficulty == TutorDifficultyLevel.Advanced ? "初中（7-9年级）" : "进阶（4-6年级）");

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
                    ? "学生"
                    : (card.Role == ClassroomRole.Teacher ? "教师" : $"外教 {_activeTutorName}");

                var turn = new TutorTranscriptTurn
                {
                    Role = card.Role.ToString(),
                    SpeakerLabel = speakerLabel,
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

            ExitPracticeMode();
            _history.Clear();
            _cards.Clear();
            ConversationPanel.Children.Clear();

            if (imported.EnergyStars > 0)
            {
                _energyStars = imported.EnergyStars;
                UpdateEnergyStarDisplay();
            }

            int added = 0;
            foreach (TutorTranscriptTurn turn in imported.Turns)
            {
                string text = (turn.Text ?? string.Empty).Trim();
                if (text.Length == 0) continue;

                ClassroomRole role = turn.ParseClassroomRole();
                MessageCard card = AddMessageCard(role, text, editable: role != ClassroomRole.Tutor,
                    rawTranscript: null, SpeechLanguage.English);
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
                        Background = GrammarCardBg,
                        BorderBrush = GrammarCardBorder,
                        BorderThickness = new Thickness(1.2),
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(10, 7, 10, 7),
                        Margin = new Thickness(0, 6, 0, 0),
                        Child = new TextBlock
                        {
                            Text = "✨ 地道建议：" + (string.IsNullOrWhiteSpace(turn.GrammarCorrectedText)
                                ? string.Join("；", turn.GrammarCorrections.Select(g => $"{g.Original} → {g.Suggestion}"))
                                : turn.GrammarCorrectedText),
                            FontSize = 12,
                            Foreground = GrammarTextBrush,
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
                TutorTranscriptTurn lastTutor = imported.Turns.LastOrDefault(t => t.ParseClassroomRole() == ClassroomRole.Tutor);
                if (lastTutor != null)
                    UpdateReplyHintChips(lastTutor.Text);
                ConversationScrollViewer.ScrollToEnd();
            }

            return added;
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

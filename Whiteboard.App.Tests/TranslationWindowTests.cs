using ClassroomAi.Wpf;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static async Task TranslationModelSmokeAsync(string modelDirectory)
        {
            var service = new MarianTranslationService(new MarianTranslationOptions(modelDirectory));
            try
            {
                await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                    "Please turn to page twelve.");
                await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                    "我最喜欢的科目是英语。");
                await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                    "There are thirteen students in the classroom, not thirty.");
                await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                    "请两人一组，轮流提问。");
            }
            finally
            {
                await service.DisposeAsync();
            }
        }

        private static async Task TranslateAndPrint(
            ITranslationService service,
            TranslationDirection direction,
            string text)
        {
            TranslationResult result = await service.TranslateAsync(
                new TranslationRequest(text, direction), CancellationToken.None);
            Assert(!string.IsNullOrWhiteSpace(result.TranslatedText) &&
                (result.Status == TranslationStatus.Translated || result.Status == TranslationStatus.PhraseMatched),
                "The ONNX translation smoke test returned no translation for " + text);
            Console.WriteLine($"{direction}: {text} -> {result.TranslatedText} ({result.Elapsed.TotalMilliseconds:F0} ms)");
        }

        private static void TranslationToolIsNonModalAndTeachingScoped()
        {
            var document = BoardDocument.CreateNew();
            var window = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "translation-tool")),
                () => MessageBoxResult.Cancel);
            window.Show();
            window.Hide();
            Call(window, "EnterTeachingMode");

            ClickInspector(window.TeachingTranslation);
            TranslationWindow firstWindow = Get<TranslationWindow>(window, "_translationWindow");
            ITranslationService service = Get<ITranslationService>(window, "_translationService");
            Assert(firstWindow != null && firstWindow.IsVisible && ReferenceEquals(firstWindow.Owner, window),
                "The translation tool did not open as an owned window.");
            Assert(window.IsEnabled, "Opening translation disabled the teaching window.");
            Assert(service != null, "The teaching session did not create its translation service.");

            firstWindow.Close();
            Assert(Get<TranslationWindow>(window, "_translationWindow") == null &&
                ReferenceEquals(service, Get<ITranslationService>(window, "_translationService")),
                "Closing the tool window released the teaching-session service.");

            ClickInspector(window.TeachingTranslation);
            TranslationWindow secondWindow = Get<TranslationWindow>(window, "_translationWindow");
            Assert(secondWindow != null && secondWindow.IsVisible &&
                ReferenceEquals(service, Get<ITranslationService>(window, "_translationService")),
                "Reopening the tool did not reuse the teaching-session service.");

            Call(window, "ExitTeachingMode");
            Assert(!secondWindow.IsVisible && Get<TranslationWindow>(window, "_translationWindow") == null &&
                Get<ITranslationService>(window, "_translationService") == null,
                "The translation window or service survived teaching-session reset.");
        }

        private static void TranslationWindowVoiceSwapAndInsertWorkTogether()
        {
            var document = BoardDocument.CreateNew();
            var hostWindow = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "translation-voice-insert")),
                () => MessageBoxResult.Cancel);
            hostWindow.Show();
            hostWindow.Hide();

            var primaryTranslator = new StubPhase3TranslationService("在线 API");
            var previewTranslator = new StubPhase3TranslationService("离线 Marian 预览");
            var fakeSpeechRec = new StubPhase3SpeechRecognitionService("请翻到第十二页");
            var fakeTts = new StubPhase3SpeechSynthesisService();
            var fakePlayback = new StubPhase3AudioPlaybackService();
            var fakeCapture = new StubPhase3AudioCaptureService();

            string sentToPractice = null;
            var services = new TranslationWindowServices(
                translation: primaryTranslator,
                previewTranslation: previewTranslator,
                speechRecognition: fakeSpeechRec,
                speechSynthesis: fakeTts,
                audioPlayback: fakePlayback,
                createAudioCapture: _ => fakeCapture,
                resolveCaptureDeviceNumber: () => 0,
                hasSpeechRecognitionModel: true,
                hasSpeechSynthesis: true,
                insertToWhiteboard: hostWindow.InsertBilingualCardToWhiteboard,
                sendToTutorPractice: sentence => sentToPractice = sentence,
                ownsVoiceServices: false);

            var transWindow = new TranslationWindow(services);
            transWindow.Show();
            transWindow.Hide();
            try
            {
                // 1. Live voice start + 1.2s preview uses fast previewTranslator (not primary)
                Assert(transWindow.StartVoiceTranslation(), "Live voice translation failed to start.");
                Assert(transWindow.VoiceStatusPill.Visibility == Visibility.Visible, "Voice status pill should be visible while recording.");

                transWindow.RunVoiceSnapshotPreviewAsync().GetAwaiter().GetResult();
                Assert(transWindow.InputText.Text == "请翻到第十二页",
                    "Voice preview did not populate source InputText.");
                Assert(previewTranslator.CallCount == 1 && primaryTranslator.CallCount == 0,
                    "Voice preview should route to fast preview translator without calling primary.");
                Assert(transWindow.TranslationText.Text == "Please turn to page twelve.",
                    "Voice preview did not populate TranslationText.");

                // 2. Finalize on Stop with Auto-Speak enabled -> calls primary + auto-speaks result
                transWindow.AutoSpeakCheckBox.IsChecked = true;
                transWindow.StopVoiceTranslationAsync().GetAwaiter().GetResult();
                Assert(primaryTranslator.CallCount == 1, "Stopping voice did not call primary translation service.");
                Assert(fakeTts.SpokenTexts.Count == 1 && fakeTts.SpokenTexts[0] == "Please turn to page twelve.",
                    "Auto-speak did not synthesize the finalized translation.");
                Assert(fakePlayback.PlayCount == 1, "Auto-speak did not play synthesized audio.");

                // 3. One-click insert to whiteboard + Undo
                int beforeCount = document.Pages[0].Elements.Count;
                Assert(transWindow.InsertCurrentToWhiteboard(), "InsertCurrentToWhiteboard returned false.");
                Assert(document.Pages[0].Elements.Count == beforeCount + 1, "Bilingual card was not added to ActivePage.");
                BoardElement inserted = document.Pages[0].Elements.Last();
                Assert(inserted.Type == BoardElementType.Text &&
                    inserted.Content.Contains("请翻到第十二页") &&
                    inserted.Content.Contains("Please turn to page twelve.") &&
                    inserted.RichText != null && inserted.RichText.Paragraphs.Count == 2,
                    "Inserted bilingual whiteboard card content or rich text is incomplete.");

                CommandHistory history = Get<CommandHistory>(hostWindow, "_history");
                history.Undo();
                Assert(document.Pages[0].Elements.Count == beforeCount,
                    "Undo did not remove the inserted bilingual card.");

                // 4. One-click direction swap (Auto->ZhToEn applied => flips to EnToZh and reverses text)
                transWindow.SwapDirectionAndReverseText();
                Assert(transWindow.SelectedDirection == TranslationDirection.EnglishToChinese,
                    "Swap did not flip direction to EnglishToChinese.");
                Assert(transWindow.InputText.Text == "Please turn to page twelve.",
                    "Swap did not move previous translation into source InputText.");

                // 5. Batch 3 K12 features: offline dictionary card + history + big-screen display toggle
                Assert(transWindow.HistoryCount >= 1, "Translation history should record completed translations.");
                transWindow.UpdateWordDictionaryCard("library", "图书馆");
                Assert(transWindow.WordDictionaryCard.Visibility == Visibility.Visible &&
                    !string.IsNullOrWhiteSpace(transWindow.DictPhoneticText.Text),
                    "Offline dictionary card did not render phonetic for single English word 'library'.");
                transWindow.UpdateSourceGrammarHintCard("I am agree with you.", TranslationDirection.EnglishToChinese);
                Assert(transWindow.SourceGrammarHintCard.Visibility == Visibility.Visible &&
                    transWindow.SourceGrammarCorrectedText.Text.Contains("I agree with you."),
                    "SourceGrammarHintCard did not warn on English error sentence 'I am agree with you.'.");

                // Send-to-tutor-practice must prefer the corrected English sentence over the erroneous input
                transWindow.InputText.Text = "I am agree with you.";
                transWindow.UpdateSourceGrammarHintCard("I am agree with you.", TranslationDirection.EnglishToChinese);
                Assert(transWindow.SendCurrentEnglishToTutorPractice() && sentToPractice == "I agree with you.",
                    $"SendCurrentEnglishToTutorPractice should send corrected sentence 'I agree with you.', got '{sentToPractice}'.");

                Assert(transWindow.ApplySuggestedSourceCorrectionAndRetranslate(),
                    "ApplySuggestedSourceCorrectionAndRetranslate returned false.");
                Assert(transWindow.InputText.Text == "I agree with you." &&
                    transWindow.SourceGrammarHintCard.Visibility == Visibility.Collapsed,
                    "Applying grammar correction did not replace InputText or hide hint card.");

                // Offline dictionary spell-check catches typos without false positives on valid sentences / proper nouns
                transWindow.UpdateSourceGrammarHintCard("I like eeting aples.", TranslationDirection.EnglishToChinese);
                Assert(transWindow.SourceGrammarHintCard.Visibility == Visibility.Visible &&
                    transWindow.SourceGrammarCorrectedText.Text.Contains("eating") &&
                    transWindow.SourceGrammarCorrectedText.Text.Contains("apples"),
                    $"Offline spell-check did not suggest 'eating'/'apples': '{transWindow.SourceGrammarCorrectedText.Text}'.");
                transWindow.UpdateSourceGrammarHintCard("Emma visited Beijing yesterday.", TranslationDirection.EnglishToChinese);
                Assert(transWindow.SourceGrammarHintCard.Visibility == Visibility.Collapsed,
                    $"Offline spell-check falsely flagged valid proper-noun sentence: '{transWindow.SourceGrammarCorrectedText.Text}'.");

                // Starting voice dictation must clear any lingering dictionary or grammar hint card
                transWindow.UpdateWordDictionaryCard("library", "图书馆");
                transWindow.UpdateSourceGrammarHintCard("I am agree with you.", TranslationDirection.EnglishToChinese);
                Assert(transWindow.StartVoiceTranslation(), "Restarting voice translation failed.");
                Assert(transWindow.WordDictionaryCard.Visibility == Visibility.Collapsed &&
                    transWindow.SourceGrammarHintCard.Visibility == Visibility.Collapsed,
                    "StartVoiceTranslation did not hide stale dictionary/grammar cards.");
                Call(transWindow, "CancelVoiceIfActive");

                transWindow.LargeDisplayToggle.IsChecked = true;
                Assert(transWindow.TranslationText.FontSize >= 30,
                    "Large display mode did not enlarge TranslationText font size.");
            }
            finally
            {
                transWindow.Close();
            }

            // 6. The high-accuracy provider supplies both live preview and final translation.
            var highAccuracyPrimary = new StubPhase3TranslationService("本地 HY-MT");
            var highAccuracyServices = new TranslationWindowServices(
                translation: highAccuracyPrimary,
                speechRecognition: new StubPhase3SpeechRecognitionService("请翻到第十二页"),
                speechSynthesis: fakeTts,
                audioPlayback: fakePlayback,
                createAudioCapture: _ => new StubPhase3AudioCaptureService(),
                resolveCaptureDeviceNumber: () => 0,
                hasSpeechRecognitionModel: true,
                hasSpeechSynthesis: true,
                ownsVoiceServices: false);
            var highAccuracyWindow = new TranslationWindow(highAccuracyServices);
            highAccuracyWindow.Show();
            highAccuracyWindow.Hide();
            try
            {
                Assert(highAccuracyWindow.StartVoiceTranslation(), "High-accuracy voice translation failed to start.");
                highAccuracyWindow.RunVoiceSnapshotPreviewAsync().GetAwaiter().GetResult();
                Assert(highAccuracyWindow.InputText.Text == "请翻到第十二页" && highAccuracyPrimary.CallCount == 1 &&
                    highAccuracyWindow.TranslationText.Text == "Please turn to page twelve.",
                    "High-accuracy provider did not display translation while recording.");
                highAccuracyWindow.StopVoiceTranslationAsync().GetAwaiter().GetResult();
                Assert(highAccuracyPrimary.CallCount == 2 && highAccuracyWindow.TranslationText.Text == "Please turn to page twelve.",
                    "Stopping voice did not regenerate final high-accuracy translation.");
            }
            finally
            {
                highAccuracyWindow.Close();
            }
        }

        private static void SelectedCanvasTextOneClickTranslationAndAppendUndo()
        {
            var document = BoardDocument.CreateNew();
            BoardElement textElement = BoardElement.CreateText(60, 60);
            textElement.Content = "Hello class, open your books.";
            textElement.Width = 360;
            textElement.Height = 64;
            document.Pages[0].Elements.Add(textElement);

            var window = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "canvas-quick-translate")),
                () => MessageBoxResult.Cancel);
            window.Show();
            window.Hide();

            var stubTranslator = new StubPhase3TranslationService("在线 API");
            Set(window, "_translationService", stubTranslator);

            Call(window, "SelectOnly", textElement.Id);
            Call(window, "UpdateSelectionPanel");
            var translateBtn = (Button)window.FindName("TranslateSelectedTextButton");
            Assert(translateBtn.Visibility == Visibility.Visible && translateBtn.IsEnabled,
                "TranslateSelectedTextButton should be visible and enabled for a selected text element.");

            window.TranslateCanvasElementAsync(textElement).GetAwaiter().GetResult();
            var quickCard = (Border)window.FindName("QuickTranslateCard");
            var badge = (TextBlock)window.FindName("QuickTranslateDirectionBadge");
            var resultBlock = (TextBlock)window.FindName("QuickTranslateResultText");
            Assert(quickCard.Visibility == Visibility.Visible, "QuickTranslateCard did not appear.");
            Assert(badge.Text == "英 → 中", "QuickTranslateDirectionBadge expected '英 → 中', got: " + badge.Text);
            Assert(resultBlock.Text == "同学们好，请打开课本。", "Unexpected quick translation result: " + resultBlock.Text);

            double originalHeight = textElement.Height;
            Assert(window.AppendQuickTranslationToElement(), "AppendQuickTranslationToElement returned false.");
            Assert(textElement.Content == "Hello class, open your books.\n同学们好，请打开课本。",
                "Appended text content mismatch: " + textElement.Content);
            Assert(textElement.RichText != null && textElement.RichText.Paragraphs.Count == 2,
                "Appended rich text should contain original + translated paragraphs.");
            Assert(textElement.Height > originalHeight, "Text box height should expand to fit appended translation.");

            CommandHistory history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(textElement.Content == "Hello class, open your books." &&
                Math.Abs(textElement.Height - originalHeight) < 0.01,
                "Undo did not restore original text content and height.");
        }

        private static void TutorTranscriptDocxTxtJsonRoundTripAndLessonImport()
        {
            var doc = new TutorTranscriptDocument
            {
                Title = "AI 英语外教课堂互动与评测记录",
                ScenarioLabel = "校园日常",
                Topic = "School Life",
                TutorName = "Emma",
                DifficultyLabel = "进阶（4-6年级）",
                EnergyStars = 7,
                ExportedAt = new DateTimeOffset(2026, 12, 16, 10, 30, 0, TimeSpan.FromHours(8))
            };
            doc.Turns.Add(new TutorTranscriptTurn
            {
                Role = "Tutor",
                SpeakerLabel = "外教 Emma",
                Timestamp = doc.ExportedAt,
                Text = "Good morning! How many books do you have?",
                Translation = "早上好！你有几本书？"
            });
            doc.Turns.Add(new TutorTranscriptTurn
            {
                Role = "Student",
                SpeakerLabel = "学生 · 王小明",
                StudentName = "王小明",
                Timestamp = doc.ExportedAt.AddSeconds(12),
                Text = "I have three book.",
                Translation = "我有三本书。",
                GrammarCorrectedText = "I have three books.",
                GrammarCorrections = new System.Collections.Generic.List<TutorTranscriptGrammarItem>
                {
                    new TutorTranscriptGrammarItem
                    {
                        Original = "three book",
                        Suggestion = "three books",
                        Category = "单复数",
                        Explanation = "数量大于 1 时，可数名词 book 要用复数 books。"
                    }
                },
                PracticeReference = "I have three books.",
                PronunciationOverallScore = 86.5,
                PronunciationAccuracyScore = 84.0,
                PronunciationCompletenessScore = 100.0,
                PronunciationFluencyScore = 92.0,
                PronunciationEngineName = "本地声学评测 (Wav2Vec2-GOP)",
                PronunciationWeakWords = new System.Collections.Generic.List<string> { "three(45)" },
                PronunciationWords = new System.Collections.Generic.List<TutorTranscriptWordScore>
                {
                    new TutorTranscriptWordScore
                    {
                        Word = "three",
                        AccuracyScore = 45.0,
                        Status = "NeedsPractice",
                        Phonemes = new System.Collections.Generic.List<TutorTranscriptPhonemeScore>
                        {
                            new TutorTranscriptPhonemeScore { Phoneme = "θ", Score = 27.0, Tip = "轻咬舌尖发 /θ/" }
                        }
                    }
                }
            });
            doc.Turns.Add(new TutorTranscriptTurn
            {
                Role = "Student",
                SpeakerLabel = "学生 · 李小红",
                StudentName = "李小红",
                Timestamp = doc.ExportedAt.AddSeconds(20),
                Text = "I have three books.",
                Translation = "我有三本书。",
                PronunciationOverallScore = 95.0,
                PronunciationAccuracyScore = 96.0,
                PronunciationCompletenessScore = 100.0,
                PronunciationFluencyScore = 92.0
            });
            doc.Turns.Add(new TutorTranscriptTurn
            {
                Role = "Teacher",
                SpeakerLabel = "教师",
                Timestamp = doc.ExportedAt.AddSeconds(25),
                Text = "Please read the sentence together.",
                Translation = "请大家一起朗读这个句子。"
            });

            string outDir = Path.Combine(_directory, "tutor-transcript-tests");
            Directory.CreateDirectory(outDir);

            // 1. Export & validate Word (.docx) structure + lossless re-import
            string docxPath = Path.Combine(outDir, "classroom-report.docx");
            TutorTranscriptCodec.ExportToFile(doc, docxPath);
            Assert(File.Exists(docxPath), "Exported .docx file was not created.");

            using (var zip = ZipFile.OpenRead(docxPath))
            {
                Assert(zip.GetEntry("[Content_Types].xml") != null, ".docx missing [Content_Types].xml");
                Assert(zip.GetEntry("_rels/.rels") != null, ".docx missing _rels/.rels");
                Assert(zip.GetEntry("word/styles.xml") != null, ".docx missing word/styles.xml");
                ZipArchiveEntry wordXmlEntry = zip.GetEntry("word/document.xml");
                Assert(wordXmlEntry != null, ".docx missing word/document.xml");
                using (Stream s = wordXmlEntry.Open())
                {
                    XDocument parsedXml = XDocument.Load(s);
                    string allText = parsedXml.Root.Value;
                    Assert(allText.Contains("校园日常") && allText.Contains("I have three books.") && allText.Contains("three(45)"),
                        ".docx word/document.xml is missing expected report content.");
                }
            }

            TutorTranscriptDocument fromDocx = TutorTranscriptCodec.ImportFromFile(docxPath);
            Assert(fromDocx.Turns.Count == 4 && fromDocx.EnergyStars == 7 &&
                fromDocx.Turns[1].PronunciationOverallScore == 86.5 &&
                fromDocx.Turns[1].GrammarCorrections.Count == 1 &&
                fromDocx.Turns[1].PronunciationWords.Count == 1 &&
                fromDocx.Turns[1].PronunciationWords[0].Phonemes[0].Phoneme == "θ",
                "Lossless .docx re-import did not preserve full word/phoneme transcript metadata.");

            // Offline be + stative verb rule catches "I am agree with you." / "He is agree with me." directly
            var ruleGrammar = new ClassroomAi.Core.Feedback.RuleBasedGrammarFeedbackService();
            var agreeRes = ruleGrammar.ReviewAsync(new ClassroomAi.Core.Feedback.GrammarFeedbackRequest("I am agree with you.", ""), CancellationToken.None).GetAwaiter().GetResult();
            Assert(agreeRes.Corrections.Count == 1 && agreeRes.CorrectedText == "I agree with you." &&
                agreeRes.Corrections[0].OriginalFragment == "I am agree" && agreeRes.Corrections[0].SuggestedFragment == "I agree",
                $"RuleBasedGrammarFeedbackService did not catch 'I am agree with you.': corrected='{agreeRes.CorrectedText}'.");
            var heAgreeRes = ruleGrammar.ReviewAsync(new ClassroomAi.Core.Feedback.GrammarFeedbackRequest("He is agree with me.", ""), CancellationToken.None).GetAwaiter().GetResult();
            Assert(heAgreeRes.Corrections.Count == 1 && heAgreeRes.CorrectedText == "He agrees with me.",
                $"RuleBasedGrammarFeedbackService did not catch 'He is agree with me.': corrected='{heAgreeRes.CorrectedText}'.");

            // Embedded clause "what is happen" and general "be + pure base verb" must be caught with zero false positives on valid sentences
            var happenRes = ruleGrammar.ReviewAsync(new ClassroomAi.Core.Feedback.GrammarFeedbackRequest("Can you tell me what is happen with the weather.", ""), CancellationToken.None).GetAwaiter().GetResult();
            Assert(happenRes.Corrections.Count == 1 && happenRes.CorrectedText == "Can you tell me what is happening with the weather.",
                $"RuleBasedGrammarFeedbackService did not catch 'what is happen': corrected='{happenRes.CorrectedText}'.");
            foreach (string validSentence in new[] { "The door is open.", "The book is read by students.", "This is work." })
            {
                var okRes = ruleGrammar.ReviewAsync(new ClassroomAi.Core.Feedback.GrammarFeedbackRequest(validSentence, ""), CancellationToken.None).GetAwaiter().GetResult();
                Assert(okRes.Corrections.Count == 0,
                    $"RuleBasedGrammarFeedbackService falsely flagged valid sentence '{validSentence}' -> '{okRes.CorrectedText}'.");
            }

            // Whole-sentence LLM wrap with a 1-word fix must narrow cleanly to the exact word instead of being dropped
            string weatherSrc = "Can you tell me what is happen with the weather.";
            var narrowed = ClassroomAi.Core.Feedback.GrammarCorrectionValidator.LocateAndNormalize(
                weatherSrc, 0, weatherSrc.Length, weatherSrc,
                "Can you tell me what is happening with the weather?", "时态", "be动词后应用现在分词happening");
            Assert(narrowed != null && narrowed.OriginalFragment == "happen" && narrowed.SuggestedFragment == "happening",
                $"LocateAndNormalize failed to narrow whole-sentence 1-word fix: {narrowed?.OriginalFragment} -> {narrowed?.SuggestedFragment}.");

            // Multi-student analytics leaderboard + printable K12 review worksheet (.docx)
            var leaderboard = fromDocx.BuildStudentLeaderboard();
            Assert(leaderboard.Count == 2 && leaderboard[0].StudentName == "李小红" && leaderboard[1].StudentName == "王小明",
                "Student leaderboard should rank by average pronunciation score.");
            string reviewSummary = TutorWindow.BuildClassroomReviewSummaryText(fromDocx);
            Assert(reviewSummary.Contains("李小红") && reviewSummary.Contains("王小明") && reviewSummary.Contains("单复数"),
                "Classroom review summary is missing student or grammar category info.");

            string worksheetPath = Path.Combine(outDir, "k12-homework-worksheet.docx");
            TutorTranscriptCodec.ExportPrintableWorksheetDocx(doc, worksheetPath);
            Assert(File.Exists(worksheetPath), "Printable K12 worksheet .docx was not created.");
            using (var wsZip = ZipFile.OpenRead(worksheetPath))
            using (Stream wsStream = wsZip.GetEntry("word/document.xml").Open())
            {
                string wsText = XDocument.Load(wsStream).Root.Value;
                Assert(wsText.Contains("课后巩固练习单") && wsText.Contains("three") &&
                    wsText.Contains("I have three book.") && wsText.Contains("参考答案与中文解析"),
                    "Printable worksheet .docx is missing expected exercises or answer key.");
            }

            // Visual TutorClassroomReviewWindow instantiation & podium rendering verification
            var reviewWindow = new TutorClassroomReviewWindow(fromDocx, customTitle: "🏆 同句 PK 颁奖台");
            reviewWindow.Show();
            reviewWindow.Hide();
            try
            {
                Assert(reviewWindow.PodiumTopThreeGrid.Visibility == Visibility.Visible &&
                    reviewWindow.PodiumTopThreeGrid.Children.Count == 2,
                    "TutorClassroomReviewWindow did not render top podium cards for 2 students.");
                Assert(reviewWindow.WeakWordsWrapPanel.Children.Count >= 1,
                    "TutorClassroomReviewWindow did not render weak pronunciation word chips.");
            }
            finally
            {
                reviewWindow.Close();
            }

            // WavAudioClipLoader valid PCM16 WAV + invalid header rejection
            string wavPath = Path.Combine(outDir, "王小明.wav");
            byte[] validWav = BuildMinimalPcm16Wav(16000, 16000);
            File.WriteAllBytes(wavPath, validWav);
            AudioClip loadedWav = WavAudioClipLoader.LoadFromFile(wavPath);
            Assert(loadedWav.SampleRate == 16000 && loadedWav.Channels == 1 &&
                loadedWav.BitsPerSample == 16 && Math.Abs(loadedWav.Duration.TotalSeconds - 1.0) < 0.05,
                "WavAudioClipLoader failed to parse valid 16kHz mono PCM16 WAV.");

            bool rejectedBadWav = false;
            try { WavAudioClipLoader.LoadFromBytes(Encoding.ASCII.GetBytes("NOT_A_WAV_FILE_DATA_012345678901234567890123456789")); }
            catch (InvalidDataException) { rejectedBadWav = true; }
            Assert(rejectedBadWav, "WavAudioClipLoader must reject non-RIFF audio payloads.");

            // 2. External Word (.docx) WITHOUT customXml/tutor-transcript.json (simulating teacher's own Word file)
            string externalDocxPath = Path.Combine(outDir, "external-teacher.docx");
            using (var srcZip = ZipFile.OpenRead(docxPath))
            using (var dstStream = File.Create(externalDocxPath))
            using (var dstZip = new ZipArchive(dstStream, ZipArchiveMode.Create))
            {
                foreach (ZipArchiveEntry entry in srcZip.Entries)
                {
                    if (entry.FullName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                    ZipArchiveEntry copy = dstZip.CreateEntry(entry.FullName);
                    using (Stream inS = entry.Open())
                    using (Stream outS = copy.Open())
                        inS.CopyTo(outS);
                }
            }
            TutorTranscriptDocument fromExternalDocx = TutorTranscriptCodec.ImportFromFile(externalDocxPath);
            Assert(fromExternalDocx.Turns.Count >= 3 && !fromExternalDocx.ImportedAsLessonMaterial,
                "External .docx dialogue parsing failed; got turns: " + fromExternalDocx.Turns.Count);

            // 3. Export & re-import .txt, .json, .md
            string txtPath = Path.Combine(outDir, "classroom-report.txt");
            string jsonPath = Path.Combine(outDir, "classroom-report.json");
            string mdPath = Path.Combine(outDir, "classroom-report.md");
            TutorTranscriptCodec.ExportToFile(doc, txtPath);
            TutorTranscriptCodec.ExportToFile(doc, jsonPath);
            TutorTranscriptCodec.ExportToFile(doc, mdPath);

            TutorTranscriptDocument fromTxt = TutorTranscriptCodec.ImportFromFile(txtPath);
            TutorTranscriptDocument fromJson = TutorTranscriptCodec.ImportFromFile(jsonPath);
            TutorTranscriptDocument fromMd = TutorTranscriptCodec.ImportFromFile(mdPath);
            Assert(fromTxt.Turns.Count == 4 && fromTxt.Turns[0].Translation == "早上好！你有几本书？",
                "TXT round-trip failed.");
            Assert(fromJson.Turns.Count == 4 && fromJson.AveragePronunciationScore == 90.8,
                "JSON round-trip failed.");
            Assert(fromMd.Turns.Count == 4, "Markdown round-trip failed.");

            // 4. Plain English lesson passage (.txt) -> auto-structured as interactive Tutor model cards
            string lessonPath = Path.Combine(outDir, "unit3-reading.txt");
            File.WriteAllText(lessonPath,
                "Unit 3 My Favorite Season\n" +
                "Spring is warm and sunny. I like flying kites in the park.\n" +
                "Summer is hot, and we can go swimming after school.\n",
                Encoding.UTF8);
            TutorTranscriptDocument lessonDoc = TutorTranscriptCodec.ImportFromFile(lessonPath);
            Assert(lessonDoc.ImportedAsLessonMaterial && lessonDoc.Turns.Count >= 3 &&
                lessonDoc.Turns.All(t => t.ParseClassroomRole() == ClassroomRole.Tutor),
                "Plain English lesson import should produce interactive Tutor model cards.");

            // 5. Dual-mode CoursewareContextBuilder (Online full-deck 120K vs Offline active slide + cross-page BM25)
            BoardDocument deck = BoardDocument.CreateNew("Unit 4 Space Exploration");
            deck.Pages.Clear();
            for (int p = 1; p <= 40; p++)
            {
                BoardPage page = BoardPage.Create($"Slide {p}");
                if (p == 12)
                {
                    page.Title = "Mars & Perseverance";
                    page.Elements.Add(new BoardElement
                    {
                        Id = $"el-p{p}",
                        Type = BoardElementType.Text,
                        Content = "NASA Perseverance rover landed in Jezero Crater to search for ancient microbial life."
                    });
                }
                else if (p == 18)
                {
                    page.Title = "Comparing Earth and Mars";
                    page.Elements.Add(new BoardElement
                    {
                        Id = $"el-p{p}",
                        Type = BoardElementType.Text,
                        Content = "Mars has two moons named Phobos and Deimos, and its diameter is 6,779 km."
                    });
                }
                else if (p == 29)
                {
                    page.Title = "Future Missions";
                    page.Elements.Add(new BoardElement
                    {
                        Id = $"el-p{p}",
                        Type = BoardElementType.Text,
                        Content = "Astronauts test MOXIE to produce oxygen directly from Martian carbon dioxide."
                    });
                }
                else
                {
                    page.Elements.Add(new BoardElement
                    {
                        Id = $"el-p{p}",
                        Type = BoardElementType.Text,
                        Content = $"General astronomy notes for slide {p} about stars and orbits."
                    });
                }
                deck.Pages.Add(page);
            }
            // Add a sensitive line on page 12 to confirm K12 guard strips it from courseware context
            deck.Pages[11].Elements.Add(new BoardElement
            {
                Id = "el-unsafe",
                Type = BoardElementType.Text,
                Content = "Do not mention cocaine in class."
            });

            CoursewareSnapshot cwSnap = CoursewareContextBuilder.ExtractSnapshot(deck, activePageIndex: 11);
            Assert(cwSnap.Pages.Count == 40 && cwSnap.ActivePageNumber == 12,
                "CoursewareContextBuilder must preserve all 40 pages and active page index.");
            Assert(!cwSnap.Pages[11].Text.Contains("cocaine"),
                "CoursewareContextBuilder must strip sensitive lines via K12ContentGuard.");

            // Online mode: full 40-page deck sent directly without page-count cap
            CoursewareContextResult onlineCw = CoursewareContextBuilder.BuildContext(
                cwSnap, "What are the key ideas across this whole deck?", isOnlineModel: true);
            Assert(onlineCw.IsOnlineFullDeck && onlineCw.IncludedPageNumbers.Count == 40 &&
                   onlineCw.ContextText.Contains("Jezero Crater") &&
                   onlineCw.ContextText.Contains("Phobos and Deimos") &&
                   onlineCw.ContextText.Contains("MOXIE"),
                "Online courseware mode must send the entire 40-page deck verbatim without truncation.");

            // Offline mode (active-slide question): ONLY active page, no outline -> fast ~8s TTFT
            CoursewareContextResult offlineActive = CoursewareContextBuilder.BuildContext(
                cwSnap, "Why did Perseverance land in Jezero Crater?", isOnlineModel: false);
            Assert(!offlineActive.IsOnlineFullDeck && !offlineActive.IncludedOutline &&
                   offlineActive.IncludedPageNumbers.Count == 1 && offlineActive.IncludedPageNumbers[0] == 12,
                $"Offline active-page query should include only Page 12 for fast TTFT, got pages: {string.Join(",", offlineActive.IncludedPageNumbers)}");

            // Offline mode (explicit page reference): active page 12 + explicit page 18
            CoursewareContextResult offlineExplicit = CoursewareContextBuilder.BuildContext(
                cwSnap, "Can you explain page 18?", isOnlineModel: false);
            Assert(offlineExplicit.IncludedPageNumbers.Contains(12) && offlineExplicit.IncludedPageNumbers.Contains(18),
                "Offline explicit page query must retrieve Page 18 alongside active Page 12.");

            // Offline mode (cross-page BM25 keyword search): active page 12 + Page 29 ("MOXIE")
            CoursewareContextResult offlineBm25 = CoursewareContextBuilder.BuildContext(
                cwSnap, "What does MOXIE produce for astronauts?", isOnlineModel: false);
            Assert(offlineBm25.IncludedPageNumbers.Contains(12) && offlineBm25.IncludedPageNumbers.Contains(29),
                "Offline BM25 retrieval must locate Page 29 for MOXIE without explicit page number.");

            // Offline mode (overview query): includes compact outline
            CoursewareContextResult offlineOverview = CoursewareContextBuilder.BuildContext(
                cwSnap, "这份课件一共讲了什么目录？", isOnlineModel: false);
            Assert(offlineOverview.IncludedOutline && offlineOverview.ContextText.Contains("[Courseware Outline (40 pages)]"),
                "Offline overview query must include the compact multi-page courseware outline.");

            // 6. Offline spelling checker: zero false positives on UK/proper-noun words, catches real + sentence-start typos + exam-penalized slang
            string[] validSpellSentences =
            {
                "My favourite colour is blue and we went to the theatre on Saturday.",
                "I learnt a lot while travelling to the city centre.",
                "We cancelled the programme and organised a dialogue.",
                "I live in Chengdu and love eating hotpot and banana smoothies.",
                "Xiaoming and Lina visited Dali, Beijing, and Shanghai with Emma."
            };
            foreach (string validSent in validSpellSentences)
            {
                var found = new System.Collections.Generic.List<ClassroomAi.Core.Feedback.GrammarCorrection>();
                EnglishDictionaryStore.AppendOfflineSpellingCorrections(validSent, found);
                Assert(found.Count == 0,
                    $"Offline spellchecker false positive on '{validSent}': {string.Join(", ", found.Select(c => c.OriginalFragment + "->" + c.SuggestedFragment))}");
            }

            var slangList = new System.Collections.Generic.List<ClassroomAi.Core.Feedback.GrammarCorrection>();
            EnglishDictionaryStore.AppendOfflineSpellingCorrections("I wanna learn more and I am gonna try my best.", slangList);
            Assert(slangList.Count == 2 &&
                   slangList[0].OriginalFragment == "wanna" && slangList[0].SuggestedFragment == "want to" &&
                   slangList[1].OriginalFragment == "gonna" && slangList[1].SuggestedFragment == "going to",
                $"Informal exam-penalized slang must be corrected to standard forms, got: {string.Join(", ", slangList.Select(c => c.OriginalFragment + "->" + c.SuggestedFragment))}");

            var typoList = new System.Collections.Generic.List<ClassroomAi.Core.Feedback.GrammarCorrection>();
            EnglishDictionaryStore.AppendOfflineSpellingCorrections("Tomorow I will eat an aple with my freind.", typoList);
            Assert(typoList.Count == 3 &&
                   typoList[0].OriginalFragment == "Tomorow" && typoList[0].SuggestedFragment == "Tomorrow" &&
                   typoList[1].OriginalFragment == "aple" && typoList[1].SuggestedFragment == "apple" &&
                   typoList[2].OriginalFragment == "freind" && typoList[2].SuggestedFragment == "friend",
                $"Expected sentence-start + lowercase typos caught, got: {string.Join(", ", typoList.Select(c => c.OriginalFragment + "->" + c.SuggestedFragment))}");

            var ambiguousTypos = new System.Collections.Generic.List<ClassroomAi.Core.Feedback.GrammarCorrection>();
            EnglishDictionaryStore.AppendOfflineSpellingCorrections("I like scool. The wether is nice.", ambiguousTypos);
            Assert(ambiguousTypos.All(c => c.SuggestedFragment != "scoop" && c.SuggestedFragment != "wither"),
                "Ambiguous typos must not receive unrelated spelling corrections.");

            // 7. PriorityAsyncLock scheduling: Interactive jumps ahead of Normal/Background, FIFO within equal priority, cancel-safe, TryEnterImmediate
            var prioLock = new PriorityAsyncLock();
            Assert(prioLock.TryEnterImmediate(), "Unlocked PriorityAsyncLock must allow TryEnterImmediate.");
            Assert(!prioLock.TryEnterImmediate(), "Held PriorityAsyncLock must reject TryEnterImmediate.");

            var executionOrder = new System.Collections.Generic.List<string>();
            var cancelCts = new CancellationTokenSource();
            Task bgTask = prioLock.EnterAsync((int)TutorWorkPriority.Background, CancellationToken.None)
                .ContinueWith(_ => { executionOrder.Add("bg"); prioLock.Release(); }, TaskScheduler.Default);
            Task canceledNormalTask = prioLock.EnterAsync((int)TutorWorkPriority.Normal, cancelCts.Token);
            Task normTask = prioLock.EnterAsync((int)TutorWorkPriority.Normal, CancellationToken.None)
                .ContinueWith(_ => { executionOrder.Add("norm"); prioLock.Release(); }, TaskScheduler.Default);
            Task inter1Task = prioLock.EnterAsync((int)TutorWorkPriority.Interactive, CancellationToken.None)
                .ContinueWith(_ => { executionOrder.Add("inter1"); prioLock.Release(); }, TaskScheduler.Default);
            Task inter2Task = prioLock.EnterAsync((int)TutorWorkPriority.Interactive, CancellationToken.None)
                .ContinueWith(_ => { executionOrder.Add("inter2"); prioLock.Release(); }, TaskScheduler.Default);

            cancelCts.Cancel();
            bool canceledObserved = false;
            try { canceledNormalTask.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceledObserved = true; }
            Assert(canceledObserved, "Canceled queued waiter must observe OperationCanceledException.");

            prioLock.Release();
            Task.WaitAll(new[] { bgTask, normTask, inter1Task, inter2Task }, TimeSpan.FromSeconds(5));
            Assert(string.Join(",", executionOrder) == "inter1,inter2,norm,bg",
                $"Expected priority order 'inter1,inter2,norm,bg', got '{string.Join(",", executionOrder)}'.");
            Assert(!prioLock.IsHeld && prioLock.TryEnterImmediate(),
                "PriorityAsyncLock must be cleanly unlocked after all waiters finish.");
            prioLock.Release();
            Assert(TutorProcessService.DefaultIdleTimeoutWhenWindowsClosed == TimeSpan.FromMinutes(2) &&
                   TutorProcessService.DefaultIdleTimeoutWhenWindowOpen == TimeSpan.FromMinutes(15),
                "Expected configured idle worker auto-reclaim timeouts.");

            // 8. Dictionary IPA normalization: zero Cyrillic U+04D9/U+0454 or ASCII stress/length marks across dictionary entries
            string helloIpa = EnglishDictionaryStore.TryGetNormalizedIpa("hello");
            string pronIpa = EnglishDictionaryStore.TryGetNormalizedIpa("pronunciation");
            string waterIpa = EnglishDictionaryStore.TryGetNormalizedIpa("water");
            Assert(!string.IsNullOrEmpty(helloIpa) && !helloIpa.Contains('\u04D9') && !helloIpa.Contains('\'') && helloIpa.Contains('ə') && helloIpa.Contains('ˈ'),
                $"Expected clean IPA for 'hello', got '{helloIpa}'.");
            Assert(!string.IsNullOrEmpty(pronIpa) && !pronIpa.Contains('\u04D9') && pronIpa.Contains("eɪ") && pronIpa.Contains('ʃ'),
                $"Expected clean IPA for 'pronunciation', got '{pronIpa}'.");
            Assert(!string.IsNullOrEmpty(waterIpa) && !waterIpa.Contains(':') && waterIpa.Contains('ː') && !waterIpa.Contains('\u04D9'),
                $"Expected clean IPA for 'water', got '{waterIpa}'.");
        }

        private static void TutorSummaryInsertUndoAndPreparationModeAccess()
        {
            var document = BoardDocument.CreateNew();
            var window = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "tutor-summary-prep")),
                () => MessageBoxResult.Cancel);
            window.Show();
            window.Hide();

            // 1. Preparation-mode quick access opens TranslationWindow without entering teaching mode
            var prepTransBtn = (Button)window.FindName("OpenTranslationToolButton");
            Assert(prepTransBtn != null, "OpenTranslationToolButton missing from SubjectToolsPopup.");
            ClickInspector(prepTransBtn);
            TranslationWindow prepWindow = Get<TranslationWindow>(window, "_translationWindow");
            Assert(prepWindow != null && prepWindow.IsVisible,
                "Preparation-mode shortcut did not open TranslationWindow.");
            prepWindow.Close();

            // 2. InsertTutorSummaryToWhiteboard creates styled card + supports Undo
            var doc = new TutorTranscriptDocument
            {
                ScenarioLabel = "点餐对话",
                EnergyStars = 5
            };
            doc.Turns.Add(new TutorTranscriptTurn
            {
                Role = "Student",
                SpeakerLabel = "学生",
                Text = "I want two apple.",
                Translation = "我想要两个苹果。",
                GrammarCorrectedText = "I want two apples.",
                GrammarCorrections = new System.Collections.Generic.List<TutorTranscriptGrammarItem>
                {
                    new TutorTranscriptGrammarItem { Original = "two apple", Suggestion = "two apples", Category = "单复数", Explanation = "复数" }
                },
                PronunciationOverallScore = 88.0,
                PronunciationWeakWords = new System.Collections.Generic.List<string> { "apple(58)" }
            });

            int before = document.Pages[0].Elements.Count;
            window.InsertTutorSummaryToWhiteboard(doc);
            Assert(document.Pages[0].Elements.Count == before + 1,
                "InsertTutorSummaryToWhiteboard did not add a summary card.");
            BoardElement card = document.Pages[0].Elements.Last();
            Assert(card.Content.Contains("点餐对话") && card.Content.Contains("I want two apples.") && card.Content.Contains("apple(58)"),
                "Inserted tutor summary card is missing expected fields.");

            CommandHistory history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(document.Pages[0].Elements.Count == before,
                "Undo did not remove the inserted tutor summary card.");

            // 3. Big-screen Interaction Upgrade Verification:
            // 3a. Right-dock split-screen geometry calculation (42% right dock, leaving left 58% for whiteboard)
            Rect docked = WindowDockLayoutHelper.ComputeDockedRightRect(
                new Rect(0, 0, 1920, 1080), new Rect(0, 0, 1920, 1040), widthRatio: 0.42);
            Assert(docked.Width >= 780 && docked.Width <= 840 && docked.Left > 1000 && docked.Right <= 1920,
                $"Unexpected right-docked geometry: {docked}");

            // 3b. Floating AI Companion Orb toggle + Canvas Selected-Text Quick Bar auto-show/hide
            var orbMenu = (Border)window.FindName("AiCompanionMenuPanel");
            Assert(orbMenu.Visibility == Visibility.Collapsed, "AI companion orb menu should start collapsed.");
            window.ToggleAiCompanionMenu();
            Assert(orbMenu.Visibility == Visibility.Visible, "AI companion orb menu did not expand.");
            window.ToggleAiCompanionMenu();
            Assert(orbMenu.Visibility == Visibility.Collapsed, "AI companion orb menu did not collapse.");

            BoardElement slideSentence = BoardElement.CreateText(80, 120);
            slideSentence.Content = "Good morning, class!";
            document.Pages[0].Elements.Add(slideSentence);
            Call(window, "SelectOnly", slideSentence.Id);
            Call(window, "UpdateSelectionPanel");
            var quickBar = (Border)window.FindName("CanvasTextQuickBar");
            Assert(quickBar.Visibility == Visibility.Visible,
                "CanvasTextQuickBar should appear when a single text element is selected.");

            // 3c. Dynamic Tutor Auto-Greeting respects character name & difficulty
            string begGreeting = TutorWindow.BuildAutoGreetingSentence("Michael", "🍎 颜色、数字与水果", TutorDifficultyLevel.Beginner);
            Assert(begGreeting.Contains("Michael") && begGreeting.Contains("fruit"),
                "Beginner auto-greeting did not honor character name and scenario: " + begGreeting);
            string advGreeting = TutorWindow.BuildAutoGreetingSentence("George", "🎯 中考情景交际模拟", TutorDifficultyLevel.Advanced);
            Assert(advGreeting.Contains("George") && advGreeting.Contains("oral exam"),
                "Advanced auto-greeting did not honor character name and exam scenario: " + advGreeting);
            string hsGreeting = TutorWindow.BuildAutoGreetingSentence("Emma", "🤖 人工智能与科技伦理", TutorDifficultyLevel.HighSchool);
            Assert(hsGreeting.Contains("Emma") && hsGreeting.Contains("Artificial intelligence"),
                "HighSchool auto-greeting did not honor character name and AI scenario: " + hsGreeting);
            string hsExamGreeting = TutorWindow.BuildAutoGreetingSentence("Emma", "🎓 高考听说与观点阐述", TutorDifficultyLevel.HighSchool);
            Assert(hsExamGreeting.Contains("senior high"),
                "HighSchool oral exam auto-greeting did not match senior high prompt: " + hsExamGreeting);

            // 3d. TranslationWindow -> SendToTutorPractice bridge callback
            string receivedPractice = null;
            var bridgeTrans = new TranslationWindow(new TranslationWindowServices(
                new StubPhase3TranslationService("Stub"),
                sendToTutorPractice: s => receivedPractice = s,
                ownsVoiceServices: false,
                ownsPlayback: false));
            bridgeTrans.Show();
            bridgeTrans.Hide();
            try
            {
                bridgeTrans.InputText.Text = "请打开课本";
                bridgeTrans.TranslationText.Text = "Please open your books.";
                Assert(bridgeTrans.SendCurrentEnglishToTutorPractice() &&
                    receivedPractice == "Please open your books.",
                    "TranslationWindow SendToTutorPractice bridge did not pass English text.");
            }
            finally
            {
                bridgeTrans.Close();
            }

            // 4. Preflight Check + Windows Built-in Image OCR + Built-in K12 Sample Lessons:
            // 4a. WindowsBuiltInOcrService text normalization & sentence splitting + live OCR smoke test
            Assert(WindowsBuiltInOcrService.NormalizeOcrText("丨 have three books.") == "I have three books.",
                "OCR normalization failed to fix stray CJK stroke before English word.");
            Assert(WindowsBuiltInOcrService.NormalizeOcrText("早 上 好，同学 们！") == "早上好，同学们！",
                "OCR normalization failed to collapse stray CJK spaces.");
            var splitOcr = MainWindow.SplitOcrSentences("Hello class! I have three red apples.\nDo you like bananas?");
            Assert(splitOcr.Count == 3 && splitOcr[0] == "Hello class!" && splitOcr[2] == "Do you like bananas?",
                "SplitOcrSentences did not split multi-sentence OCR text cleanly.");

            if (WindowsBuiltInOcrService.IsAvailable(out string ocrLang))
            {
                var visual = new System.Windows.Media.DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0, 0, 560, 120));
                    var ft = new System.Windows.Media.FormattedText(
                        "Hello class",
                        System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        new System.Windows.Media.Typeface("Arial"),
                        42,
                        System.Windows.Media.Brushes.Black,
                        1.0);
                    dc.DrawText(ft, new Point(28, 32));
                }
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    560, 120, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                rtb.Render(visual);
                rtb.Freeze();
                string recognized = WindowsBuiltInOcrService.RecognizeBitmapAsync(rtb, CancellationToken.None)
                    .GetAwaiter().GetResult();
                Assert(recognized.IndexOf("Hello", StringComparison.OrdinalIgnoreCase) >= 0 &&
                       recognized.IndexOf("class", StringComparison.OrdinalIgnoreCase) >= 0,
                    $"Live Windows OCR ({ocrLang}) failed to read rendered English bitmap: '{recognized}'");
            }

            // 4b. Selecting an image on MainWindow switches CanvasTextQuickBar into Image-OCR mode
            BoardElement imgEl = BoardElement.CreateImage("asset-ocr-test-1", 120, 120, 240, 160);
            document.Pages[0].Elements.Add(imgEl);
            Call(window, "SelectOnly", imgEl.Id);
            Call(window, "UpdateSelectionPanel");
            var quickSpeakBtn = (Button)window.FindName("CanvasQuickSpeakButton");
            var quickTransBtn = (Button)window.FindName("CanvasQuickTranslateButton");
            var quickPracticeBtn = (Button)window.FindName("CanvasQuickPracticeButton");
            var orbPracticeBtn = (Button)window.FindName("AiOrbPracticeSelectedButton");
            Assert(quickBar.Visibility == Visibility.Visible &&
                   (quickSpeakBtn.Content as string) == "🔊 识字朗读" &&
                   (quickTransBtn.Content as string) == "🌐 识字互译" &&
                   (quickPracticeBtn.Content as string) == "🎯 识字跟读" &&
                   orbPracticeBtn.IsEnabled &&
                   (orbPracticeBtn.Content as string) == "🎯 图片识字跟读",
                "Selecting a canvas image did not switch the quick bar and companion orb into OCR mode.");

            // 4c. Built-in 3 K12 Sample .docx Lessons auto-materialize & import cleanly
            string sampleTempRoot = Path.Combine(Path.GetTempPath(), "wb-samples-" + Guid.NewGuid().ToString("N"));
            try
            {
                var samples = SampleLessonCatalog.EnsureAndListLessons(sampleTempRoot);
                Assert(samples.Count == 3, "Expected 3 built-in K12 sample lessons.");
                Assert(samples[0].RecommendedDifficulty == TutorDifficultyLevel.Beginner &&
                       samples[1].RecommendedDifficulty == TutorDifficultyLevel.Intermediate &&
                       samples[2].RecommendedDifficulty == TutorDifficultyLevel.Advanced,
                    "Sample lessons should span Beginner, Intermediate, and Advanced difficulties.");
                foreach (SampleLessonDescriptor desc in samples)
                {
                    Assert(File.Exists(desc.FilePath), "Sample .docx file was not materialized: " + desc.FilePath);
                    TutorTranscriptDocument imported = SampleLessonCatalog.BuildLessonDocument(desc);
                    Assert(imported.ImportedAsLessonMaterial && imported.Turns.Count >= 6,
                        $"Sample lesson '{desc.DisplayTitle}' did not import as a 6+ sentence lesson.");
                }

                // 4d. ClassroomPreflightService offline diagnostic + ClassroomPreflightWindow instantiation
                ClassroomPreflightReport report = ClassroomPreflightService.RunAsync(
                    sampleTempRoot, sampleTempRoot, null, null, CancellationToken.None, skipNetworkProbe: true)
                    .GetAwaiter().GetResult();
                Assert(report.Items.Count == 6 && report.FormatReportText().Contains("一键课堂体检报告"),
                    $"Unexpected preflight report items count: {report.Items.Count}");
                var preflightWin = new ClassroomPreflightWindow(sampleTempRoot, sampleTempRoot, null, null);
                Assert(preflightWin != null, "ClassroomPreflightWindow failed to instantiate.");

                // 4e. Dedicated HY-MT1.5 opt-in setting defaults to OFF (use Gemma/tutor) and persists across reloads
                string apiSettingsPath = Path.Combine(sampleTempRoot, "translation-api.json");
                var apiStore = new TranslationApiSettingsStore(apiSettingsPath);
                Assert(!apiStore.UseDedicatedHunyuanTranslator,
                    "UseDedicatedHunyuanTranslator should default to false.");
                apiStore.Save(new OpenAiCompatibleTranslationOptions(false, "https://api.deepseek.com/v1", "sk-test", "deepseek-chat"),
                    useDedicatedHunyuanTranslator: true);
                Assert(apiStore.UseDedicatedHunyuanTranslator,
                    "UseDedicatedHunyuanTranslator should become true after saving.");

                // Toggling online mode without specifying HY-MT flag must preserve UseDedicatedHunyuanTranslator
                apiStore.Save(new OpenAiCompatibleTranslationOptions(true, "https://api.deepseek.com/v1", "sk-test", "deepseek-chat"));
                var reloadedStore = new TranslationApiSettingsStore(apiSettingsPath);
                Assert(reloadedStore.UseDedicatedHunyuanTranslator && reloadedStore.Load().Enabled,
                    "Reloaded TranslationApiSettingsStore lost UseDedicatedHunyuanTranslator preference.");

                // Dialog reflects persisted setting and disables checkbox cleanly when HY-MT is absent
                var dlgBoth = new TranslationApiSettingsDialog(reloadedStore, hasDedicatedHunyuanModel: true, hasLocalTutorModel: true);
                Assert(dlgBoth.UseHunyuanTranslatorCheckBox.IsEnabled && dlgBoth.UseHunyuanTranslatorCheckBox.IsChecked == true,
                    "Settings dialog did not reflect enabled HY-MT setting.");
                var dlgNoHunyuan = new TranslationApiSettingsDialog(reloadedStore, hasDedicatedHunyuanModel: false, hasLocalTutorModel: true);
                Assert(!dlgNoHunyuan.UseHunyuanTranslatorCheckBox.IsEnabled && dlgNoHunyuan.UseHunyuanTranslatorCheckBox.IsChecked == false,
                    "Settings dialog should disable HY-MT checkbox when HY-MT model is absent.");

                // TutorProcessService routing: default OFF uses tutor model, ON uses HY-MT, HY-MT-only auto-falls-back
                string localModelRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ltpara", "Whiteboard", "Models", "ClassroomAi");
                string realTutorDir = Path.Combine(localModelRoot, "Tutor");
                if (TutorProcessService.HasTutorModelFile(realTutorDir))
                {
                    bool hyEnabled = false;
                    using (var procSvc = new TutorProcessService(realTutorDir, () => hyEnabled))
                    {
                        Assert(!procSvc.ShouldUseDedicatedTranslator,
                            "With HY-MT setting OFF and tutor model present, ShouldUseDedicatedTranslator must be false.");
                        hyEnabled = true;
                        Assert(procSvc.ShouldUseDedicatedTranslator == procSvc.IsDedicatedTranslatorAvailable,
                            "With HY-MT setting ON, ShouldUseDedicatedTranslator should match IsDedicatedTranslatorAvailable.");
                    }
                }
            }
            finally
            {
                try { if (Directory.Exists(sampleTempRoot)) Directory.Delete(sampleTempRoot, true); } catch { }
            }

            // 5. Demo Polish Pack (#1 Word Flashcard + #2 4K High-DPI/Touch + #3 Solid Geometry Snapshot):
            // 5a. Interactive Word Flashcard creation, front/back flip, spoken text extraction, and Undo
            var flashcardData = new WordFlashcardData
            {
                Word = "apple",
                Phonetic = "ˈæp.əl",
                Translation = "n. 苹果",
                ExampleSentence = "I have three red apples.",
                ShowingBack = false
            };
            int countBeforeFlashcard = document.Pages[0].Elements.Count;
            BoardElement flashcardEl = window.InsertWordFlashcardToWhiteboard(flashcardData);
            Assert(flashcardEl != null &&
                   WordFlashcardHelper.IsFlashcard(flashcardEl) &&
                   flashcardEl.FillColor == WordFlashcardHelper.FrontFillColor &&
                   flashcardEl.Content.Contains("apple") &&
                   !flashcardEl.Content.Contains("n. 苹果") &&
                   WordFlashcardHelper.GetSpokenText(flashcardEl) == "apple",
                "Inserted Word Flashcard did not render front face cleanly.");

            Call(window, "SelectOnly", flashcardEl.Id);
            Call(window, "UpdateSelectionPanel");
            var flipBtn = (Button)window.FindName("CanvasQuickFlipCardButton");
            Assert(flipBtn.Visibility == Visibility.Visible && (flipBtn.Content as string) == "🔄 翻面看释义",
                "CanvasQuickFlipCardButton did not appear for selected Word Flashcard.");
            Assert(flipBtn.Height >= 38 && quickSpeakBtn.Height >= 38,
                "Canvas quick bar touch target height should be >= 38 DIP for smart blackboards.");

            Assert(window.FlipSelectedFlashcard(), "FlipSelectedFlashcard returned false.");
            Assert(flashcardEl.FillColor == WordFlashcardHelper.BackFillColor &&
                   flashcardEl.Content.Contains("n. 苹果") &&
                   flashcardEl.Content.Contains("I have three red apples.") &&
                   (flipBtn.Content as string) == "🔄 翻回单词",
                "Flipping Word Flashcard did not reveal back face and update capsule label.");

            history.Undo(); // Undo flip -> back to front
            Assert(flashcardEl.FillColor == WordFlashcardHelper.FrontFillColor,
                "Undo did not revert flashcard flip back to front face.");
            history.Undo(); // Undo insert -> removed
            Assert(document.Pages[0].Elements.Count == countBeforeFlashcard,
                "Undo did not remove inserted Word Flashcard.");

            // 5b. TranslationWindow dictionary card -> PinActiveDictionaryWordAsFlashcard callback
            WordFlashcardData pinnedFromTrans = null;
            var flashTransWin = new TranslationWindow(new TranslationWindowServices(
                new StubPhase3TranslationService("Stub"),
                insertWordFlashcard: d => pinnedFromTrans = d,
                ownsVoiceServices: false,
                ownsPlayback: false));
            flashTransWin.Show();
            flashTransWin.Hide();
            try
            {
                flashTransWin.UpdateWordDictionaryCard("apple", "苹果");
                Assert(flashTransWin.PinActiveDictionaryWordAsFlashcard() &&
                       pinnedFromTrans != null &&
                       string.Equals(pinnedFromTrans.Word, "apple", StringComparison.OrdinalIgnoreCase),
                    "TranslationWindow dictionary flashcard bridge failed.");
            }
            finally
            {
                flashTransWin.Close();
            }

            // 5c. 4K High-DPI (150% / 200%) compact DIP clamping & Anti-mistouch threshold
            Rect tightWorkArea = new Rect(0, 0, 1280, 680); // 1920x1080 @ 150% DPI
            Rect dockedTight = WindowDockLayoutHelper.ComputeDockedRightRect(tightWorkArea, tightWorkArea, 0.44, 520);
            Assert(dockedTight.Width <= tightWorkArea.Width - 16 &&
                   dockedTight.Height <= tightWorkArea.Height - 16 &&
                   dockedTight.Left >= tightWorkArea.Left &&
                   dockedTight.Bottom <= tightWorkArea.Bottom,
                $"High-DPI right-docked rect overflowed compact work area: {dockedTight}");
            Rect dialogClamped = WindowDockLayoutHelper.ComputeClampedDialogRect(tightWorkArea, 960, 820);
            Assert(dialogClamped.Width <= tightWorkArea.Width - 24 &&
                   dialogClamped.Height <= tightWorkArea.Height - 24,
                $"High-DPI dialog rect overflowed compact work area: {dialogClamped}");
            Assert(MainWindow.OrbDragThresholdDip >= 12.0,
                "AI companion orb anti-mistouch drag threshold should be >= 12 DIP.");

            // 5d. Solid Geometry high-DPI snapshot rendering, touch toolbar height, and whiteboard insertion + Undo
            var solidState = SolidGeometry.Core.Models.SolidGeometryState.CreateDefault();
            solidState.ShowThreeViews = true;
            var solidWorkspace = new SolidGeometry.Wpf.SolidGeometryWorkspace(solidState, interactive: true);
            Assert(solidWorkspace.Toolbar.SnapshotButton != null && solidWorkspace.Toolbar.SnapshotButton.Height >= 36,
                "SolidGeometryToolbar snapshot button missing or touch height < 36 DIP.");
            Assert(SolidGeometry.Wpf.SolidGeometryWorkspace.BuildSnapshotTitle(solidState) == "正方体_三视图定格",
                "Unexpected SolidGeometry snapshot title.");
            var solidBitmap = solidWorkspace.RenderSnapshot(2.0);
            Assert(solidBitmap != null && solidBitmap.PixelWidth >= 600 && solidBitmap.PixelHeight >= 400,
                "SolidGeometryWorkspace.RenderSnapshot did not produce a crisp high-DPI bitmap.");

            int beforeSolidSnap = document.Pages[0].Elements.Count;
            BoardElement snapEl = window.InsertSolidGeometrySnapshotToBoard(null, solidBitmap, "正方体_三视图定格");
            Assert(snapEl != null && snapEl.Type == BoardElementType.Image &&
                   document.Pages[0].Elements.Count == beforeSolidSnap + 1,
                "InsertSolidGeometrySnapshotToBoard did not insert image element onto active page.");
            window.UpdateCanvasTextQuickBar();
            Assert(((FrameworkElement)window.FindName("CanvasTextQuickBar")).Visibility == Visibility.Collapsed,
                "Solid geometry snapshot should NOT trigger the English OCR reading/translation quick bar.");
            history.Undo();
            Assert(document.Pages[0].Elements.Count == beforeSolidSnap,
                "Undo did not remove the inserted solid geometry snapshot image.");

            // 6. Product-Grade UI Typography & Golden Proportion Verification:
            Assert(System.Windows.Media.TextOptions.GetTextFormattingMode(window) == System.Windows.Media.TextFormattingMode.Display &&
                   System.Windows.Media.TextOptions.GetTextRenderingMode(window) == System.Windows.Media.TextRenderingMode.ClearType &&
                   window.UseLayoutRounding && window.SnapsToDevicePixels,
                "MainWindow should enforce Display ClearType typography and pixel-snapped layout rounding.");
            var pageCol = (ColumnDefinition)window.FindName("PagePanelColumn");
            var propCol = (ColumnDefinition)window.FindName("PropertiesPanelColumn");
            Assert(pageCol.Width.Value <= 200 && propCol.Width.Value <= 264,
                $"Sidebars should keep balanced proportions to maximize canvas area (got {pageCol.Width.Value} / {propCol.Width.Value}).");

            // 6b. Approved Flagship UI Components: Duotone Toolbar, Hero Pills, Visual Chalkboard Swatch + Auto White Chalk, 1-Tap Teaching Ink Dots, Home Hero Cards
            Assert(window.FindName("MediaMenuButton") is Button &&
                   window.FindName("HeroSolidGeometryButton") is Button &&
                   window.FindName("HeroAiEnglishButton") is Button &&
                   window.FindName("TeachingQuickInkYellow") is Button &&
                   window.FindName("TeachingAiDockButton") is Button,
                "Flagship duotone toolbar / hero pills / teaching dock quick-ink controls missing.");

            window.ApplyBoardThemeSwatch("#FF173B31");
            Assert(string.Equals(document.Pages[0].BackgroundColor, "#FF173B31", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(Get<string>(window, "_activePenColor"), "#FFFFFFFF", StringComparison.OrdinalIgnoreCase),
                "Selecting nano-chalkboard swatch did not apply dark green background and auto-select white chalk.");
            history.Undo();
            Assert(string.Equals(document.Pages[0].BackgroundColor, "#FFFFFFFF", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(Get<string>(window, "_activePenColor"), "#FF202733", StringComparison.OrdinalIgnoreCase),
                "Undo did not revert board theme swatch and auto-restore dark pen for light background.");

            // Verify opening a document whose default page is already dark auto-selects white pen
            var darkDoc = BoardDocument.CreateNew();
            darkDoc.Pages[0].BackgroundColor = "#FF173B31";
            var darkWin = CreateWindow(darkDoc, new RecoveryStore(Path.Combine(_directory, "dark-default-pen")), () => MessageBoxResult.Cancel);
            Assert(string.Equals(Get<string>(darkWin, "_activePenColor"), "#FFFFFFFF", StringComparison.OrdinalIgnoreCase),
                "Opening a dark-background board did not default pen color to white.");

            var homeCheck = new HomeWindow();
            Assert(homeCheck.FindName("QuickNewCoursewareCard") is Button &&
                   homeCheck.FindName("QuickAiEnglishCard") is Button &&
                   homeCheck.FindName("QuickSolidGeometryCard") is Button &&
                   homeCheck.FindName("HomePreflightCardButton") is Button,
                "HomeWindow hero quick-launch cards or preflight card missing.");
        }

        private static byte[] BuildMinimalPcm16Wav(int sampleRate, int sampleCount)
        {
            int dataBytes = sampleCount * 2;
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var writer = new BinaryWriter(ms, Encoding.ASCII))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataBytes);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataBytes);
                for (int i = 0; i < sampleCount; i++)
                    writer.Write((short)(Math.Sin(i * 2.0 * Math.PI * 220.0 / sampleRate) * 4000));
                return ms.ToArray();
            }
        }

        private sealed class StubPhase3TranslationService : ITranslationService
        {
            private readonly string _provider;
            public int CallCount { get; private set; }
            public StubPhase3TranslationService(string provider) => _provider = provider;

            public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
            {
                CallCount++;
                string src = (request.Text ?? string.Empty).Trim();
                bool hasChinese = src.Any(c => c >= 0x4E00 && c <= 0x9FFF);
                TranslationDirection applied = request.Direction == TranslationDirection.Auto
                    ? (hasChinese ? TranslationDirection.ChineseToEnglish : TranslationDirection.EnglishToChinese)
                    : request.Direction;

                string output;
                if (src.Contains("第十二页")) output = "Please turn to page twelve.";
                else if (src.Contains("open your books")) output = "同学们好，请打开课本。";
                else if (applied == TranslationDirection.EnglishToChinese) output = "请翻到第十二页。";
                else output = "Translated English";

                return Task.FromResult(new TranslationResult(
                    request, output, applied, TranslationStatus.Translated,
                    TimeSpan.FromMilliseconds(15), _provider));
            }

            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class StubPhase3SpeechRecognitionService : ISpeechRecognitionService
        {
            private readonly string _text;
            public StubPhase3SpeechRecognitionService(string text) => _text = text;
            public Task<SpeechRecognitionResult> TranscribeAsync(SpeechRecognitionRequest request, CancellationToken cancellationToken)
            {
                return Task.FromResult(new SpeechRecognitionResult(
                    request, _text, SpeechLanguage.Chinese, Array.Empty<SpeechSegment>(), TimeSpan.FromMilliseconds(20)));
            }
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class StubPhase3SpeechSynthesisService : ILocalSpeechSynthesisService
        {
            public System.Collections.Generic.List<string> SpokenTexts { get; } = new System.Collections.Generic.List<string>();
            public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
            {
                SpokenTexts.Add(text);
                var clip = new AudioClip(new byte[3200], 16000, 1, 16, TimeSpan.FromMilliseconds(100));
                return Task.FromResult(new SpeechSynthesisResult(clip, text, TimeSpan.FromMilliseconds(5)));
            }
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class StubPhase3AudioPlaybackService : IAudioPlaybackService
        {
            public bool IsPlaying { get; private set; }
            public TimeSpan PlaybackPosition => TimeSpan.Zero;
            public TimeSpan PlaybackDuration => TimeSpan.FromMilliseconds(100);
            public int PlayCount { get; private set; }
            public Task PlayAsync(AudioClip clip, CancellationToken cancellationToken)
            {
                PlayCount++;
                return Task.CompletedTask;
            }
            public void Stop() => IsPlaying = false;
            public void Dispose() { }
        }

        private sealed class StubPhase3AudioCaptureService : IAudioCaptureService
        {
            public event EventHandler<AudioLevelChangedEventArgs> LevelChanged { add { } remove { } }
            public bool IsRecording { get; private set; }
            public string DeviceName => "Stub Mic";
            public void StartRecording() => IsRecording = true;
            public Task<AudioClip> GetSnapshotAsync(CancellationToken cancellationToken) =>
                Task.FromResult(new AudioClip(new byte[32000], 16000, 1, 16, TimeSpan.FromSeconds(1)));
            public Task<AudioClip> StopRecordingAsync(CancellationToken cancellationToken)
            {
                IsRecording = false;
                return Task.FromResult(new AudioClip(new byte[48000], 16000, 1, 16, TimeSpan.FromSeconds(1.5)));
            }
            public void CancelRecording() => IsRecording = false;
            public void Dispose() { }
        }
    }
}

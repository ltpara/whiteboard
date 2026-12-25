using System;
using System.Collections;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Wpf;
using FunctionGraph.Core.Models;
using FunctionGraph.Wpf;
using SolidGeometry.Core.Models;
using SolidGeometry.Wpf;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void TutorRecordingKeepsStudentIdentity()
        {
            foreach (bool confirm in new[] { false, true })
            foreach (string originalName in new[] { "Alice", string.Empty })
            {
                var recognition = new CoverageRecognition { Delay = true };
                var tutor = CreateCoverageTutor(recognition, new CoverageCapture());
                Task finish = null;
                try
                {
                    tutor.ActiveStudentTextBox.Text = originalName;
                    tutor.ConfirmBeforeSendCheckBox.IsChecked = confirm;
                    WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                    tutor.ActiveStudentTextBox.Text = "Bob";
                    finish = (Task)Call(tutor, "FinishRecordingAsync");
                    Assert(!finish.IsCompleted && recognition.Calls == 1, "Recording did not reach delayed recognition.");
                    recognition.Complete("I have three books.");
                    WaitForTask(finish);
                    if (confirm)
                    {
                        tutor.ActiveStudentTextBox.Text = "Charlie";
                        Call(tutor, "CommitPendingVoiceReview");
                        WaitAiBackground(tutor);
                    }
                    TutorTranscriptDocument transcript = tutor.BuildTranscriptDocument();
                    Assert(transcript.Turns.Single(turn => turn.Role == "Student").StudentName == originalName,
                        "Recording or recognition review reassigned the recorded student's name.");
                }
                finally
                {
                    if (finish != null && !finish.IsCompleted)
                    {
                        recognition.Complete("I have three books.");
                        WaitForTask(finish);
                    }
                    tutor.Close();
                    WaitForTask(tutor.ShutdownCleanupTask);
                }
            }
        }

        private static void TutorPracticeResultsRespectTargetChanges()
        {
            foreach (bool exitThenSameSentence in new[] { false, true })
            {
                var pronunciation = new CoveragePronunciation { Delay = true, Summary = CoverageScore() };
                var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), pronunciation);
                Task finish = null;
                try
                {
                    const string original = "I have three books.";
                    tutor.EnterPracticeModeFromExternal(original);
                    WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                    finish = (Task)Call(tutor, "FinishRecordingAsync");
                    Assert(!finish.IsCompleted, "Practice assessment did not pause.");
                    if (exitThenSameSentence) Call(tutor, "ExitPracticeMode");
                    string next = exitThenSameSentence ? original : "The weather is sunny.";
                    object card = Call(tutor, "AddMessageCard", ClassroomRole.Tutor, next, false, null, SpeechLanguage.English);
                    Call(tutor, "FollowAlong_Click", new Button { Tag = card }, new RoutedEventArgs());
                    Assert(Get<string>(tutor, "_practiceReference") == next, "The next practice target was not selected.");
                    pronunciation.Complete();
                    WaitForTask(finish);
                    Assert(Get<string>(tutor, "_practiceReference") == next && tutor.PracticeBanner.Visibility == Visibility.Visible &&
                        Get<int>(tutor, "_energyStars") == 0, "An old assessment changed or closed the new practice target.");
                }
                finally
                {
                    if (finish != null && !finish.IsCompleted) { pronunciation.Complete(); WaitForTask(finish); }
                    tutor.Close();
                    WaitForTask(tutor.ShutdownCleanupTask);
                }
            }
            var recognition = new CoverageRecognition { Delay = true };
            var recognizingTutor = CreateCoverageTutor(recognition, new CoverageCapture());
            Task recognitionFinish = null;
            try
            {
                recognizingTutor.EnterPracticeModeFromExternal("I have three books.");
                WaitForTask((Task)Call(recognizingTutor, "StartRecordingAsync"));
                recognitionFinish = (Task)Call(recognizingTutor, "FinishRecordingAsync");
                recognizingTutor.EnterPracticeModeFromExternal("The weather is sunny.");
                recognition.Complete("I have three books.");
                WaitForTask(recognitionFinish);
                Assert(Get<string>(recognizingTutor, "_practiceReference") == "The weather is sunny." &&
                    recognizingTutor.BuildTranscriptDocument().StudentTurnCount == 0,
                    "Recognition assessed a recording against a subsequently selected target.");
            }
            finally
            {
                if (recognitionFinish != null && !recognitionFinish.IsCompleted) { recognition.Complete("I have three books."); WaitForTask(recognitionFinish); }
                recognizingTutor.Close();
                WaitForTask(recognizingTutor.ShutdownCleanupTask);
            }
        }

        private static void TutorPkTargetsRemainConsistent()
        {
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture());
            try
            {
                tutor.EnterPracticeModeFromExternal("I have three books.");
                tutor.StartPkMode();
                Assert(tutor.RecordPkAttempt("Alice", CoverageScore()), "The first PK score was not recorded.");
                tutor.EnterPracticeModeFromExternal("I have three books.");
                Assert(Get<bool>(tutor, "_isPkModeActive") && tutor.BuildPkAwardDocument().Turns.Count == 1,
                    "Reselecting the same sentence cleared PK attempts.");
                tutor.EnterPracticeModeFromExternal("The weather is sunny.");
                Assert(!Get<bool>(tutor, "_isPkModeActive") && Get<IEnumerable>(tutor, "_pkScores").Cast<object>().Count() == 0,
                    "Changing the sentence retained another sentence's PK scores.");
                tutor.StartPkMode();
                tutor.RecordPkAttempt("Bob", CoverageScore());
                TutorTranscriptDocument award = tutor.BuildPkAwardDocument();
                Assert(award.Turns.Count == 1 && award.Turns[0].StudentName == "Bob" && award.Turns[0].PracticeReference == "The weather is sunny.",
                    "A PK award attributed an old score to the new sentence.");
                Assert(!(bool)Call(tutor, "RecordPkAttemptForReference", "Alice", CoverageScore(), "I have three books."),
                    "PK accepted an offline score for a different reference sentence.");
            }
            finally { tutor.Close(); WaitForTask(tutor.ShutdownCleanupTask); }
        }

        private static void TutorImportedTranscriptKeepsStudentNames()
        {
            foreach (string extension in new[] { ".json", ".docx" })
            {
                var original = new TutorTranscriptDocument();
                foreach (string name in new[] { "Alice", "Bob", string.Empty })
                    original.Turns.Add(new TutorTranscriptTurn
                    {
                        Role = "Student", StudentName = name, SpeakerLabel = string.IsNullOrEmpty(name) ? "学生" : "学生 · " + name,
                        Text = "I like apples.", PronunciationOverallScore = 95
                    });
                string path = Path.Combine(_directory, "student-identity" + extension);
                TutorTranscriptCodec.ExportToFile(original, path);
                var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture());
                try
                {
                    tutor.ActiveStudentTextBox.Text = "Current student";
                    Assert(tutor.LoadImportedTranscript(TutorTranscriptCodec.ImportFromFile(path)) == 3, "Transcript import lost a turn.");
                    TutorTranscriptDocument restored = tutor.BuildTranscriptDocument();
                    Assert(restored.Turns.Select(turn => turn.StudentName).SequenceEqual(new[] { "Alice", "Bob", string.Empty }) &&
                        restored.BuildStudentLeaderboard().Count == 3 && restored.Turns[0].SpeakerLabel.Contains("Alice"),
                        "Imported student names or leaderboard groups were replaced by the current student.");
                }
                finally { tutor.Close(); WaitForTask(tutor.ShutdownCleanupTask); }
            }
        }

        private static void SolidAnimationsCommitInterruptedChanges()
        {
            var original = SolidGeometryState.CreateDefault(SolidGeometry.Core.Models.SolidGeometryKind.Cube);
            var viewport = new SolidGeometryViewport(original, true);
            var history = new CommandHistory();
            SolidGeometryState saved = original.Clone();
            int commits = 0;
            viewport.StateCommitted += (sender, args) =>
            {
                commits++;
                history.Execute(new UndoableCommand(args.OperationName,
                    () => saved = args.Current.Clone(), () => saved = args.Previous.Clone()));
            };
            viewport.AnimateUnfoldTo(1.0);
            SetAiField(viewport, "_animStartUtc", DateTime.UtcNow.AddMilliseconds(-250));
            Call(viewport, "AnimTimer_Tick", null, EventArgs.Empty);
            double partial = viewport.State.UnfoldProgress;
            Assert(partial > 0 && partial < 1, "Unfold animation did not reach an intermediate state.");
            viewport.AnimateToViewPreset(SolidViewPreset.Front);
            SetAiField(viewport, "_animStartUtc", DateTime.UtcNow.AddSeconds(-1));
            Call(viewport, "AnimTimer_Tick", null, EventArgs.Empty);
            Assert(commits == 2 && Math.Abs(saved.UnfoldProgress - partial) < 1e-10, "An interrupted animation was not committed.");
            history.Undo();
            Assert(Math.Abs(saved.UnfoldProgress - partial) < 1e-10, "Undoing the view change lost the interrupted unfold state.");
            history.Undo();
            Assert(saved.ToJson() == original.ToJson(), "Undo could not return to the state before both animations.");
            history.Redo(); history.Redo();
            Assert(Math.Abs(saved.UnfoldProgress - partial) < 1e-10 && saved.YawDegrees == 0, "Redo did not restore both animation changes.");

            var workspace = new SolidGeometryWorkspace(original, true);
            var changes = new System.Collections.Generic.List<SolidGeometryStateChangedEventArgs>();
            workspace.StateCommitted += (sender, args) => changes.Add(args);
            workspace.Viewport.AnimateUnfoldTo(1);
            SetAiField(workspace.Viewport, "_animStartUtc", DateTime.UtcNow.AddMilliseconds(-250));
            Call(workspace.Viewport, "AnimTimer_Tick", null, EventArgs.Empty);
            workspace.Toolbar.KindSelector.SelectedIndex = (int)SolidGeometry.Core.Models.SolidGeometryKind.Cuboid;
            Assert(changes.Count == 2 && changes[0].Previous.UnfoldProgress == 0 &&
                changes[1].Current.Kind == SolidGeometry.Core.Models.SolidGeometryKind.Cuboid &&
                workspace.State.Kind == SolidGeometry.Core.Models.SolidGeometryKind.Cuboid && workspace.State.UnfoldProgress == 0,
                "Committing a pending animation overwrote the subsequent toolbar edit.");
        }

        private static void FunctionDisplaySettingsSurviveBoardRoundTrip()
        {
            var workspace = new FunctionToolWorkspace();
            workspace.LoadFormula("sin(x)");
            Get<Button>(workspace, "_piTickToggleButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Get<Button>(workspace, "_keyPointToggleButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(!workspace.PlotCanvas.Viewport.UsePiTicks && !workspace.PlotCanvas.ShowKeyPoints, "Display toggles did not turn off.");
            BoardFunctionGraph graph = MainWindow.BuildBoardFunctionGraphFromCurve(workspace.ActiveCurve, workspace.PlotCanvas.Viewport);
            var document = BoardDocument.CreateNew("function display settings");
            BoardElement element = BoardElement.CreateFunctionGraph(20, 20);
            element.FunctionGraph = graph.Clone();
            document.Pages[0].Elements.Add(element);
            string path = Path.Combine(_directory, "function-display-settings.wboard");
            new BoardDocumentStore().Save(path, document);
            using (BoardDocument reopened = new BoardDocumentStore().Open(path))
            {
                BoardFunctionGraph restoredGraph = reopened.Pages[0].Elements.Single().FunctionGraph;
                FunctionCurveState restoredCurve = FunctionCurveState.FromJson(restoredGraph.CurveStateJson);
                Assert(restoredGraph.UsePiTicks == false && !restoredCurve.ShowKeyPoints, "Whiteboard persistence reset display toggles.");
                workspace.LoadCurveState(restoredCurve, new FunctionViewportState { UsePiTicks = restoredGraph.UsePiTicks.Value });
                Assert(!workspace.PlotCanvas.Viewport.UsePiTicks && !workspace.PlotCanvas.ShowKeyPoints, "Reopening a saved curve reset display toggles.");
            }
            var legacy = new BoardFunctionGraph { Expression = "sin(x)" };
            Assert(legacy.UsePiTicks == null && legacy.Clone().UsePiTicks == null, "Legacy automatic tick selection was changed.");
            workspace.LoadFormula("1e-7*x+2");
            TextBox slopeBox = Get<System.Collections.Generic.Dictionary<string, TextBox>>(workspace, "_paramValueBoxes")["k"];
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.TryParseParameterValue(slopeBox.Text, out double displayedSlope) &&
                displayedSlope == 1e-7, "The parameter box displayed a nonzero small coefficient as zero.");
            slopeBox.Text = "1e-12";
            slopeBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, slopeBox));
            Assert(workspace.ActiveCurve.GetParam("k") == 1e-12, "Manual parameter input discarded a small coefficient.");
            BoardFunctionGraph smallGraph = MainWindow.BuildBoardFunctionGraphFromCurve(workspace.ActiveCurve);
            Assert(Math.Abs(BoardFunctionExpression.Parse(smallGraph.Expression).Evaluate(50000, smallGraph) - 2.00000005) < 1e-14,
                "The legacy board expression discarded a small coefficient.");
        }

        private static void VerifyHostFunctionTinyParameter(Type functionCardType)
        {
            object card = Activator.CreateInstance(functionCardType, new object[]
                { FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildLinearCurve(1e-7, 2), null, false });
            var boxes = Get<System.Collections.Generic.Dictionary<string, TextBox>>(card, "_valueBoxes");
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.TryParseParameterValue(boxes["k"].Text, out double displayed) && displayed == 1e-7,
                "The standalone host displayed a small parameter as zero.");
            boxes["k"].Text = "1e-12";
            boxes["k"].RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, boxes["k"]));
            var curve = (FunctionCurveState)functionCardType.GetProperty("Curve").GetValue(card);
            Assert(curve.GetParam("k") == 1e-12, "The standalone host discarded a small typed parameter.");
        }
    }
}

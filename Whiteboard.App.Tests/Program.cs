using ClassroomAi.Wpf;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.Win32;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly List<MainWindow> Windows = new List<MainWindow>();
        private static string _directory;

        [STAThread]
        private static int Main(string[] args)
        {
            _directory = Path.Combine(Path.GetTempPath(), "Whiteboard-App-Tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            var app = new App();
            app.InitializeComponent();
            System.Threading.SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            try
            {
                if (args.Contains("--offline-tts-model-only"))
                {
                    int index = Array.IndexOf(args, "--offline-tts-model-only");
                    if (index + 1 >= args.Length)
                        throw new ArgumentException("Supply the path to the built TeachingBoard.Host.exe.");
                    OfflineSpeechHostsUseInstalledModels(args[index + 1]);
                    Console.WriteLine("Offline speech host model checks passed.");
                    return 0;
                }
                int hostTestIndex = Array.IndexOf(args, "--teaching-board-host-only");
                if (hostTestIndex >= 0)
                {
                    if (hostTestIndex + 1 >= args.Length)
                        throw new ArgumentException("Supply the path to the built TeachingBoard.Host.exe.");
                    ConversationScoringCancelsAfterTurnEnds();
                    WindowsArgumentQuotingPreservesTrailingBackslashes();
                    HostDisposesTutorServicesWhenInitializationIsAbandoned(args[hostTestIndex + 1]);
                    Console.WriteLine("Tutor session and teaching board host lifecycle checks passed.");
                    return 0;
                }
                if (args.Contains("--ai-only"))
                {
                    WindowsArgumentQuotingPreservesTrailingBackslashes();
                    RunAiEnglishVerificationSuite();
                    return 0;
                }
                if (args.Contains("--exercises-only"))
                {
                    ClassroomExerciseEditorAndWindows();
                    ExerciseEditorSupportsDraftRowsAndCancellation();
                    SharedActivityDragDropDispatchesOnlyClassroomCards();
                    MatchActivitySelectionDoesNotRevealAnswers();
                    ChoiceActivityRunsFeedbackAcrossQuestions();
                    Console.WriteLine("Classroom exercise checks passed.");
                    return 0;
                }
                if (args.Contains("--maps-only"))
                {
                    TreeEditingAndPresentation();
                    MindMapsAndSubjectToolsAreGroupedAndUndoable();
                    Console.WriteLine("Mind map checks passed.");
                    return 0;
                }
                if (args.Contains("--tables-only"))
                {
                    TableEditingAndSpreadsheetPaste();
                    Console.WriteLine("Table editing checks passed.");
                    return 0;
                }
                if (args.Contains("--shapes-only"))
                {
                    RotationAndSnapGuides();
                    ShapeTextAndAppearance();
                    ShapeGradientsRenderAndRoundTrip();
                    VectorGalleryAndCustomPaths();
                    Console.WriteLine("Vector drawing checks passed.");
                    return 0;
                }
                if (args.Contains("--pictures-only"))
                {
                    PictureEditingPreservesOriginal();
                    ObjectMasksSurviveUndoAndReset();
                    ClassroomClonesKeepSourceIndependent();
                    Console.WriteLine("Picture and classroom object checks passed.");
                    return 0;
                }
                if (args.Contains("--formulas-only"))
                {
                    FormulaEditorSupportsStructuredInputAndValidation();
                    FormulaObjectsEditCopyRenderAndUndo();
                    FormulaMatrixRendersAndPersists();
                    Console.WriteLine("Formula editor checks passed.");
                    return 0;
                }
                if (args.Contains("--rulers-only"))
                {
                    RulersMoveRotateAndSnapDrawing();
                    Console.WriteLine("Ruler checks passed.");
                    return 0;
                }
                if (args.Contains("--instruments-only"))
                {
                    ProtractorAndCompassToolsWork();
                    Console.WriteLine("Protractor and compass checks passed.");
                    return 0;
                }
                if (args.Contains("--function-graphs-only"))
                {
                    FunctionDisplaySettingsSurviveBoardRoundTrip();
                    FunctionGraphEditorPreviewsAndValidates();
                    FunctionGraphObjectsEditCopyRenderAndUndo();
                    FunctionToolHandwritingPrintedPlotSlidersAndBoardIntegration();
                    FunctionParameterTextFormattingPreservesPrecision();
                    FunctionGraphLegacyFallbackAndCorruptionGuard();
                    AllSupportedFunctionExpressionsRender();
                    Console.WriteLine("Function graph checks passed.");
                    return 0;
                }
                if (args.Contains("--dynamic-geometry-only"))
                {
                    DynamicGeometryIsInteractiveUndoableAndPersistent();
                    Console.WriteLine("Dynamic geometry checks passed.");
                    return 0;
                }
                if (args.Contains("--solid-geometry-only"))
                {
                    SolidAnimationsCommitInterruptedChanges();
                    BoxRecognitionRejectsChangedSourceStrokes();
                    SolidGeometryObjectsEditCopyRenderAndUndo();
                    SectionPlaneEditsInvalidatePagePreviewKey();
                    EverySolidKindRendersToPixels();
                    Console.WriteLine("Solid geometry checks passed.");
                    return 0;
                }
                if (args.Contains("--charts-only"))
                {
                    ChartsCreateEditCopyRenderAndPersist();
                    Console.WriteLine("Chart checks passed.");
                    return 0;
                }
                if (args.Contains("--writing-practice-only"))
                {
                    WritingPracticeCreatesGroupsRendersAndPersists();
                    Console.WriteLine("Writing practice checks passed.");
                    return 0;
                }
                if (args.Contains("--hanzi-only"))
                {
                    HanziStrokeOrderLoadsOfflineAndSteps();
                    Console.WriteLine("Hanzi stroke-order checks passed.");
                    return 0;
                }
                if (args.Contains("--poem-only"))
                {
                    PoemLayoutMaskAndDictationWorkTogether();
                    Console.WriteLine("Poem and dictation checks passed.");
                    return 0;
                }
                if (args.Contains("--english-only"))
                {
                    EnglishDictionaryCardsAndDictationRoundTrip();
                    WordFlashcardsKeepFlipActionsInTeachingMode();
                    Console.WriteLine("English dictionary and dictation checks passed.");
                    return 0;
                }
                if (args.Contains("--translation-only"))
                {
                    AiEnglishRegressionChecks();
                    AiEnglishCoverageChecks();
                    PronunciationSettingsStoreEncryptsAndRoundTrips();
                    TranslationToolIsNonModalAndTeachingScoped();
                    TranslationWindowVoiceSwapAndInsertWorkTogether();
                    SelectedCanvasTextOneClickTranslationAndAppendUndo();
                    TutorTranscriptDocxTxtJsonRoundTripAndLessonImport();
                    TutorSummaryInsertUndoAndPreparationModeAccess();
                    Console.WriteLine("Classroom translation window checks passed.");
                    return 0;
                }
                if (args.Contains("--translation-model-smoke"))
                {
                    int optionIndex = Array.IndexOf(args, "--translation-model-smoke");
                    if (optionIndex + 1 >= args.Length)
                        throw new ArgumentException("--translation-model-smoke requires a model directory.");
                    // The STA dispatcher is not pumping messages while Main waits for this test.
                    Task.Run(() => TranslationModelSmokeAsync(args[optionIndex + 1])).GetAwaiter().GetResult();
                    Console.WriteLine(".NET Framework x64 translation model checks passed.");
                    return 0;
                }
                if (args.Contains("--science-only"))
                {
                    ScienceToolsExposePeriodicTableAndEditableEquations();
                    Console.WriteLine("Science tool checks passed.");
                    return 0;
                }
                if (args.Contains("--export-only"))
                {
                    PngRenderingExcludesSelectionAndRestoresIt();
                    Console.WriteLine("Image export checks passed.");
                    return 0;
                }
                if (args.Contains("--physics-only"))
                {
                    PhysicsDiagramTemplatesAreEditableAndRenderable();
                    Console.WriteLine("Physics diagram checks passed.");
                    return 0;
                }
                if (args.Contains("--geography-only"))
                {
                    GeographyMapsAndGlobesAreInteractiveAndEditable();
                    Console.WriteLine("Geography tool checks passed.");
                    return 0;
                }
                if (args.Contains("--music-only"))
                {
                    MusicNotationAndVirtualKeyboardWorkOffline();
                    Console.WriteLine("Music tool checks passed.");
                    return 0;
                }
                SavingLegacyDocumentsProtectsOriginalAndRecovery();
                AutosavedDraftRequiresConfirmationBeforeNewDocument();
                SavingRecoveredDraftClearsTheLeavePrompt();
                AspectChangesPreserveInkAcrossPagesAndUndo();
                PngRenderingExcludesSelectionAndRestoresIt();
                AutosavePreservesOriginalAndCanceledNavigationKeepsRecovery();
                PageAndObjectCommandsRoundTripThroughHistory();
                TeachingUndoStopsAtSessionBoundary();
                TeachingDiscardRestoresPreparationAndRedo();
                TeachingChangesCanBeSelectedAndUndone();
                TeachingCopiesProtectOriginalAndRecovery();
                TeachingExitDialogSupportsSelectiveApply();
                TemporaryPagesPicturesAndClearInk();
                ScratchBoardPreservesClassroom();
                TimerAndNamesStayInClass();
                PartialEraseKeepsBothSides();
                FocusToolsRespectPageLayout();
                TranslationToolIsNonModalAndTeachingScoped();
                AiEnglishRegressionChecks();
                AiEnglishCoverageChecks();
                TranslationWindowVoiceSwapAndInsertWorkTogether();
                SelectedCanvasTextOneClickTranslationAndAppendUndo();
                TutorTranscriptDocxTxtJsonRoundTripAndLessonImport();
                TutorSummaryInsertUndoAndPreparationModeAccess();
                CaptureAndDesktopInkPreserveLesson();
                if (args.Contains("--desktop-ink")) DesktopOverlayHitTesting();
                AnimationInspectorEditsAndOrdersSteps();
                InteractionCopiesAndRepairsReferences();
                PlaybackGroupsRespectTimingAndTransforms();
                AnimationPreviewsRestoreEditor();
                ReadOnlyLinksAndTransitionsPreserveState();
                TwoClassesCanUseOneLesson();
                AudioAuthoringAndCache();
                VideoEditingAndStorage();
                AnimatedGifFramesAndLifecycle();
                AttachmentsAndWebLinks();
                if (args.Contains("--video")) VideoPlaybackAndInk(args[Array.IndexOf(args, "--video") + 1]);
                if (args.Contains("--audio") || args.Contains("--audio-controls")) RealAudioPlayback(args.Contains("--audio"));
                InkGesturesAndErasingSupportUndo();
                StrokeSelectionEditingSupportsHistoryAndStorage();
                SelectedObjectOpacityRotationAndCommonStylesSupportHistory();
                StrokeGeometrySmoothsCurvesAndUsesStylusPressure();
                CoursewareTemplatesCreateValidEditableDocuments();
                RecoveryManagerHandoffSkipsDuplicatePrompts();
                BackgroundRecoveryDoesNotLoseConcurrentEdits();
                PageCardMenusFollowReorderingAndUndo();
                PageRailScrollsToTheActiveCard();
                ThumbnailCacheTracksEditsUndoAndPageSize();
                ObjectMasksSurviveUndoAndReset();
                ClassroomClonesKeepSourceIndependent();
                TableEditingAndSpreadsheetPaste();
                ImageInsertionUndoPreservesAssets();
                PictureEditingPreservesOriginal();
                FormulaEditorSupportsStructuredInputAndValidation();
                FormulaObjectsEditCopyRenderAndUndo();
                FormulaMatrixRendersAndPersists();
                FunctionGraphEditorPreviewsAndValidates();
                FunctionGraphObjectsEditCopyRenderAndUndo();
                FunctionToolHandwritingPrintedPlotSlidersAndBoardIntegration();
                FunctionDisplaySettingsSurviveBoardRoundTrip();
                SolidAnimationsCommitInterruptedChanges();
                FunctionGraphLegacyFallbackAndCorruptionGuard();
                RulersMoveRotateAndSnapDrawing();
                ProtractorAndCompassToolsWork();
                ExerciseEditorSupportsDraftRowsAndCancellation();
                SharedActivityDragDropDispatchesOnlyClassroomCards();
                MatchActivitySelectionDoesNotRevealAnswers();
                ChoiceActivityRunsFeedbackAcrossQuestions();
                ClassroomExerciseEditorAndWindows();
                TreeEditingAndPresentation();
                MindMapsAndSubjectToolsAreGroupedAndUndoable();
                RotationAndSnapGuides();
                ShapeTextAndAppearance();
                ShapeGradientsRenderAndRoundTrip();
                VectorGalleryAndCustomPaths();
                StraightLinesAndArrowsFollowDraggedEndpoints();
                CompactLayoutAndTeachingToolbarRemainUsable();
                CanvasTextEditingSupportsHistorySaveAndRecovery();
                TextFormattingSurvivesCopyAndRendering();
                RichTextSelectionAndParagraphsSurviveHistoryAndStorage();
                RichTextEffectsAndVerticalLayoutRenderAndPersist();
                TextViewsHonorVerticalAlignment();
                RichTextClipboardAndCaretStylesPreserveFormatting();
                HtmlClipboardImportsCommonFormatting();
                RtfClipboardExportsCommonFormatting();
                XmlClipboardPreservesCharacterFormatting();
                RichTextImeCompositionEventsTrackLifecycle();
                TouchAndPenInputRemainSeparated();
                TextOverflowEffectsAndTeachingMasksRemainConsistent();
                MultilineTextRemainsVisibleAfterEditing();
                TextEditingBoundaryCasesRemainConsistent();
                SolidGeometryObjectsEditCopyRenderAndUndo();
                ChartsCreateEditCopyRenderAndPersist();
                WritingPracticeCreatesGroupsRendersAndPersists();
                HanziStrokeOrderLoadsOfflineAndSteps();
                PoemLayoutMaskAndDictationWorkTogether();
                EnglishDictionaryCardsAndDictationRoundTrip();
                WordFlashcardsKeepFlipActionsInTeachingMode();
                ScienceToolsExposePeriodicTableAndEditableEquations();
                PhysicsDiagramTemplatesAreEditableAndRenderable();
                GeographyMapsAndGlobesAreInteractiveAndEditable();
                MusicNotationAndVirtualKeyboardWorkOffline();
                PronunciationSettingsStoreEncryptsAndRoundTrips();
                if (args.Contains("--text-gallery")) RenderTextVerificationGallery();
                if (args.Contains("--preset-gallery")) RenderTextPresetGallery();
                if (args.Contains("--benchmark")) MeasureEditorRefresh();
                Console.WriteLine("All application verification checks passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
            finally
            {
                foreach (MainWindow window in Windows)
                {
                    Set(window, "_skipCloseConfirmation", true);
                    window.Close();
                }
                app.Shutdown();
                string fullPath = Path.GetFullPath(_directory);
                string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\";
                if (fullPath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(fullPath, true);
            }
        }

        private static void CanvasTextEditingSupportsHistorySaveAndRecovery()
        {
            var document = BoardDocument.CreateNew();
            document.Pages.Add(BoardPage.Create("第二页"));
            var recovery = new RecoveryStore(Path.Combine(_directory, "canvas-text"));
            MainWindow window = CreateWindow(document, recovery, () => MessageBoxResult.Cancel);
            Call(window, "AddText_Click", null, new RoutedEventArgs());
            BoardElement element = document.Pages[0].Elements.Single();
            string original = element.Content;
            RichTextBox editor = Get<RichTextBox>(window, "_canvasTextEditor");
            Assert(editor != null, "Inserting text must start editing on the canvas.");
            SetEditorText(editor, "直接编辑第一行\n第二行");
            Assert(element.Content == EditorText(editor) && ((TextBox)window.FindName("SelectedTextBox")).Text == EditorText(editor),
                "Canvas text and the properties editor diverged.");
            Call(window, "EndCanvasTextEdit");
            CommandHistory history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(element.Content == original && document.Pages[0].Elements.Count == 1,
                "Undoing text must restore content without removing its object.");
            Assert(EditorText(Get<Dictionary<string, RichTextBox>>(window, "_thumbnailTextVisuals")[element.Id]) == original,
                "Undo restored canvas text but left a stale page thumbnail.");
            history.Redo();
            Assert(element.Content == "直接编辑第一行\n第二行", "Redo did not restore the text edit.");
            Assert(EditorText(Get<Dictionary<string, RichTextBox>>(window, "_thumbnailTextVisuals")[element.Id]) == element.Content,
                "Redo did not refresh the text thumbnail.");

            Call(window, "BeginCanvasTextEdit", element);
            editor = Get<RichTextBox>(window, "_canvasTextEditor");
            SetEditorText(editor, "保存时仍在编辑");
            string path = Path.Combine(_directory, "canvas-text.wboard");
            Set(window, "_documentPath", path);
            Assert((bool)Call(window, "SaveCurrentDocument") &&
                new BoardDocumentStore().Open(path).Pages[0].Elements[0].Content == EditorText(editor),
                "Saving during canvas editing lost the active text.");
            SetEditorText(editor, "自动恢复时仍在编辑");
            WaitForRecovery(window);
            Assert(recovery.Open().Pages[0].Elements[0].Content == EditorText(editor) &&
                ReferenceEquals(Get<RichTextBox>(window, "_canvasTextEditor"), editor),
                "Recovery must include current text and keep its editor open.");
            SetEditorText(editor, "切页前最后一次修改");
            Call(window, "SelectPage", document.Pages[1].Id);
            Assert(Get<RichTextBox>(window, "_canvasTextEditor") == null && element.Content == "切页前最后一次修改",
                "Switching pages left a stale text editor or lost its changes.");
            history.Undo();
            Assert(element.Content == "自动恢复时仍在编辑", "Text undo targeted the wrong page after switching pages.");
            Call(window, "SelectPage", document.Pages[0].Id);
            Set(window, "_isPreviewMode", true);
            Call(window, "EnterTeachingMode");
            Call(window, "BeginCanvasTextEdit", element);
            Assert(Get<RichTextBox>(window, "_canvasTextEditor") == null, "Read-only preview allowed text editing.");
            Call(window, "ExitTeachingMode");
        }

        private static void TextFormattingSurvivesCopyAndRendering()
        {
            var document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(80, 90);
            element.Content = "Formatting example";
            element.Width = 650;
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "text-format")),
                () => MessageBoxResult.Cancel);
            Call(window, "SelectOnly", element.Id);
            Call(window, "UpdateSelectionPanel");
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Text format verification")
            {
                Width = 960, Height = 540, WindowStyle = unchecked((int)0x80000000)
            }))
            {
                source.RootVisual = canvas;
                byte[] plainPixels = ExportPixels(window);
                var pageButtons = Get<Dictionary<string, Button>>(window, "_pageButtons");
                Button plainThumbnail = pageButtons[document.Pages[0].Id];
                ((ComboBox)window.FindName("ElementFontFamilyCombo")).SelectedItem = "Arial";
                ((CheckBox)window.FindName("ElementBoldCheckBox")).IsChecked = true;
                ((CheckBox)window.FindName("ElementItalicCheckBox")).IsChecked = true;
                Assert(element.FontFamily == "Arial" && element.IsBold && element.IsItalic,
                    "The text formatting controls did not update the document.");
                Assert(!ReferenceEquals(plainThumbnail, pageButtons[document.Pages[0].Id]),
                    "Text formatting did not invalidate the page thumbnail.");
                byte[] formattedPixels = ExportPixels(window);
                Assert(!plainPixels.SequenceEqual(formattedPixels), "PNG export ignored text formatting.");
                Call(window, "BeginCanvasTextEdit", element);
                RichTextBox editor = Get<RichTextBox>(window, "_canvasTextEditor");
                Assert(editor.Document.FontFamily.Source == "Arial" && editor.Document.FontWeight == FontWeights.Bold &&
                    editor.Document.FontStyle == FontStyles.Italic, "The canvas editor lost text formatting.");
                Assert(formattedPixels.SequenceEqual(ExportPixels(window)),
                    "PNG export included the live editor or its selection.");
                CommandHistory history = Get<CommandHistory>(window, "_history");
                history.Undo();
                Assert(!element.IsItalic && element.IsBold, "Formatting undo changed unrelated style properties.");
                history.Redo();
                Call(window, "CopySelectedElement");
                Call(window, "PasteClipboardElement");
                BoardElement copy = document.Pages[0].Elements.Last();
                Assert(copy.Id != element.Id && copy.FontFamily == "Arial" && copy.IsBold && copy.IsItalic,
                    "Copy/paste lost text formatting.");
                Call(window, "DuplicatePage", document.Pages[0].Id);
                Assert(document.Pages.Last().Elements.All(text => text.FontFamily == "Arial" && text.IsBold && text.IsItalic),
                    "Duplicating a page lost text formatting.");
                WaitForRecovery(window);
                Assert(Get<RecoveryStore>(window, "_recoveryStore").Open().Pages[0].Elements[0].IsItalic,
                    "Background snapshot cloning lost text formatting.");
            }
        }

        private static void SetEditorText(RichTextBox editor, string text)
        {
            editor.BeginChange();
            editor.Document.Blocks.Clear();
            editor.Document.Blocks.Add(new Paragraph(new Run(text)));
            editor.EndChange();
        }

        private static void SelectText(RichTextBox editor, int start, int length)
        {
            var position = typeof(MainWindow).GetMethod("PositionAt", BindingFlags.Static | BindingFlags.NonPublic);
            editor.Selection.Select((TextPointer)position.Invoke(null, new object[] { editor.Document, start }),
                (TextPointer)position.Invoke(null, new object[] { editor.Document, start + length }));
        }

        private static void RichTextSelectionAndParagraphsSurviveHistoryAndStorage()
        {
            var document = BoardDocument.CreateNew("富文本回归");
            var element = BoardElement.CreateText(40, 40);
            element.Content = "甲乙丙丁\n第二段";
            element.Width = 500;
            element.Height = 250;
            document.Pages[0].Elements.Add(element);
            var recovery = new RecoveryStore(Path.Combine(_directory, "rich-text"));
            MainWindow window = CreateWindow(document, recovery, () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", element);
            var editor = Get<RichTextBox>(window, "_canvasTextEditor");
            SelectText(editor, 1, 2);
            ((CheckBox)window.FindName("ElementBoldCheckBox")).IsChecked = true;
            Assert(element.RichText.Paragraphs[0].Runs.Count == 3 &&
                !element.RichText.Paragraphs[0].Runs[0].Bold && element.RichText.Paragraphs[0].Runs[1].Text == "乙丙" &&
                element.RichText.Paragraphs[0].Runs[1].Bold && !element.RichText.Paragraphs[0].Runs[2].Bold,
                "Changing selection formatting modified characters outside the selected range.");
            ((CheckBox)window.FindName("ElementUnderlineCheckBox")).IsChecked = true;
            Call(window, "UndoCanvasText");
            Assert(!element.RichText.Paragraphs[0].Runs[1].Underline && element.RichText.Paragraphs[0].Runs[1].Bold,
                "Native rich text undo did not reverse one complete formatting operation.");
            Call(window, "RedoCanvasText");
            Assert(element.RichText.Paragraphs[0].Runs[1].Underline, "Rich text redo lost underline.");
            SelectText(editor, 5, 3);
            Call(window, "TextAlignment_Click", new Button { Tag = "Right" }, new RoutedEventArgs());
            Assert(element.RichText.Paragraphs[0].Alignment == BoardTextAlignment.Left &&
                element.RichText.Paragraphs[1].Alignment == BoardTextAlignment.Right,
                "Paragraph alignment affected an unselected paragraph.");
            Call(window, "UndoCanvasText");
            Assert(element.RichText.Paragraphs[1].Alignment == BoardTextAlignment.Left,
                "Paragraph formatting cannot be undone while typing.");
            Call(window, "RedoCanvasText");
            SelectText(editor, 5, 3);
            var spacing = (ComboBox)window.FindName("TextLineSpacingCombo");
            spacing.SelectedItem = spacing.Items.OfType<ComboBoxItem>().Single(i => (string)i.Tag == "1.5");
            Assert(element.RichText.Paragraphs[1].LineSpacing == 1.5 && element.RichText.Paragraphs[0].LineSpacing == 1,
                "Line spacing lost the paragraph selection.");
            var marker = (ComboBox)window.FindName("TextMarkerCombo");
            marker.SelectedItem = marker.Items.OfType<ComboBoxItem>().Single(i => (string)i.Tag == "Decimal");
            Assert(element.RichText.Paragraphs[1].Marker == BoardTextMarker.Decimal &&
                element.Content == "甲乙丙丁\n第二段", "Numbering altered the source text or wrong paragraph.");
            string path = Path.Combine(_directory, "rich-text.wboard");
            Set(window, "_documentPath", path);
            Assert((bool)Call(window, "SaveCurrentDocument"), "Rich text save failed.");
            BoardElement loaded = new BoardDocumentStore().Open(path).Pages[0].Elements[0];
            Assert(BoardRichText.AreEqual(element.RichText, loaded.RichText), "Rich text did not survive a package round trip.");
            WaitForRecovery(window);
            // Save clears recovery. A further change exercises the snapshot clone.
            SelectText(editor, 0, 1);
            ((CheckBox)window.FindName("ElementItalicCheckBox")).IsChecked = true;
            WaitForRecovery(window);
            Assert(BoardRichText.AreEqual(element.RichText, recovery.Open().Pages[0].Elements[0].RichText),
                "Recovery lost character or paragraph formats.");
            Call(window, "EndCanvasTextEdit");
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            BoardElement copy = document.Pages[0].Elements.Last();
            Assert(BoardRichText.AreEqual(element.RichText, copy.RichText) && !ReferenceEquals(element.RichText, copy.RichText),
                "Object clipboard did not deep copy the rich text document.");
            copy.RichText.Paragraphs[0].Runs[0].Text = "独立副本";
            copy.Content = copy.RichText.PlainText;
            Assert(element.Content == "甲乙丙丁\n第二段", "Editing copied text mutated its source.");
        }

        private static string EditorText(RichTextBox editor)
        {
            string text = new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Text;
            if (text.EndsWith("\r\n", StringComparison.Ordinal)) text = text.Substring(0, text.Length - 2);
            return text.Replace("\r\n", "\n");
        }

        private static void RenderTextVerificationGallery()
        {
            var document = BoardDocument.CreateNew("文字功能验证");
            document.CanvasWidth = 1200;
            document.CanvasHeight = 900;
            var effects = new[]
            {
                new BoardTextEffects(),
                new BoardTextEffects { ShadowColor = "#FF222222", ShadowBlur = 5, ShadowDistance = 5 },
                new BoardTextEffects { OutlineColor = "#FFE58A24", OutlineWidth = 2 },
                new BoardTextEffects { ReflectionOpacity = 0.7, ReflectionLength = 0.7 },
                new BoardTextEffects { GradientColor = "#FFFFCC33" },
                new BoardTextEffects { ShadowColor = "#FF27865B", ShadowDistance = 0, ShadowBlur = 15, ShadowOpacity = 1 }
            };
            for (int i = 0; i < effects.Length; i++)
            {
                var element = BoardElement.CreateText(30 + (i % 3) * 390, 25 + (i / 3) * 180);
                element.Width = 350; element.Height = 80; element.FontSize = 34;
                element.Content = "局部效果 English";
                element.RichText = BoardRichText.FromPlainText(element);
                BoardTextRun first = element.RichText.Paragraphs[0].Runs[0];
                first.Text = "局部效果"; first.Bold = true; first.Color = "#FF2878D0"; first.Effects = effects[i];
                element.RichText.Paragraphs[0].Runs.Add(BoardTextRun.FromElement(element, " English"));
                document.Pages[0].Elements.Add(element);
            }
            for (int i = 0; i < 2; i++)
            {
                var element = BoardElement.CreateText(30 + i * 390, 430);
                element.Width = 350; element.Height = 340;
                element.Content = "中文竖排 ABC 123\n第二段文字测试。";
                element.TextDirection = i == 0 ? BoardTextDirection.VerticalRightToLeft : BoardTextDirection.VerticalLeftToRight;
                element.RichText = BoardRichText.FromPlainText(element);
                element.RichText.Paragraphs[0].Runs[0].Color = "#FF2878D0";
                document.Pages[0].Elements.Add(element);
            }
            var list = BoardElement.CreateText(830, 430);
            list.Width = 340; list.Height = 400;
            list.Content = "圆点列表\n三角列表\n勾选列表\n星号列表\n圆圈编号\n括号编号\n普通编号";
            list.RichText = BoardRichText.FromPlainText(list);
            var markers = new[] { BoardTextMarker.Disc, BoardTextMarker.Triangle, BoardTextMarker.Check,
                BoardTextMarker.Star, BoardTextMarker.Circle, BoardTextMarker.Parenthesis, BoardTextMarker.Decimal };
            for (int i = 0; i < markers.Length; i++) list.RichText.Paragraphs[i].Marker = markers[i];
            document.Pages[0].Elements.Add(list);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "text-gallery")), () => MessageBoxResult.Cancel);
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Text gallery")
            { Width = 1200, Height = 900, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                string output = Path.GetFullPath(".build/text-gallery.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var galleryEncoder = new PngBitmapEncoder();
                galleryEncoder.Frames.Add(BitmapFrame.Create((BitmapSource)Call(window, "RenderCurrentPageBitmap")));
                using (var stream = File.Create(output)) galleryEncoder.Save(stream);
                new BoardDocumentStore().Save(Path.ChangeExtension(output, ".wboard"), document);
                var renderer = typeof(MainWindow).Assembly.GetType("Whiteboard.App.CoursewareThumbnailRenderer");
                var render = renderer.GetMethod("Render", new[] { typeof(BoardDocument), typeof(BoardPage), typeof(int), typeof(int) });
                var bitmap = (BitmapSource)render.Invoke(null, new object[] { document, document.Pages[0], 1200, 900 });
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream = File.Create(Path.Combine(Path.GetDirectoryName(output), "text-gallery-preview.png"))) encoder.Save(stream);
                Console.WriteLine("Text gallery saved to " + output);
            }
        }

        private static void RenderTextPresetGallery()
        {
            var document = BoardDocument.CreateNew("文字预设对照");
            document.CanvasWidth = 1280;
            document.CanvasHeight = 1200;
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "preset-gallery")), () => MessageBoxResult.Cancel);
            var presets = (ComboBox)window.FindName("TextPresetCombo");
            int index = 0;
            foreach (ComboBoxItem choice in presets.Items)
            {
                double left = 20 + index % 2 * 640;
                double top = 15 + index / 2 * 145;
                var label = BoardElement.CreateText(left, top);
                label.Content = choice.Content.ToString();
                label.FontSize = 16;
                label.Width = 600;
                label.Height = 30;
                document.Pages[0].Elements.Add(label);
                var element = BoardElement.CreateText(left, top + 30);
                element.Content = "课堂文字效果对照 你好 Aa123";
                element.FontFamily = "Microsoft YaHei";
                element.FontSize = 40;
                element.TextColor = "#FF000000";
                element.Width = 610;
                element.Height = 95;
                document.Pages[0].Elements.Add(element);
                Call(window, "SelectOnly", element.Id);
                Call(window, "UpdateSelectionPanel");
                presets.SelectedItem = choice;
                index++;
            }
            Call(window, "RenderAll");
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Preset comparison")
            { Width = 1280, Height = 1200, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                string output = Path.GetFullPath("artifacts/text-presets.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create((BitmapSource)Call(window, "RenderCurrentPageBitmap")));
                using (var stream = File.Create(output)) encoder.Save(stream);
                new BoardDocumentStore().Save(Path.ChangeExtension(output, ".wboard"), document);
                Console.WriteLine("Preset gallery saved to " + output);
            }
        }

        private static void RichTextEffectsAndVerticalLayoutRenderAndPersist()
        {
            BoardDocument document = BoardDocument.CreateNew("文字效果");
            BoardElement element = BoardElement.CreateText(100, 80);
            element.Content = "中文竖排测试 ABC 123\n第二段内容";
            element.Width = 380;
            element.Height = 200;
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "text-effects")), () => MessageBoxResult.Cancel);
            Call(window, "SelectOnly", element.Id);
            Call(window, "UpdateSelectionPanel");
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Rich text visual verification")
            { Width = 960, Height = 540, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                byte[] plain = ExportPixels(window);
                var preset = (ComboBox)window.FindName("TextPresetCombo");
                foreach (ComboBoxItem choice in preset.Items)
                {
                    if ((string)choice.Tag == "None") continue;
                    preset.SelectedItem = choice;
                    Assert(!plain.SequenceEqual(ExportPixels(window)), "Text preset produced no visual change: " + choice.Tag);
                    Assert(element.RichText.Paragraphs.SelectMany(p => p.Runs).All(run => !run.Bold),
                        "Applying a text effect changed the existing normal font weight: " + choice.Tag);
                    Assert(element.RichText.Paragraphs.SelectMany(p => p.Runs).All(run => run.Color == element.TextColor),
                        "A preset overwrote the source text color: " + choice.Tag);
                    document.Validate();
                }
                foreach (string halo in new[] { "GreenHalo", "BlueHalo" })
                {
                    preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(item => (string)item.Tag == halo);
                    BoardTextEffects haloEffect = element.RichText.Paragraphs[0].Runs[0].Effects;
                    Assert(haloEffect.HaloColor != null && haloEffect.HaloOpacity == 1 && haloEffect.ShadowColor == null,
                        "Halo presets must retain their independent glow without enabling the editable shadow.");
                    string haloPath = Path.Combine(_directory, halo + ".wboard");
                    new BoardDocumentStore().Save(haloPath, document);
                    Assert(BoardRichText.AreEqual(new BoardDocumentStore().Open(haloPath).Pages[0].Elements[0].RichText, element.RichText),
                        "Saving lost the independent halo settings.");
                }
                preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(item => (string)item.Tag == "BluePerspective");
                BoardTextEffects bluePerspective = element.RichText.Paragraphs[0].Runs[0].Effects;
                Assert(bluePerspective.HaloColor == "#FF81C4FF" && bluePerspective.HaloRadius == 8 &&
                    bluePerspective.HaloOpacity == 1 && bluePerspective.OutlineColor == "#80236BAD" &&
                    bluePerspective.OutlineWidth == 2 && bluePerspective.PerspectiveColor == "#FF236BAD" &&
                    bluePerspective.PerspectiveAngle == 30 && bluePerspective.PerspectiveDepth == 0.3,
                    "The blue perspective preset diverged from the expected settings.");
                preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(item => (string)item.Tag == "BlueFill");
                BoardTextEffects blueFill = element.RichText.Paragraphs[0].Runs[0].Effects;
                Assert(blueFill.Texture == BoardTextTexture.Speckle && blueFill.FillColor == "#FFFFFFFF" &&
                    blueFill.TextureColor == "#FF8FAADC" && blueFill.OutlineColor == "#FF4472C4" && blueFill.OutlineWidth == 2,
                    "The blue textured fill preset diverged from the expected texture and frame settings.");
                preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(item => (string)item.Tag == "OrangeFill");
                BoardTextEffects orangeFill = element.RichText.Paragraphs[0].Runs[0].Effects;
                Assert(orangeFill.Texture == BoardTextTexture.Diagonal && orangeFill.FillColor == "#FFF8CBAD" &&
                    orangeFill.TextureColor == "#FFF4B183" && orangeFill.ShadowOpacity == 0.8 && orangeFill.OutlineWidth == 1.6,
                    "The orange textured fill preset diverged from the expected texture and effect settings.");
                preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(item => (string)item.Tag == "GreenFill");
                BoardTextEffects greenFill = element.RichText.Paragraphs[0].Runs[0].Effects;
                Assert(greenFill.Texture == BoardTextTexture.CrossHatch && greenFill.FillColor == "#FFA9D18E" &&
                    greenFill.TextureColor == "#FF548235" && greenFill.ShadowOpacity == 0.8 && greenFill.OutlineWidth == 0.5,
                    "The green textured fill preset diverged from the expected texture and effect settings.");
                var renderBrush = typeof(MainWindow).Assembly.GetType("Whiteboard.App.RichTextAdapter")
                    .GetMethod("RenderingBrush");
                foreach (BoardTextTexture texture in new[]
                {
                    BoardTextTexture.Speckle, BoardTextTexture.CrossHatch, BoardTextTexture.Diagonal
                })
                {
                    BoardTextEffects textureEffect = new BoardTextEffects
                    {
                        Texture = texture,
                        FillColor = "#FFFFFFFF",
                        TextureColor = "#FF000000"
                    };
                    BoardTextRun textureRun = BoardTextRun.FromElement(BoardElement.CreateText(0, 0), "纹理");
                    var imageBrush = renderBrush.Invoke(null, new object[] { textureRun, textureEffect, null }) as ImageBrush;
                    var textureImage = imageBrush?.ImageSource as BitmapSource;
                    Assert(textureImage != null && textureImage.PixelWidth == 86 && textureImage.PixelHeight == 50 &&
                        imageBrush.TileMode == TileMode.Tile && imageBrush.Viewport == new Rect(0, 0, 86, 50),
                        "A generated fill texture did not render with its expected 86×50 tile.");
                }
                preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(i => (string)i.Tag == "None");
                Assert(plain.SequenceEqual(ExportPixels(window)), "Clearing a preset did not restore the original text appearance.");
                var direction = (ComboBox)window.FindName("TextDirectionCombo");
                direction.SelectedIndex = 1;
                byte[] rtl = ExportPixels(window);
                Assert(element.TextDirection == BoardTextDirection.VerticalRightToLeft && !plain.SequenceEqual(rtl),
                    "Vertical text did not change the canvas output.");
                direction.SelectedIndex = 2;
                Assert(!rtl.SequenceEqual(ExportPixels(window)), "Both vertical column orders produced identical output.");
                Call(window, "BeginCanvasTextEdit", element);
                var editor = Get<RichTextBox>(window, "_canvasTextEditor");
                SelectText(editor, 0, 2);
                ((CheckBox)window.FindName("ElementUnderlineCheckBox")).IsChecked = true;
                Assert(element.RichText.Paragraphs[0].Runs[0].Underline && element.RichText.Paragraphs[0].Runs[0].Text == "中文",
                    "Vertical text selection did not use original character positions.");
                preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(i => (string)i.Tag == "BlueShadow0");
                Assert(element.RichText.Paragraphs[0].Runs[0].Effects?.ShadowColor != null &&
                    element.RichText.Paragraphs[0].Runs[1].Effects?.ShadowColor == null,
                    "A text effect changed characters outside the selected range.");
                Call(window, "UndoCanvasText");
                Assert(element.RichText.Paragraphs[0].Runs[0].Effects?.ShadowColor == null,
                    "Undo did not restore selected character effects. " + string.Join(" | ", element.RichText.Paragraphs[0].Runs.Select(r =>
                        r.Text + "/" + r.Effects?.ShadowColor + "/" + r.Underline)));
                Call(window, "RedoCanvasText");
                Call(window, "EndCanvasTextEdit");
                preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(i => (string)i.Tag == "BlueReflection");
                string path = Path.Combine(_directory, "text-effects.wboard");
                new BoardDocumentStore().Save(path, document);
                BoardElement loaded = new BoardDocumentStore().Open(path).Pages[0].Elements[0];
                Assert(loaded.TextDirection == element.TextDirection && BoardRichText.AreEqual(loaded.RichText, element.RichText),
                    "Saving lost vertical direction or reflection settings.");
                Call(window, "CopySelectedElement");
                Call(window, "PasteClipboardElement");
                BoardElement copy = document.Pages[0].Elements.Last();
                Assert(copy.RichText.Paragraphs[0].Runs[0].Effects != element.RichText.Paragraphs[0].Runs[0].Effects && BoardRichText.AreEqual(copy.RichText, element.RichText),
                    "Text effects were shared or lost during copy.");
                var fontSize = (ComboBox)window.FindName("ElementFontSizeCombo");
                fontSize.ApplyTemplate();
                Assert(fontSize.Template.FindName("PART_EditableTextBox", fontSize) is TextBox,
                    "The font size combo template is missing its editable text field.");
                fontSize.Text = "37.5";
                Call(window, "ApplyTypedFontSize");
                Assert(copy.RichText.Paragraphs.SelectMany(p => p.Runs).All(r => r.FontSize == 37.5),
                    "Custom decimal font sizes were not applied.");
            }
        }

        private static void TextViewsHonorVerticalAlignment()
        {
            Type adapter = typeof(MainWindow).Assembly.GetType("Whiteboard.App.RichTextAdapter");
            MethodInfo createView = adapter.GetMethod("CreateView");
            MethodInfo alignView = adapter.GetMethod("AlignView");
            var document = BoardDocument.CreateNew();
            var sample = BoardElement.CreateText(80, 80);
            sample.Content = "文字对齐";
            sample.RichText = BoardRichText.FromPlainText(sample);
            sample.Width = 826;
            sample.Height = 112;
            sample.FontSize = 30;
            document.Pages[0].Elements.Add(sample);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "text-vertical-align")),
                () => MessageBoxResult.Cancel);
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            var textTops = new Dictionary<BoardTextVerticalAlignment, double>();
            using (var source = new HwndSource(new HwndSourceParameters("Text vertical alignment verification")
            { Width = 960, Height = 540, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                foreach (BoardTextVerticalAlignment alignment in Enum.GetValues(typeof(BoardTextVerticalAlignment)))
                {
                    sample.TextVerticalAlignment = alignment;
                    var view = (RichTextBox)createView.Invoke(null, new object[] { sample, null });
                    alignView.Invoke(null, new object[] { view, sample });
                    VerticalAlignment expected = alignment == BoardTextVerticalAlignment.Top ? VerticalAlignment.Top :
                        alignment == BoardTextVerticalAlignment.Bottom ? VerticalAlignment.Bottom : VerticalAlignment.Center;
                    Assert(double.IsNaN(view.Height) && view.VerticalAlignment == expected,
                        "The text view did not place its content using " + alignment + " alignment.");

                    Call(window, "RenderAll");
                    canvas.Measure(new Size(960, 540));
                    canvas.Arrange(new Rect(0, 0, 960, 540));
                    canvas.UpdateLayout();
                    RichTextBox display = Get<Dictionary<string, RichTextBox>>(window, "_textVisuals")[sample.Id];
                    TextPointer character = display.Document.ContentStart.GetNextInsertionPosition(LogicalDirection.Forward);
                    Rect characterBounds = character.GetCharacterRect(LogicalDirection.Forward);
                    Border host = canvas.Children.OfType<Border>().Single(item => item.Tag as string == sample.Id);
                    Assert(!characterBounds.IsEmpty, "The text view did not lay out its first character.");
                    textTops[alignment] = display.TranslatePoint(characterBounds.TopLeft, host).Y;
                }
            }
            double topToCenter = textTops[BoardTextVerticalAlignment.Center] - textTops[BoardTextVerticalAlignment.Top];
            double centerToBottom = textTops[BoardTextVerticalAlignment.Bottom] - textTops[BoardTextVerticalAlignment.Center];
            Assert(topToCenter >= 5 && centerToBottom >= 5,
                "Top, center, and bottom alignment did not move the rendered text in the expected order: " +
                string.Join(", ", textTops.Select(item => item.Key + "=" + item.Value.ToString("0.##", CultureInfo.InvariantCulture))));
        }

        private static void RichTextClipboardAndCaretStylesPreserveFormatting()
        {
            var document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(20, 20);
            element.Content = "甲乙丙丁\n第二段\n结尾";
            element.RichText = BoardRichText.FromPlainText(element);
            element.RichText.Paragraphs[0].Runs[0].Effects = new BoardTextEffects { ShadowColor = "#FF123456", FillColor = "#FFE58A24" };
            element.RichText.Paragraphs[1].Marker = BoardTextMarker.Star;
            element.RichText.Paragraphs[1].LineSpacing = 1.5;
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "clipboard")), () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", element);
            var editor = Get<RichTextBox>(window, "_canvasTextEditor");
            SelectText(editor, 1, 8);
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, editor.Selection.Text);
            Call(window, "CanvasRichText_Copying", editor, new DataObjectCopyingEventArgs(data, false));
            Assert(data.GetDataPresent("Whiteboard.RichText.v1"), "Copy omitted the private rich text format.");
            SelectText(editor, 0, element.Content.Length);
            Call(window, "CanvasRichText_Pasting", editor, new DataObjectPastingEventArgs(data, false, "Whiteboard.RichText.v1"));
            Assert(element.Content == "乙丙丁\n第二段\n" && element.RichText.Paragraphs[0].Runs[0].Effects.ShadowColor == "#FF123456" &&
                element.RichText.Paragraphs[1].Marker == BoardTextMarker.Star && element.RichText.Paragraphs[1].LineSpacing == 1.5,
                "Rich paste lost selected boundaries, effects or paragraph properties. " + element.Content);
            Assert(element.RichText.Paragraphs[0].Runs[0].Color == element.TextColor &&
                element.RichText.Paragraphs[0].Runs[0].Effects.FillColor == "#FFE58A24",
                "Editing or copying replaced the original color with the effect fill.");
            Assert(((Button)window.FindName("UndoButton")).IsEnabled, "Text editing did not enable toolbar undo.");
            Call(window, "Undo_Click", null, new RoutedEventArgs());
            Assert(element.Content == "甲乙丙丁\n第二段\n结尾" && ReferenceEquals(Get<RichTextBox>(window, "_canvasTextEditor"), editor),
                "Toolbar undo did not restore rich text in place.");
            Call(window, "Redo_Click", null, new RoutedEventArgs());
            Assert(element.Content == "乙丙丁\n第二段\n", "Toolbar redo did not restore pasted text.");
            SelectText(editor, 0, 1);
            ((CheckBox)window.FindName("ElementItalicCheckBox")).IsChecked = true;
            Assert(element.RichText.Paragraphs[0].Runs[0].Effects.ShadowColor == "#FF123456" &&
                element.RichText.Paragraphs[0].Runs[1].Effects.ShadowColor == "#FF123456",
                "Basic character formatting dropped existing effects when splitting runs.");
            Call(window, "TextFontSizeStep_Click", new Button { Tag = "1" }, new RoutedEventArgs());
            Assert(element.RichText.Paragraphs[0].Runs[0].FontSize == 29 && element.RichText.Paragraphs[0].Runs[1].FontSize == 28,
                "Font size step changed characters outside the selection.");
            SelectText(editor, 0, 0);
            var preset = (ComboBox)window.FindName("TextPresetCombo");
            preset.SelectedItem = preset.Items.OfType<ComboBoxItem>().Single(i => (string)i.Tag == "BlueReflection");
            editor.CaretPosition.InsertTextInRun("新");
            Assert(element.Content.StartsWith("新") && element.RichText.Paragraphs[0].Runs[0].Effects.ReflectionOpacity > 0,
                "Typing at the caret did not retain the chosen text effect.");
            var malformed = new DataObject();
            malformed.SetData("Whiteboard.RichText.v1", "{\"Paragraphs\":[null]}");
            malformed.SetData(DataFormats.UnicodeText, "回退文字");
            editor.SelectAll();
            Call(window, "CanvasRichText_Pasting", editor, new DataObjectPastingEventArgs(malformed, false, "Whiteboard.RichText.v1"));
            Assert(element.Content == "回退文字", "Invalid rich clipboard data did not fall back to plain text.");
            Call(window, "CommitSelectedTextEdit");
            Call(window, "Undo_Click", null, new RoutedEventArgs());
            Assert(element.Content.StartsWith("新"), "Saving a live edit broke text undo.");
            Call(window, "Redo_Click", null, new RoutedEventArgs());
            Call(window, "EndCanvasTextEdit");
            document.Validate();
        }

        private static void HtmlClipboardImportsCommonFormatting()
        {
            var fallback = new BoardTextRun
            {
                Text = string.Empty, FontFamily = BoardElement.DefaultFontFamily, FontSize = 28,
                Color = "#FF202733", Script = BoardTextScript.Normal
            };
            Type parser = typeof(MainWindow).Assembly.GetType("Whiteboard.App.HtmlRichTextClipboard");
            MethodInfo parse = parser.GetMethod("Parse", BindingFlags.Static | BindingFlags.Public);
            string html = "<html><body><p style=\"text-align:center; margin-left:20px; line-height:1.5\">" +
                "<span style=\"font-family:Arial;font-size:24px;color:#ff0000\"><strong>Red &amp; bold</strong></span> plain<br>next</p>" +
                "<ol type=\"A\"><li><u>one</u></li><li>two</li></ol></body></html>";
            BoardRichText rich = (BoardRichText)parse.Invoke(null, new object[] { html, fallback });
            Assert(rich != null && rich.Paragraphs.Count == 3,
                "HTML paragraphs and list items were not imported. " + (rich?.PlainText ?? "<null>"));
            Assert(rich.PlainText == "Red & bold plain\nnext\none\ntwo", "HTML entities or block boundaries were lost: " + rich.PlainText);
            BoardTextParagraph first = rich.Paragraphs[0];
            BoardTextRun heading = first.Runs.First(run => run.Text.Contains("Red"));
            Assert(first.Alignment == BoardTextAlignment.Center && first.LeftIndent == 20 && first.LineSpacing == 1.25 &&
                heading.Bold && heading.FontFamily == "Arial" && heading.FontSize == 24 && heading.Color == "#FFFF0000" &&
                first.Runs.First(run => run.Text.Contains("plain")).Bold == false,
                "HTML character or paragraph formatting did not remain scoped to its source tags.");
            Assert(rich.Paragraphs[1].Marker == BoardTextMarker.UpperLatin && rich.Paragraphs[1].Runs[0].Underline &&
                rich.Paragraphs[2].Marker == BoardTextMarker.UpperLatin,
                "HTML ordered list markers or underline formatting were not imported.");
            var table = (BoardRichText)parse.Invoke(null, new object[]
            {
                "<table><tr><td>A</td><td><b>B</b></td></tr><tr><td>C</td><td>D</td></tr></table>", fallback
            });
            Assert(table.PlainText == "A\tB\nC\tD" && table.Paragraphs.Count == 2 && table.Paragraphs[0].Runs.Last().Bold,
                "HTML table rows, cell boundaries or character formatting were not imported.");
            var scripted = (BoardRichText)parse.Invoke(null, new object[]
            {
                "<p>safe<script>ignored()</script><style>.hidden{display:none}</style>text</p>", fallback
            });
            Assert(scripted.PlainText == "safetext", "Non-text HTML content leaked into the pasted text.");
            var browserDefault = (BoardRichText)parse.Invoke(null, new object[]
            {
                "<p style='font-size:22px'>标题</p><ul style='font-size:medium'><li>项目</li></ul>" +
                "<table style='font-size:medium'><tr><td>单元格</td></tr></table>", fallback
            });
            Assert(browserDefault.Paragraphs[0].Runs[0].FontSize == 22 &&
                browserDefault.Paragraphs[1].Runs[0].FontSize == 16 && browserDefault.Paragraphs[2].Runs[0].FontSize == 16,
                "Chrome's medium font size fell back to the destination text size.");
            var inherited = (BoardRichText)parse.Invoke(null, new object[]
            {
                "<html><body style='font-size:18px;color:#123456'><p>未选中</p><p style='font-weight:bold'>" +
                "前文<!--StartFragment--><span>选中文字</span><!--EndFragment-->后文</p></body></html>", fallback
            });
            Assert(inherited.PlainText == "选中文字" && inherited.Paragraphs[0].Runs[0].FontSize == 18 &&
                inherited.Paragraphs[0].Runs[0].Color == "#FF123456" && inherited.Paragraphs[0].Runs[0].Bold,
                "Extracting a CF_HTML selection lost ancestor formatting or included unselected content.");

            MethodInfo serialize = parser.GetMethod("Serialize");
            var outgoing = browserDefault.Clone();
            outgoing.Paragraphs[0].Runs[0].Text = "中文  空格\t<&>\n换行😀";
            outgoing.Paragraphs[0].Runs[0].Bold = true;
            outgoing.Paragraphs[0].Runs[0].Color = "#FF123456";
            outgoing.Paragraphs[0].LineSpacing = 1.5;
            outgoing.Paragraphs[1].Marker = BoardTextMarker.UpperLatin;
            string exported = (string)serialize.Invoke(null, new object[] { outgoing });
            var roundTrip = (BoardRichText)parse.Invoke(null, new object[] { exported, fallback });
            MethodInfo richSerialize = typeof(MainWindow).Assembly.GetType("Whiteboard.App.RichTextClipboard").GetMethod("Serialize");
            Assert(BoardRichText.AreEqual(outgoing, roundTrip), "Exported HTML lost text, whitespace, list or character formatting.\n" +
                richSerialize.Invoke(null, new object[] { outgoing }) + "\n" + richSerialize.Invoke(null, new object[] { roundTrip }));
            byte[] exportedBytes = Encoding.UTF8.GetBytes(exported);
            int startByte = int.Parse(System.Text.RegularExpressions.Regex.Match(exported, @"StartFragment:(\d+)").Groups[1].Value);
            int endByte = int.Parse(System.Text.RegularExpressions.Regex.Match(exported, @"EndFragment:(\d+)").Groups[1].Value);
            string markedFragment = exported.Substring(exported.IndexOf("<!--StartFragment-->", StringComparison.Ordinal) + 20);
            markedFragment = markedFragment.Substring(0, markedFragment.IndexOf("<!--EndFragment-->", StringComparison.Ordinal));
            Assert(Encoding.UTF8.GetString(exportedBytes, startByte, endByte - startByte) == markedFragment &&
                int.Parse(System.Text.RegularExpressions.Regex.Match(exported, @"EndHTML:(\d+)").Groups[1].Value) == exportedBytes.Length,
                "HTML fragment offsets do not describe the UTF-8 payload.");

            var document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(20, 20);
            element.Content = "replace this";
            element.RichText = BoardRichText.FromPlainText(element);
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "html-clipboard")), () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", element);
            RichTextBox editor = Get<RichTextBox>(window, "_canvasTextEditor");
            SelectText(editor, 0, element.Content.Length);
            var data = new DataObject();
            const string startMarker = "<!--StartFragment-->";
            const string endMarker = "<!--EndFragment-->";
            string fragment = "<p><b>粘贴</b>成功</p>";
            string htmlDocument = "<html><body>" + startMarker + fragment + endMarker + "</body></html>";
            string headerFormat = "Version:0.9\r\nStartHTML:{0:D8}\r\nEndHTML:{1:D8}\r\nStartFragment:{2:D8}\r\nEndFragment:{3:D8}\r\n";
            int headerLength = Encoding.UTF8.GetByteCount(string.Format(CultureInfo.InvariantCulture, headerFormat, 0, 0, 0, 0));
            int startFragment = headerLength + Encoding.UTF8.GetByteCount("<html><body>" + startMarker);
            int endFragment = startFragment + Encoding.UTF8.GetByteCount(fragment);
            string header = string.Format(CultureInfo.InvariantCulture, headerFormat, headerLength,
                headerLength + Encoding.UTF8.GetByteCount(htmlDocument), startFragment, endFragment);
            data.SetData(DataFormats.Html, header + htmlDocument);
            data.SetData(DataFormats.UnicodeText, "plain fallback");
            Call(window, "CanvasRichText_Pasting", editor, new DataObjectPastingEventArgs(data, false, DataFormats.Html));
            Assert(element.Content == "粘贴成功" && element.RichText.Paragraphs[0].Runs[0].Bold,
                "The HTML clipboard format was not preferred or parsed.");
            SelectText(editor, 0, element.Content.Length);
            var copied = new DataObject();
            Call(window, "CanvasRichText_Copying", editor, new DataObjectCopyingEventArgs(copied, false));
            Assert(copied.GetDataPresent(DataFormats.Html) &&
                ((BoardRichText)parse.Invoke(null, new object[] { copied.GetData(DataFormats.Html), fallback })).PlainText == element.Content,
                "The copy command did not publish usable HTML.");
            Call(window, "EndCanvasTextEdit");
        }

        private static void XmlClipboardPreservesCharacterFormatting()
        {
            Type adapter = typeof(MainWindow).Assembly.GetType("Whiteboard.App.XmlRichTextClipboard");
            MethodInfo parse = adapter.GetMethod("Parse");
            MethodInfo serialize = adapter.GetMethod("Serialize");
            const string sample = "<RichText><TextLines><TextLine><LineSpacing>1.5</LineSpacing><TextAlignment>Center</TextAlignment>" +
                "<TextRuns><TextRun><Text>中文 &amp; English&#xD;&#xA;</Text><FontSize>40</FontSize><FontVariants>Superscript</FontVariants>" +
                "<FontStyle>Italic</FontStyle><FontWeight>Bold</FontWeight><FontFamily><Source>Microsoft YaHei</Source></FontFamily>" +
                "<Foreground><ColorBrush>#FFFF0000</ColorBrush></Foreground><Decoration>Underline,Strikethrough</Decoration>" +
                "<TextEffects><TextHalo><Opacity>1</Opacity><Weight>8</Weight><Color>#FF04D321</Color></TextHalo>" +
                "<TextFill><FillBrush><ColorBrush>#FFFFFFFF</ColorBrush></FillBrush></TextFill></TextEffects></TextRun></TextRuns>" +
                "<MarginLeft>12</MarginLeft><Indent>4</Indent><TextMarker>None</TextMarker></TextLine>" +
                "<TextLine><DefaultRunProperty><TextRun><Text></Text><FontSize>40</FontSize></TextRun></DefaultRunProperty></TextLine>" +
                "</TextLines></RichText>";
            var rich = (BoardRichText)parse.Invoke(null, new object[] { sample });
            BoardTextRun first = rich.Paragraphs[0].Runs[0];
            Assert(rich.PlainText == "中文 & English\n" && rich.Paragraphs.Count == 2 && rich.Paragraphs[0].LineSpacing == 1.5 &&
                first.Bold && first.Italic && first.Underline && first.Strikethrough && first.Script == BoardTextScript.Superscript &&
                first.FontSize == 40 && first.Color == "#FFFF0000" && first.Effects.FillColor == "#FFFFFFFF" && first.Effects.HaloRadius == 8,
                "External clipboard lost paragraph boundaries, character formatting or independent effects.");
            var roundTrip = (BoardRichText)parse.Invoke(null, new object[] { serialize.Invoke(null, new object[] { rich }) });
            Assert(BoardRichText.AreEqual(rich, roundTrip), "Clipboard XML export did not preserve the parsed text model.");
            var texturedRich = new BoardRichText
            {
                Paragraphs = new[]
                {
                    new { Text = "蓝色", Texture = BoardTextTexture.Speckle, Fill = "#FFFFFFFF", Mark = "#FF8FAADC" },
                    new { Text = "绿色", Texture = BoardTextTexture.CrossHatch, Fill = "#FFA9D18E", Mark = "#FF548235" },
                    new { Text = "橙色", Texture = BoardTextTexture.Diagonal, Fill = "#FFF8CBAD", Mark = "#FFF4B183" }
                }.Select(item =>
                {
                    BoardTextRun textureRun = BoardTextRun.FromElement(BoardElement.CreateText(0, 0), item.Text);
                    textureRun.Effects = new BoardTextEffects
                    {
                        Texture = item.Texture,
                        FillColor = item.Fill,
                        TextureColor = item.Mark
                    };
                    return new BoardTextParagraph { Runs = new List<BoardTextRun> { textureRun } };
                }).ToList()
            };
            string texturedXml = (string)serialize.Invoke(null, new object[] { texturedRich });
            BoardRichText texturedRoundTrip = (BoardRichText)parse.Invoke(null, new object[] { texturedXml });
            Assert(texturedXml.Contains("<Source>id://3e13651305d90e70f936a3dbba8c2a53</Source>") &&
                texturedXml.Contains("<Source>id://2b50742e13189ed94637f355541dcb13</Source>") &&
                texturedXml.Contains("<Source>id://e0744e3cfce9de8eba17a24761361f7e</Source>") &&
                texturedXml.Contains("<Viewport>0,0,86,50</Viewport>") && BoardRichText.AreEqual(texturedRich, texturedRoundTrip),
                "External fill textures did not retain their resource IDs, scale or round-trip properties.");
            var markerText = new BoardRichText
            {
                Paragraphs = new[] { BoardTextMarker.Disc, BoardTextMarker.Disc, BoardTextMarker.Square,
                    BoardTextMarker.Triangle, BoardTextMarker.Check, BoardTextMarker.Star, BoardTextMarker.Decimal,
                    BoardTextMarker.Parenthesis, BoardTextMarker.Circle, BoardTextMarker.UpperLatin, BoardTextMarker.LowerLatin }
                    .Select((marker, index) => new BoardTextParagraph
                    {
                        Marker = marker, LeftIndent = 48, FirstLineIndent = 48,
                        Runs = new List<BoardTextRun> { BoardTextRun.FromElement(BoardElement.CreateText(0, 0), "列表 " + index) }
                    }).ToList()
            };
            string markerXml = (string)serialize.Invoke(null, new object[] { markerText });
            var parsedMarkers = (BoardRichText)parse.Invoke(null, new object[] { markerXml });
            Assert(parsedMarkers != null, "External list marker XML could not be parsed after export.");
            Assert(markerText.Paragraphs.Select(p => p.Marker).SequenceEqual(parsedMarkers.Paragraphs.Select(p => p.Marker)),
                "External list marker types changed during an XML round trip: " +
                string.Join(",", markerText.Paragraphs.Select(p => p.Marker)) + " -> " +
                string.Join(",", parsedMarkers.Paragraphs.Select(p => p.Marker)));
            Assert(markerXml.Contains("<AutoNumberType>ArabicPeriod</AutoNumberType>") &&
                markerXml.Contains("<TextMarker>Circle</TextMarker>") && markerXml.Contains("<TextMarker>Box</TextMarker>") &&
                !markerXml.Contains("•\t列表"), "External list markers were flattened into text instead of native paragraph markers.");
            Assert(markerXml.Contains("<TextMarker>Rect</TextMarker>") && markerXml.Contains("<TextMarker>Tick</TextMarker>") &&
                markerXml.Contains("<TextMarker>Square</TextMarker>") && markerXml.Contains("<Char>▶</Char>") &&
                !markerXml.Contains("<Source>Wingdings 3</Source>") && markerXml.Contains("<Char>n</Char>") &&
                markerXml.Contains("<Char>ü</Char>") && markerXml.Contains("<Char>«</Char>"),
                "External list serialization did not preserve the mapped paragraph markers.");
            Assert(BoardRichText.AreEqual(markerText, parsedMarkers), "External list text or paragraph formatting changed during an XML round trip.");
            const string xmlBullet = "<RichText><TextLines><TextLine><LineSpacing>1</LineSpacing><TextRuns><TextRun>" +
                "<Text>项目 A&#xD;&#xA;</Text><FontSize>40</FontSize><FontFamily><Source>Microsoft YaHei</Source></FontFamily>" +
                "<Foreground><ColorBrush>#FF000000</ColorBrush></Foreground></TextRun></TextRuns><MarginLeft>48</MarginLeft><Indent>48</Indent>" +
                "<TextMarkerStyle><FontFamily><Source>Wingdings</Source></FontFamily><Char>l</Char><FontSize>40</FontSize></TextMarkerStyle>" +
                "<TextMarker>Circle</TextMarker><IndentType>Hanging</IndentType></TextLine></TextLines></RichText>";
            var parsedBullet = (BoardRichText)parse.Invoke(null, new object[] { xmlBullet });
            Assert(parsedBullet.Paragraphs[0].Marker == BoardTextMarker.Disc && parsedBullet.PlainText == "项目 A\n",
                "The external Wingdings circle bullet was confused with the whiteboard's circled-number marker.");
            string[] nativeMarkerSamples =
            {
                "<RichText><TextLines><TextLine><TextMarkerStyle><FontFamily><Source>Wingdings</Source></FontFamily><Char>n</Char></TextMarkerStyle><TextMarker>Rect</TextMarker></TextLine></TextLines></RichText>",
                "<RichText><TextLines><TextLine><TextMarkerStyle><FontFamily><Source>Wingdings 3</Source></FontFamily><Char>u</Char></TextMarkerStyle><TextMarker>Box</TextMarker></TextLine></TextLines></RichText>",
                "<RichText><TextLines><TextLine><TextMarkerStyle><FontFamily><Source>Wingdings</Source></FontFamily><Char>ü</Char></TextMarkerStyle><TextMarker>Tick</TextMarker></TextLine></TextLines></RichText>",
                "<RichText><TextLines><TextLine><TextMarkerStyle><FontFamily><Source>Wingdings</Source></FontFamily><Char>«</Char></TextMarkerStyle><TextMarker>Square</TextMarker></TextLine></TextLines></RichText>",
                "<RichText><TextLines><TextLine><TextMarkerStyle><FontFamily><Source>Microsoft YaHei</Source></FontFamily><Char>&#x32B1;</Char></TextMarkerStyle><TextMarker>Box</TextMarker></TextLine></TextLines></RichText>",
                "<RichText><TextLines><TextLine><TextMarkerStyle><FontFamily><Source>Microsoft YaHei</Source></FontFamily><Char>&#x32BF;</Char></TextMarkerStyle><TextMarker>Box</TextMarker></TextLine></TextLines></RichText>",
                "<RichText><TextLines><TextLine><TextMarkerStyle><FontFamily><Source>Microsoft YaHei</Source></FontFamily><Char>&#x32A0;</Char></TextMarkerStyle><TextMarker>Box</TextMarker></TextLine></TextLines></RichText>"
            };
            BoardTextMarker[] nativeMarkerTypes =
            {
                BoardTextMarker.Square, BoardTextMarker.Triangle, BoardTextMarker.Check, BoardTextMarker.Star,
                BoardTextMarker.Circle, BoardTextMarker.Circle, BoardTextMarker.None
            };
            for (int index = 0; index < nativeMarkerSamples.Length; index++)
            {
                var nativeMarker = (BoardRichText)parse.Invoke(null, new object[] { nativeMarkerSamples[index] });
                Assert(nativeMarker?.Paragraphs[0].Marker == nativeMarkerTypes[index],
                    "An external list marker mapped to the wrong whiteboard marker at sample " + index + ".");
            }
            foreach (string invalid in new[] { "<RichText>", "<!DOCTYPE RichText [<!ENTITY x 'bad'>]><RichText>&x;</RichText>",
                sample.Replace("<FontSize>40</FontSize>", "<FontSize>NaN</FontSize>") })
                Assert(parse.Invoke(null, new object[] { invalid }) == null, "Malformed external data bypassed the text fallback.");

            var document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(20, 20);
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "xml-clipboard")), () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", element);
            var editor = Get<RichTextBox>(window, "_canvasTextEditor");
            editor.SelectAll();
            var data = new DataObject();
            data.SetData("CVTEWindowsTextEditor", sample);
            data.SetData(DataFormats.UnicodeText, "plain fallback");
            Call(window, "CanvasRichText_Pasting", editor, new DataObjectPastingEventArgs(data, false, DataFormats.UnicodeText));
            Assert(element.Content == rich.PlainText && BoardRichText.AreEqual(rich, element.RichText),
                "Pasting Clipboard XML lost text, paragraph or character formatting.");
            editor.SelectAll();
            var copied = new DataObject();
            Call(window, "CanvasRichText_Copying", editor, new DataObjectCopyingEventArgs(copied, false));
            Assert(copied.GetDataPresent("CVTEWindowsTextEditor"), "Copy did not publish the external text format.");
            Call(window, "EndCanvasTextEdit");
        }

        private static void RtfClipboardExportsCommonFormatting()
        {
            var rich = new BoardRichText
            {
                Paragraphs = new List<BoardTextParagraph>
                {
                    new BoardTextParagraph
                    {
                        Alignment = BoardTextAlignment.Center,
                        Runs = new List<BoardTextRun>
                        {
                            new BoardTextRun { Text = "Office 粗体", FontFamily = "Arial", FontSize = 24,
                                Color = "#FFCC0000", Bold = true, Underline = true }
                        }
                    },
                    new BoardTextParagraph
                    {
                        Runs = new List<BoardTextRun>
                        {
                            new BoardTextRun { Text = "WPS italic", FontFamily = "Calibri", FontSize = 18,
                                Color = "#FF006699", Italic = true }
                        }
                    }
                }
            };
            Type rtfClipboard = typeof(MainWindow).Assembly.GetType("Whiteboard.App.RtfRichTextClipboard");
            string rtf = (string)rtfClipboard.GetMethod("Serialize").Invoke(null, new object[] { rich });
            Assert(!string.IsNullOrEmpty(rtf) && rtf.StartsWith("{\\rtf", StringComparison.Ordinal),
                "Copy did not produce a standard RTF payload.");

            MethodInfo createRtfInput = typeof(MainWindow).Assembly.GetType("Whiteboard.App.RtfRichTextClipboard")
                .GetMethod("CreateInputStream");
            byte[] rtfBytes = Encoding.UTF8.GetBytes(rtf);
            using (var originalStream = new MemoryStream(rtfBytes))
            {
                originalStream.Position = Math.Min(5, originalStream.Length);
                long originalPosition = originalStream.Position;
                using (var copiedStream = (MemoryStream)createRtfInput.Invoke(null, new object[] { originalStream }))
                    Assert(copiedStream != null && copiedStream.ToArray().SequenceEqual(rtfBytes) &&
                        originalStream.Position == originalPosition,
                        "Reading RTF from a stream changed its contents or source position.");
            }
            int maximumClipboardBytes = (int)typeof(MainWindow).Assembly.GetType("Whiteboard.App.RichTextClipboard")
                .GetField("MaximumBytes", BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
            Assert(createRtfInput.Invoke(null, new object[] { new byte[maximumClipboardBytes + 1] }) == null,
                "An oversized RTF clipboard payload was not rejected.");

            var document = new FlowDocument();
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(rtf)))
                new TextRange(document.ContentStart, document.ContentEnd).Load(stream, DataFormats.Rtf);
            MethodInfo readRichText = typeof(MainWindow).Assembly.GetType("Whiteboard.App.RichTextAdapter").GetMethod("Read");
            BoardRichText roundTrip = (BoardRichText)readRichText.Invoke(null, new object[] { document });
            Assert(roundTrip.PlainText == rich.PlainText && roundTrip.Paragraphs.Count == 2 &&
                roundTrip.Paragraphs[0].Alignment == BoardTextAlignment.Center &&
                roundTrip.Paragraphs[0].Runs[0].Bold && roundTrip.Paragraphs[0].Runs[0].Underline &&
                roundTrip.Paragraphs[0].Runs[0].Color == "#FFCC0000" && roundTrip.Paragraphs[1].Runs[0].Italic &&
                roundTrip.Paragraphs[1].Runs[0].FontFamily == "Calibri",
                "The RTF clipboard payload lost common Office/WPS paragraph or character formatting. " +
                string.Join(" | ", roundTrip.Paragraphs.Select(paragraph => paragraph.Alignment + ":" + string.Join(",",
                    paragraph.Runs.Select(run => run.Text + "/" + run.FontFamily + "/" + run.FontSize + "/" + run.Color + "/" +
                        run.Bold + "/" + run.Italic + "/" + run.Underline)))));

            const string officeStyleRtf =
                @"{\rtf1\ansi\ansicpg1252\deff0\uc1{\fonttbl{\f0\froman\fcharset0 Arial;}{\f1\fswiss\fcharset0 Calibri;}}" +
                @"{\colortbl ;\red204\green0\blue0;\red0\green102\blue153;}\pard\qc\f0\fs48\cf1\b\ul Office \u20013?\u25991?\par" +
                @"\pard\ql\b0\ul0\i\f1\fs36\cf2 WPS italic\par}";
            var officeDocument = new FlowDocument();
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(officeStyleRtf)))
                new TextRange(officeDocument.ContentStart, officeDocument.ContentEnd).Load(stream, DataFormats.Rtf);
            BoardRichText officeText = (BoardRichText)readRichText.Invoke(null, new object[] { officeDocument });
            Assert(officeText.Paragraphs.Count == 2 && officeText.Paragraphs[0].Alignment == BoardTextAlignment.Center &&
                officeText.Paragraphs[0].Runs.Any(run => run.Text.Contains("Office 中文") && run.FontFamily == "Arial" &&
                    run.FontSize == 32 && run.Color == "#FFCC0000" && run.Bold && run.Underline) &&
                officeText.Paragraphs[1].Runs.Any(run => run.Text.Contains("WPS italic") && run.FontFamily == "Calibri" &&
                    run.FontSize == 24 && run.Color == "#FF006699" && run.Italic && !run.Bold && !run.Underline),
                "A plain Office-style RTF document lost Unicode or common Word formatting during import. " +
                string.Join(" | ", officeText.Paragraphs.Select(paragraph => paragraph.Alignment + ":" + string.Join(",",
                    paragraph.Runs.Select(run => run.Text + "/" + run.FontFamily + "/" + run.FontSize + "/" + run.Color + "/" +
                        run.Bold + "/" + run.Italic + "/" + run.Underline)))));

            var board = BoardDocument.CreateNew();
            BoardElement target = BoardElement.CreateText(20, 20);
            target.Content = "replace this";
            target.RichText = BoardRichText.FromPlainText(target);
            board.Pages[0].Elements.Add(target);
            MainWindow window = CreateWindow(board, new RecoveryStore(Path.Combine(_directory, "rtf-clipboard")),
                () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", target);
            RichTextBox editor = Get<RichTextBox>(window, "_canvasTextEditor");
            SelectText(editor, 0, target.Content.Length);
            var source = new DataObject();
            source.SetData(DataFormats.Rtf, rtf);
            Call(window, "CanvasRichText_Pasting", editor, new DataObjectPastingEventArgs(source, false, DataFormats.Rtf));
            Assert(target.Content == rich.PlainText && target.RichText.Paragraphs[0].Runs[0].Underline,
                "Pasting an Office/WPS RTF payload lost its text or inherited underline formatting.");

            editor.SelectAll();
            var streamSource = new DataObject();
            streamSource.SetData(DataFormats.Rtf, new MemoryStream(Encoding.UTF8.GetBytes(rtf)));
            Call(window, "CanvasRichText_Pasting", editor, new DataObjectPastingEventArgs(streamSource, false, DataFormats.Rtf));
            Assert(target.Content == rich.PlainText && target.RichText.Paragraphs[1].Runs[0].Italic,
                "Pasting an RTF stream lost its text or character formatting.");

            editor.SelectAll();
            var byteSource = new DataObject();
            byteSource.SetData(DataFormats.Rtf, Encoding.UTF8.GetBytes(rtf));
            Call(window, "CanvasRichText_Pasting", editor, new DataObjectPastingEventArgs(byteSource, false, DataFormats.Rtf));
            Assert(target.Content == rich.PlainText && target.RichText.Paragraphs[0].Runs[0].Bold,
                "Pasting an RTF byte payload lost its text or character formatting.");

            editor.SelectAll();
            var copied = new DataObject();
            Call(window, "CanvasRichText_Copying", editor, new DataObjectCopyingEventArgs(copied, false));
            Assert(copied.GetDataPresent(DataFormats.Rtf) && copied.GetDataPresent(DataFormats.Html),
                "Copying rich text did not publish both RTF and CF_HTML formats.");
            Call(window, "EndCanvasTextEdit");
        }

        private static void TouchAndPenInputRemainSeparated()
        {
            Type boardTool = typeof(MainWindow).GetNestedType("BoardTool", BindingFlags.NonPublic);
            MethodInfo shouldIgnore = typeof(MainWindow).GetMethod("ShouldIgnoreTouchForCanvasDrawing",
                BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo shouldIgnoreActivePen = typeof(MainWindow).GetMethod("ShouldIgnoreTouchForActivePen",
                BindingFlags.Static | BindingFlags.NonPublic);
            object pen = Enum.Parse(boardTool, "Pen");
            object select = Enum.Parse(boardTool, "Select");
            object[][] downCases =
            {
                new object[] { TabletDeviceType.Touch, pen },
                new object[] { TabletDeviceType.Touch, Enum.Parse(boardTool, "Eraser") },
                new object[] { TabletDeviceType.Touch, select },
            };
            bool[] downExpected = { true, true, false };
            object[][] moveAndUpCases =
            {
                new object[] { TabletDeviceType.Touch, TabletDeviceType.Stylus, true },
                new object[] { TabletDeviceType.Touch, TabletDeviceType.Stylus, false },
                new object[] { TabletDeviceType.Stylus, TabletDeviceType.Stylus, true },
                new object[] { TabletDeviceType.Touch, TabletDeviceType.Touch, true }
            };
            bool[] moveAndUpExpected = { true, false, false, false };
            Assert(downCases.Select((testCase, index) => (bool)shouldIgnore.Invoke(null, testCase) == downExpected[index]).All(value => value) &&
                moveAndUpCases.Select((testCase, index) =>
                    (bool)shouldIgnoreActivePen.Invoke(null, testCase) == moveAndUpExpected[index]).All(value => value),
                "Touch contacts were not separated from pen-tool input and pen-gesture ownership.");
        }

        private static void RichTextImeCompositionEventsTrackLifecycle()
        {
            var document = BoardDocument.CreateNew();
            BoardElement element = BoardElement.CreateText(20, 20);
            element.Content = "竖排输入法";
            element.TextDirection = BoardTextDirection.VerticalRightToLeft;
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "ime-composition")), () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", element);
            var editor = Get<RichTextBox>(window, "_canvasTextEditor");
            var composition = new TextComposition(InputManager.Current, editor, string.Empty);
            editor.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputStartEvent
            });
            Assert(Get<bool>(editor, "_imeCompositionActive"), "IME composition start was not tracked.");
            using (var source = new HwndSource(new HwndSourceParameters("IME composition input verification")
            { Width = 1, Height = 1, WindowStyle = unchecked((int)0x80000000) }))
            {
                var enter = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                Call(window, "CanvasTextEditor_PreviewKeyDown", editor, enter);
                Assert(Get<RichTextBox>(window, "_canvasTextEditor") == editor && !enter.Handled,
                    "Enter during IME composition ended text editing or was consumed before the IME committed.");
                var escape = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                Call(window, "CanvasTextEditor_PreviewKeyDown", editor, escape);
                Assert(Get<RichTextBox>(window, "_canvasTextEditor") == editor && !escape.Handled,
                    "Escape ended text editing during an active IME composition.");
            }
            editor.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputUpdateEvent
            });
            Assert(Get<bool>(editor, "_imeCompositionActive"), "IME composition update ended composition tracking.");
            var committedComposition = new TextComposition(InputManager.Current, editor, "你好");
            editor.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, committedComposition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent
            });
            Assert(!Get<bool>(editor, "_imeCompositionActive"), "IME composition completion left composition tracking active.");
            using (var source = new HwndSource(new HwndSourceParameters("IME committed Enter verification")
            { Width = 1, Height = 1, WindowStyle = unchecked((int)0x80000000) }))
            {
                var enter = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                Call(window, "CanvasTextEditor_PreviewKeyDown", editor, enter);
                Assert(Get<RichTextBox>(window, "_canvasTextEditor") == editor && !enter.Handled,
                    "Enter after an IME commit ended text editing instead of leaving paragraph input available.");
            }

            editor.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputStartEvent
            });
            editor.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition)
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent
            });
            using (var source = new HwndSource(new HwndSourceParameters("IME cancellation input verification")
            { Width = 1, Height = 1, WindowStyle = unchecked((int)0x80000000) }))
            {
                var escape = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                Call(window, "CanvasTextEditor_PreviewKeyDown", editor, escape);
                Assert(Get<RichTextBox>(window, "_canvasTextEditor") == editor && escape.Handled,
                    "Escape used to cancel IME composition also ended text editing.");
            }
            Call(window, "EndCanvasTextEdit");
        }

        private static void TextOverflowEffectsAndTeachingMasksRemainConsistent()
        {
            var document = BoardDocument.CreateNew();
            BoardElement element = BoardElement.CreateText(100, 60);
            element.Width = 230;
            element.Content = "初始文字";
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "text-layout")), () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", element);
            var editor = Get<RichTextBox>(window, "_canvasTextEditor");
            double initialHeight = element.Height;
            SetEditorText(editor, "第一段较长文字用于验证自动换行\n第二段\n第三段\n第四段");
            double expandedHeight = element.Height;
            Assert(expandedHeight > initialHeight, "Typing multiple lines left the text clipped in its original box.");
            Assert(System.Windows.Input.ApplicationCommands.Undo.CanExecute(null, editor), "The text undo command is disabled.");
            Call(window, "Undo_Click", null, new RoutedEventArgs());
            Assert(element.Height == initialHeight && element.Content == "初始文字", "Text undo did not restore its original geometry.");
            Call(window, "Redo_Click", null, new RoutedEventArgs());
            Assert(element.Height == expandedHeight, "Text redo lost the expanded box.");
            Call(window, "EndCanvasTextEdit");
            Get<CommandHistory>(window, "_history").Undo();
            Assert(element.Height == initialHeight, "Document undo did not restore the original text height.");
            Get<CommandHistory>(window, "_history").Redo();
            element.Content = "文字效果";
            element.Height = 90;
            element.RichText = BoardRichText.FromPlainText(element);
            Call(window, "RenderAll");
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Text effects consistency")
            { Width = 960, Height = 540, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                byte[] plain = ExportPixels(window);
                var effects = new[]
                {
                    new BoardTextEffects { ShadowColor = "#FF000000", ShadowDistance = 10, ShadowBlur = 0, ShadowOpacity = 1 },
                    new BoardTextEffects { OutlineColor = "#FFFF0000", OutlineWidth = 3 },
                    new BoardTextEffects { ReflectionOpacity = 0.9, ReflectionLength = 1 },
                    new BoardTextEffects { GradientColor = "#FFFF0000" },
                    new BoardTextEffects { Opacity = 0.2 },
                    new BoardTextEffects { Skew = -20 },
                    new BoardTextEffects { PerspectiveColor = "#FF333333", PerspectiveAngle = 30,
                        PerspectiveDepth = 0.3, PerspectiveOpacity = 1 }
                };
                foreach (BoardTextEffects effect in effects)
                {
                    element.RichText.Paragraphs[0].Runs[0].Effects = effect;
                    Call(window, "RenderAll");
                    Assert(!plain.SequenceEqual(ExportPixels(window)), "An effect rendered no change without preset color changes.");
                }
                element.TextVerticalAlignment = BoardTextVerticalAlignment.Top;
                element.RichText.Paragraphs[0].Runs[0].Effects = effects[2];
                Call(window, "RenderAll");
                byte[] shortReflection = ExportPixels(window);
                element.Height = 180;
                Call(window, "RenderAll");
                Assert(shortReflection.SequenceEqual(ExportPixels(window)),
                    "Adding empty space below top-aligned text moved its reflection.");
                element.Height = 90;
                element.RichText.Paragraphs[0].Runs[0].Effects = effects[2];
                element.TextEffects = new BoardTextEffects { Masked = true };
                Call(window, "RenderAll");
                var authoringHost = canvas.Children.OfType<Border>().Single(item => item.Tag as string == element.Id);
                Assert(((Grid)((Grid)authoringHost.Child).Children[0]).Clip.IsEmpty(), "Authoring exposed masked text.");
                Set(window, "_isTeachingMode", true);
                Call(window, "RenderCanvas");
                var host = canvas.Children.OfType<Border>().Single(item => item.Tag as string == element.Id);
                var mask = (Grid)host.Child;
                Assert(((Grid)mask.Children[0]).Clip.IsEmpty(), "Masked text still included visible glyphs or reflected effects.");
                Call(window, "TeachingPen_Click", null, new RoutedEventArgs());
                Assert(Get<Dictionary<string, Geometry>>(window, "_textMaskReveals").Count == 0, "Selecting the pen revealed text.");
                Call(window, "TeachingEraser_Click", null, new RoutedEventArgs());
                Call(window, "StartInputGesture", new Point(120, 85), false);
                Call(window, "ProcessInputPoint", new Point(170, 85));
                Call(window, "FinishInputGesture");
                Geometry revealed = Get<Dictionary<string, Geometry>>(window, "_textMaskReveals")[element.Id];
                Assert(revealed.FillContains(new Point(45, 25)) && !revealed.FillContains(new Point(200, 70)),
                    "Eraser did not reveal only the swept portion of the mask.");
                Assert(document.Pages[0].Strokes.Count == 0 && element.TextEffects.Masked,
                    "Revealing text changed ink or persisted mask configuration.");
                Get<CommandHistory>(window, "_history").Undo();
                Assert(Get<Dictionary<string, Geometry>>(window, "_textMaskReveals").Count == 0, "Mask erasure could not be undone.");
                Get<CommandHistory>(window, "_history").Redo();
                Assert(Get<Dictionary<string, Geometry>>(window, "_textMaskReveals").Count == 1, "Mask erasure could not be redone.");
                Get<Dictionary<string, Geometry>>(window, "_textMaskReveals").Clear();
                Set(window, "_isPreviewMode", true);
                Call(window, "StartInputGesture", new Point(150, 90), false);
                Call(window, "FinishInputGesture");
                Assert(Get<Dictionary<string, Geometry>>(window, "_textMaskReveals").Count == 0, "Read-only preview mutated reveal state.");
                Set(window, "_isTeachingMode", false);
                Set(window, "_isPreviewMode", false);
            }
        }

        private static void MultilineTextRemainsVisibleAfterEditing()
        {
            var document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(100, 80);
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "multiline-layout")),
                () => MessageBoxResult.Cancel);
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Multiline text layout verification")
            { Width = 960, Height = 540, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                foreach (BoardTextVerticalAlignment alignment in Enum.GetValues(typeof(BoardTextVerticalAlignment)))
                {
                    element.TextVerticalAlignment = alignment;
                    Call(window, "RenderAll");
                    canvas.Measure(new Size(960, 540));
                    canvas.Arrange(new Rect(0, 0, 960, 540));
                    canvas.UpdateLayout();
                    Call(window, "BeginCanvasTextEdit", element);
                    var editor = Get<RichTextBox>(window, "_canvasTextEditor");
                    SetEditorText(editor, "第一行\n第二行\n第三行\n第四行\n最后一行");
                    editor.CaretPosition = editor.Document.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
                    Call(window, "InsertTextParagraph");
                    editor.Selection.Text = "新增一行";
                    canvas.UpdateLayout();
                    var added = (Paragraph)editor.Document.Blocks.LastBlock;
                    var previous = (Paragraph)added.PreviousBlock;
                    double lineDistance = added.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top -
                        previous.ContentEnd.GetCharacterRect(LogicalDirection.Backward).Top;
                    Assert(lineDistance >= 28, "Typing in a new paragraph overlapped the preceding line.");
                    Call(window, "EndCanvasTextEdit");
                    canvas.UpdateLayout();
                    RichTextBox display = Get<Dictionary<string, RichTextBox>>(window, "_textVisuals")[element.Id];
                    Rect last = display.Document.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
                    Border host = canvas.Children.OfType<Border>().Single(item => item.Tag as string == element.Id);
                    double bottom = last.IsEmpty ? double.PositiveInfinity : display.TranslatePoint(last.BottomLeft, host).Y;
                    Assert(!last.IsEmpty && bottom <= element.Height + 1,
                        "Ending text editing clipped the last line for " + alignment +
                        ": bottom=" + bottom + ", height=" + element.Height);
                    element.Content = "短文字";
                    element.RichText = BoardRichText.FromPlainText(element);
                    element.Height = 64;
                }
            }
        }

        private static void TextEditingBoundaryCasesRemainConsistent()
        {
            var document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(20, 20);
            element.Content = "甲乙\n\n丙丁\n";
            element.RichText = BoardRichText.FromPlainText(element);
            element.RichText.Paragraphs[0].Runs[0].Effects = new BoardTextEffects { ShadowColor = "#FF123456" };
            var replacement = BoardElement.CreateText(0, 0);
            replacement.Content = "外\n文";
            Type clipboard = typeof(MainWindow).Assembly.GetType("Whiteboard.App.RichTextClipboard");
            MethodInfo replace = clipboard.GetMethod("Replace");
            for (int start = 0; start <= element.Content.Length; start++)
                for (int end = start; end <= element.Content.Length; end++)
                {
                    var result = (BoardRichText)replace.Invoke(null, new object[] { element.RichText, start, end, BoardRichText.FromPlainText(replacement) });
                    Assert(result.PlainText == element.Content.Substring(0, start) + replacement.Content + element.Content.Substring(end),
                        "Rich replacement lost content at a paragraph boundary.");
                    result.Validate();
                }
            document.Pages[0].Elements.Add(element);
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "text-boundaries")), () => MessageBoxResult.Cancel);
            Call(window, "BeginCanvasTextEdit", element);
            var editor = Get<RichTextBox>(window, "_canvasTextEditor");
            SelectText(editor, 0, 1);
            ((CheckBox)window.FindName("ElementBoldCheckBox")).IsChecked = true;
            Call(window, "CopyTextFormat_Click", null, new RoutedEventArgs());
            SelectText(editor, 5, 1);
            Call(window, "PasteTextFormat_Click", null, new RoutedEventArgs());
            Assert(element.RichText.Paragraphs[2].Runs.Last().Bold && element.RichText.Paragraphs[2].Runs.Last().Effects.ShadowColor == "#FF123456",
                "Format painter lost character effects at its destination.");
            Assert(!Get<bool>(window, "_formatPainterActive"), "Format painter remained active after applying.");
            SelectText(editor, 2, 0);
            int initialCaret = (int)typeof(MainWindow).GetMethod("PlainOffset", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { editor.Document, editor.Selection.Start });
            Assert(initialCaret == 2, "Selecting paragraph end moved the caret: " + initialCaret);
            var spacing = (ComboBox)window.FindName("TextLineSpacingCombo");
            spacing.SelectedItem = spacing.Items.OfType<ComboBoxItem>().Single(item => (string)item.Tag == "1.5");
            int spacingCaret = (int)typeof(MainWindow).GetMethod("PlainOffset", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { editor.Document, editor.Selection.Start });
            Assert(spacingCaret == 2, "Spacing moved the caret: " + spacingCaret);
            var marker = (ComboBox)window.FindName("TextMarkerCombo");
            marker.SelectedItem = marker.Items.OfType<ComboBoxItem>().Single(item => (string)item.Tag == "Star");
            int paragraphCaret = (int)typeof(MainWindow).GetMethod("PlainOffset", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { editor.Document, editor.Selection.Start });
            Assert(paragraphCaret == 2, "Formatting moved the caret before paragraph insertion: " + paragraphCaret);
            EditingCommands.EnterParagraphBreak.Execute(null, editor);
            Assert(element.RichText.Paragraphs[1].Marker == BoardTextMarker.Star && element.RichText.Paragraphs[1].LineSpacing == 1.5,
                "Entering a paragraph lost its list or spacing format. " + string.Join(" | ", element.RichText.Paragraphs.Select(p =>
                    string.Concat(p.Runs.Select(r => r.Text)) + "/" + p.Marker + "/" + p.LineSpacing)));
            SelectText(editor, 0, 1);
            EditingCommands.ToggleItalic.Execute(null, editor);
            Assert(element.RichText.Paragraphs[0].Runs[0].Italic && element.RichText.Paragraphs[0].Runs[0].Effects.ShadowColor == "#FF123456",
                "Keyboard character formatting discarded custom effects.");
            SelectText(editor, 3, 0);
            EditingCommands.EnterParagraphBreak.Execute(null, editor);
            Assert(element.RichText.Paragraphs[1].Marker == BoardTextMarker.None, "Enter on an empty list item did not finish the list.");
            element.RichText.Paragraphs[1].Runs[0].FontSize = 41;
            Call(window, "EndCanvasTextEdit");
            Call(window, "RenderAll");
            Call(window, "BeginCanvasTextEdit", element);
            editor = Get<RichTextBox>(window, "_canvasTextEditor");
            SelectText(editor, 3, 0);
            Assert(((ComboBox)window.FindName("ElementFontSizeCombo")).Text == "41", "Empty paragraph lost its character formatting.");
            Call(window, "EndCanvasTextEdit");
            element.Content = "甲乙丙丁戊己庚辛\n\n末段";
            element.RichText = BoardRichText.FromPlainText(element);
            element.TextDirection = BoardTextDirection.VerticalRightToLeft;
            element.Width = 400;
            element.Height = 140;
            Call(window, "RenderAll");
            var canvas = (Canvas)window.FindName("BoardCanvas");
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Vertical text caret verification")
            { Width = 960, Height = 540, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                Call(window, "BeginCanvasTextEdit", element);
                editor = Get<RichTextBox>(window, "_canvasTextEditor");
                canvas.Measure(new Size(960, 540));
                canvas.Arrange(new Rect(0, 0, 960, 540));
                canvas.UpdateLayout();
                new RenderTargetBitmap(960, 540, 96, 96, PixelFormats.Pbgra32).Render(canvas);
                SelectText(editor, 2, 0);
                Call(editor, "MoveVerticalCaret", System.Windows.Input.Key.Up, true);
                Call(editor, "MoveVerticalCaret", System.Windows.Input.Key.Up, true);
                Assert(editor.Selection.Text == "甲乙", "Backward vertical selection lost its anchor.");
                Call(editor, "MoveVerticalCaret", System.Windows.Input.Key.Down, true);
                Assert(editor.Selection.Text == "乙", "Reversing vertical selection did not contract it.");
                SelectText(editor, 1, 0);
                Call(editor, "MoveVerticalCaret", System.Windows.Input.Key.Left, false);
                Assert(new TextRange(editor.Document.ContentStart, editor.CaretPosition).Text.Length > 1,
                    "The vertical left key did not move to the adjacent column.");
                object layout = Get<object>(editor, "_verticalLayout");
                var cells = ((System.Collections.IEnumerable)layout.GetType().GetProperty("Cells").GetValue(layout)).Cast<object>();
                object empty = cells.First(cell => (int)cell.GetType().GetField("Start").GetValue(cell) == 9 &&
                    (int)cell.GetType().GetField("Length").GetValue(cell) == 0);
                Rect bounds = (Rect)empty.GetType().GetField("Bounds").GetValue(empty);
                Assert((int)layout.GetType().GetMethod("HitTest").Invoke(layout, new object[] { new Point(bounds.X, bounds.Y) }) == 9,
                    "The empty vertical paragraph could not receive a caret.");
            }
            Call(window, "EndCanvasTextEdit");
            var table = BoardElement.CreateTable(10, 10);
            document.Pages[0].Elements.Add(table);
            Call(window, "RenderAll");
            Call(window, "SelectOnly", table.Id);
            Call(window, "UpdateSelectionPanel");
            ((ComboBox)window.FindName("ElementFontSizeCombo")).Text = "23.5";
            Call(window, "ApplyTypedFontSize");
            Assert(table.FontSize == 23.5, "Editable font size stopped working for tables.");
            Call(window, "TextFontSizeStep_Click", new Button { Tag = "1" }, new RoutedEventArgs());
            Assert(table.FontSize == 24.5, "Font size step stopped working for tables.");
        }

        private static MainWindow CreateWindow(BoardDocument document, RecoveryStore recovery,
            Func<MessageBoxResult> prompt, bool recoveredDocument = false)
        {
            var recent = new RecentDocumentStore(Path.Combine(_directory, "recent"),
                Path.Combine(_directory, "library"));
            var window = (MainWindow)Activator.CreateInstance(typeof(MainWindow), PrivateInstance, null,
                new object[] { null, document, null, recent, recovery, prompt, recoveredDocument }, null);
            Get<DispatcherTimer>(window, "_autoSaveTimer").Stop();
            Windows.Add(window);
            return window;
        }

        private static void SavingLegacyDocumentsProtectsOriginalAndRecovery()
        {
            string source = Path.Combine(_directory, "legacy.wboard");
            string copy = Path.Combine(_directory, "upgraded.wboard");
            using (var file = File.Create(source))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open()))
                    writer.Write("{\"SchemaVersion\":4,\"DocumentId\":\"old\",\"Title\":\"旧版\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1}");
                using (var writer = new StreamWriter(archive.CreateEntry("pages/page-0001.json").Open()))
                    writer.Write("{\"Id\":\"p\",\"Title\":\"页面 1\",\"BackgroundColor\":\"#FFFFFFFF\",\"Elements\":[]}");
            }
            var store = new BoardDocumentStore();
            byte[] original = File.ReadAllBytes(source);
            var document = store.Open(source);
            var recovery = new RecoveryStore(Path.Combine(_directory, "legacy-recovery"));
            MainWindow window = CreateWindow(document, recovery, () => MessageBoxResult.Yes);
            Set(window, "_documentPath", source);
            Call(window, "AddRectangle_Click", null, new RoutedEventArgs());
            recovery.Save(document);
            string chosen = null, suggested = null, error = null;
            bool warned = false;
            Set(window, "_chooseSavePath", new Func<SaveFileDialog, bool, bool>((dialog, legacy) =>
            {
                warned = legacy;
                suggested = dialog.FileName;
                if (chosen == null) return false;
                dialog.FileName = chosen;
                return true;
            }));
            Set(window, "_showSaveError", new Action<string>(message => error = message));
            Assert(!(bool)Call(window, "ConfirmCanLeaveCurrentDocument") && warned && suggested == "legacy - 新版.wboard" &&
                error == null && recovery.Exists && Get<bool>(window, "_isDirty"), "Canceling a legacy save discarded work or missed the warning.");
            chosen = source;
            Assert(!(bool)Call(window, "SaveCurrentDocument") && error != null && original.SequenceEqual(File.ReadAllBytes(source)),
                "Selecting the legacy source overwrote it.");
            chosen = Path.Combine(source, "invalid.wboard");
            error = null;
            Assert(!(bool)Call(window, "SaveCurrentDocument") && error != null && Get<string>(window, "_documentPath") == source &&
                recovery.Exists && Get<bool>(window, "_isDirty"), "A failed Save As changed the target or cleared the draft.");
            string moved = Path.Combine(_directory, "moved-legacy.wboard");
            File.Move(source, moved);
            chosen = null;
            warned = false;
            Assert(!(bool)Call(window, "SaveCurrentDocument") && warned && !File.Exists(source),
                "A moved legacy file lost its source version or was recreated without confirmation.");
            File.Move(moved, source);
            chosen = copy;
            using (File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert((bool)Call(window, "SaveCurrentDocument") && !recovery.Exists && !Get<bool>(window, "_isDirty") &&
                    store.ReadSummary(copy).SchemaVersion == BoardDocument.CurrentSchemaVersion && store.Open(copy).Pages[0].Elements.Count == 1 &&
                    Get<string>(window, "_documentPath") == copy, "Could not save an upgrade copy with the original in use.");
            chosen = source;
            Assert(!(bool)Call(window, "SaveDocument", true) && !warned && original.SequenceEqual(File.ReadAllBytes(source)) &&
                Get<string>(window, "_documentPath") == copy, "Explicit Save As overwrote another legacy file.");
            chosen = Path.Combine(_directory, "another-copy.wboard");
            using (File.Open(copy, FileMode.Open, FileAccess.Read, FileShare.None))
                Call(window, "SaveAsFromMenu_Click", null, new RoutedEventArgs());
            Assert(Get<string>(window, "_documentPath") == chosen && File.Exists(chosen) && File.Exists(copy),
                "Save As did not create a separate file.");
        }

        private static void AutosavedDraftRequiresConfirmationBeforeNewDocument()
        {
            var recovery = new RecoveryStore(Path.Combine(_directory, "draft"));
            var document = BoardDocument.CreateNew("未命名草稿");
            document.Pages[0].Elements.Add(BoardElement.CreateText(10, 10));
            int promptCount = 0;
            MessageBoxResult response = MessageBoxResult.Cancel;
            MainWindow window = CreateWindow(document, recovery, () => { promptCount++; return response; });
            Set(window, "_isDirty", true);
            WaitForRecovery(window);
            Assert(recovery.Exists && !Get<bool>(window, "_isDirty"), "Draft autosave did not complete.");

            Call(window, "NewDocument_Click", null, new RoutedEventArgs());
            Assert(promptCount == 1 && recovery.Exists && Get<BoardDocument>(window, "_document") == document,
                "Canceling New must preserve the autosaved draft and its recovery snapshot.");
            response = MessageBoxResult.No;
            Call(window, "NewDocument_Click", null, new RoutedEventArgs());
            Assert(promptCount == 2 && !recovery.Exists && Get<BoardDocument>(window, "_document") != document,
                "Only an explicit discard may replace an autosaved draft.");
            Call(window, "NewDocument_Click", null, new RoutedEventArgs());
            Assert(promptCount == 2, "An untouched empty document must not require a save prompt.");
        }

        private static void SavingRecoveredDraftClearsTheLeavePrompt()
        {
            var recovery = new RecoveryStore(Path.Combine(_directory, "recovered"));
            var document = BoardDocument.CreateNew("恢复课件");
            recovery.Save(document);
            int promptCount = 0;
            MainWindow window = CreateWindow(recovery.Open(), recovery,
                () => { promptCount++; return MessageBoxResult.Cancel; });
            Set(window, "_isRecoveredDocument", true);
            Assert(!(bool)Call(window, "ConfirmCanLeaveCurrentDocument") && promptCount == 1 && recovery.Exists,
                "An unchanged recovered draft still needs confirmation before leaving.");
            string path = Path.Combine(_directory, "saved.wboard");
            Set(window, "_documentPath", path);
            Assert((bool)Call(window, "SaveCurrentDocument"), "Saving a recovered document failed.");
            Assert(!recovery.Exists && (bool)Call(window, "ConfirmCanLeaveCurrentDocument") && promptCount == 1,
                "A successfully saved recovery must no longer need a leave prompt.");
            Assert(new BoardDocumentStore().Open(path).Title == document.Title, "Saved recovery is unreadable.");
        }

        private static void AspectChangesPreserveInkAcrossPagesAndUndo()
        {
            var document = BoardDocument.CreateNew();
            document.CanvasHeight = 960;
            document.Pages.Add(BoardPage.Create("页面 2"));
            foreach (BoardPage page in document.Pages)
            {
                var stroke = BoardStroke.Create("#80FFD84A", 18);
                stroke.Points.Add(new BoardStrokePoint { X = 100, Y = 800 });
                page.Strokes.Add(stroke);
            }
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "aspect")),
                () => MessageBoxResult.Cancel);
            var combo = (ComboBox)window.FindName("PageAspectCombo");
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().First(item => (string)item.Tag == "16:9");
            var store = new BoardDocumentStore();
            string path = Path.Combine(_directory, "aspect.wboard");
            store.Save(path, document);
            BoardDocument loaded = store.Open(path);
            Assert(loaded.CanvasHeight == 540 && loaded.Pages.All(page => page.Strokes[0].Points[0].Y == 800),
                "Changing aspect ratio must save all pages without discarding cropped ink.");
            CommandHistory history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(document.CanvasHeight == 960 && document.Pages.All(page => page.Strokes[0].Points[0].Y == 800),
                "Undo must restore the page size and the original ink coordinates.");
            history.Redo();
            document.Validate();
            Assert(document.CanvasHeight == 540, "Redo did not restore the selected aspect ratio.");
        }

        private static void PngRenderingExcludesSelectionAndRestoresIt()
        {
            var document = BoardDocument.CreateNew();
            var first = BoardElement.CreateShape(BoardElementType.Rectangle, 100, 100);
            var second = BoardElement.CreateShape(BoardElementType.Ellipse, 400, 100);
            document.Pages[0].Elements.AddRange(new[] { first, second });
            BoardStroke stroke = BoardStroke.Create("#FF202733", 4);
            stroke.Points.Add(new BoardStrokePoint { X = 160, Y = 300 });
            stroke.Points.Add(new BoardStrokePoint { X = 280, Y = 320 });
            document.Pages[0].Strokes.Add(stroke);
            var secondPage = BoardPage.Create("第二页");
            secondPage.Elements.Add(BoardElement.CreateShape(BoardElementType.Rectangle, 80, 90));
            var thirdPage = BoardPage.Create("第三页");
            thirdPage.Elements.Add(BoardElement.CreateShape(BoardElementType.Ellipse, 100, 110));
            document.Pages.AddRange(new[] { secondPage, thirdPage });
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "export")),
                () => MessageBoxResult.Cancel);
            var canvas = (Canvas)window.FindName("BoardCanvas");
            // Render without showing a window; a hidden Window suppresses its children's layout.
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Whiteboard export verification")
            {
                Width = (int)document.CanvasWidth,
                Height = (int)document.CanvasHeight,
                WindowStyle = unchecked((int)0x80000000) // WS_POPUP, without WS_VISIBLE.
            }))
            {
                source.RootVisual = canvas;
                canvas.Measure(new Size(document.CanvasWidth, document.CanvasHeight));
                canvas.Arrange(new Rect(0, 0, document.CanvasWidth, document.CanvasHeight));
                var strokeVisual = Get<Dictionary<string, System.Windows.Shapes.Path>>(window, "_strokeVisuals")[stroke.Id];
                HitTestResult strokeHit = VisualTreeHelper.HitTest(canvas,
                    new Point(220, 310));
                Assert(strokeVisual.IsHitTestVisible && ReferenceEquals(strokeHit?.VisualHit, strokeVisual),
                    "The rendered ink visual could not be hit-tested for selection.");
                byte[] baseline = ExportPixels(window);
                Assert(baseline.Distinct().Count() > 2, "The export baseline did not render page content.");

                Call(window, "SelectOnly", first.Id);
                Call(window, "UpdateSelectionPanel");
                Call(window, "UpdateElementSelectionVisuals");
                Assert(baseline.SequenceEqual(ExportPixels(window)), "PNG includes selection borders or resize handles.");
                Assert(Get<string>(window, "_selectedElementId") == first.Id &&
                    Get<Canvas>(window, "_selectionAdorner") != null, "PNG export did not restore single selection.");

                Call(window, "SelectMany", document.Pages[0].Elements, second.Id);
                Call(window, "UpdateSelectionPanel");
                Call(window, "UpdateElementSelectionVisuals");
                Assert(baseline.SequenceEqual(ExportPixels(window)), "PNG includes multi-selection decorations.");
                Assert(Get<HashSet<string>>(window, "_selectedElementIds").SetEquals(new[] { first.Id, second.Id }) &&
                    Get<string>(window, "_selectedElementId") == second.Id, "PNG export did not restore multi-selection.");

                Call(window, "SelectStrokes", new[] { stroke }, stroke.Id);
                Call(window, "UpdateSelectionPanel");
                Call(window, "UpdateElementSelectionVisuals");
                Assert(baseline.SequenceEqual(ExportPixels(window)),
                    "PNG includes the selection frame around selected ink.");
                Assert(Get<HashSet<string>>(window, "_selectedStrokeIds").SetEquals(new[] { stroke.Id }) &&
                    Get<Canvas>(window, "_selectionAdorner") != null,
                    "PNG export did not restore stroke selection.");

                string archivePath = Path.Combine(_directory, "ordered-pages.zip");
                window.ExportPagesPng(archivePath);
                using (var archiveFile = File.OpenRead(archivePath))
                using (var archive = new ZipArchive(archiveFile, ZipArchiveMode.Read, false))
                {
                    string[] names = archive.Entries.Select(entry => entry.FullName).ToArray();
                    Assert(names.SequenceEqual(new[] { "001-页面 1.png", "002-第二页.png", "003-第三页.png" }),
                        "Batch PNG output did not preserve page numbers, titles or order.");
                    using (Stream input = archive.Entries[0].Open())
                    {
                        byte[] header = new byte[24];
                        int read = input.Read(header, 0, header.Length);
                        int width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
                        int height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
                        Assert(read == header.Length && header.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
                            width == 960 && height == 540,
                            "Batch export did not create full-resolution PNG pages.");
                    }
                }
                Assert(Get<string>(window, "_activePageId") == document.Pages[0].Id &&
                    Get<HashSet<string>>(window, "_selectedStrokeIds").SetEquals(new[] { stroke.Id }),
                    "Batch image export changed the active page or stroke selection.");
            }
        }

        private static void AutosavePreservesOriginalAndCanceledNavigationKeepsRecovery()
        {
            var document = BoardDocument.CreateNew("original");
            string path = Path.Combine(_directory, "original.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            byte[] originalBytes = File.ReadAllBytes(path);
            var recovery = new RecoveryStore(Path.Combine(_directory, "saved-document-recovery"));
            MainWindow window = CreateWindow(document, recovery, () => MessageBoxResult.No);
            Set(window, "_documentPath", path);
            document.Title = "changed";
            Set(window, "_isDirty", true);
            WaitForRecovery(window);
            Assert(File.ReadAllBytes(path).SequenceEqual(originalBytes) && recovery.Open().Title == "changed",
                "Autosave must preserve the original file and write changes to a recovery snapshot.");
            Assert((bool)Call(window, "ConfirmCanLeaveCurrentDocument") && recovery.Exists &&
                Get<bool>(window, "_isRecoveredDocument"),
                "Accepting navigation must not delete recovery before the file dialog succeeds.");
            Assert((bool)Call(window, "SaveCurrentDocument") && store.Open(path).Title == "changed" && !recovery.Exists,
                "Explicit save must update the original file and clear its recovery snapshot.");
        }

        private static void PageAndObjectCommandsRoundTripThroughHistory()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "commands")),
                () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            string firstPageId = document.Pages[0].Id;
            Call(window, "AddPage_Click", null, new RoutedEventArgs());
            string addedPageId = document.Pages[1].Id;
            history.Undo();
            Assert(document.Pages.Count == 1, "Undo did not remove the added page.");
            history.Redo();
            Call(window, "ReorderPage", addedPageId, 0);
            Assert(document.Pages[0].Id == addedPageId, "Page reorder failed.");
            history.Undo();
            Assert(document.Pages[0].Id == firstPageId, "Page order was not restored.");
            Call(window, "SelectPage", firstPageId);
            Call(window, "AddRectangle_Click", null, new RoutedEventArgs());
            Call(window, "AddEllipse_Click", null, new RoutedEventArgs());
            BoardPage page = document.Pages[0];
            Call(window, "SelectMany", page.Elements, page.Elements[1].Id);
            Call(window, "ToggleGrouping_Click", null, new RoutedEventArgs());
            string groupId = page.Elements[0].GroupId;
            Assert(groupId != null && page.Elements.All(element => element.GroupId == groupId), "Grouping failed.");
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(page.Elements.Count == 4 && page.Elements[2].GroupId != groupId &&
                page.Elements[2].GroupId == page.Elements[3].GroupId, "Group paste must create an independent group.");
            Call(window, "DeleteSelectedElement");
            Assert(page.Elements.Count == 2, "Group deletion failed.");
            history.Undo();
            Assert(page.Elements.Count == 4, "Undo did not restore a deleted group.");
            double oldLeft = page.Elements[2].Left;
            Call(window, "NudgeSelectedElements", 10.0, 0.0);
            Assert(page.Elements[2].Left == oldLeft + 10, "Group movement failed.");
            history.Undo();
            Assert(page.Elements[2].Left == oldLeft, "Undo did not restore group positions.");
            Call(window, "DuplicatePage", firstPageId);
            Assert(document.Pages.Count == 3, "Page duplication failed.");
            document.Validate();
            string duplicateId = Get<string>(window, "_activePageId");
            Call(window, "DeletePage", duplicateId);
            history.Undo();
            Assert(document.Pages.Any(item => item.Id == duplicateId), "Undo did not restore a deleted page.");
            string path = Path.Combine(_directory, "commands.wboard");
            new BoardDocumentStore().Save(path, document);
            Assert(new BoardDocumentStore().Open(path).Pages.Count == 3, "Edited pages failed to round-trip.");
        }

        private static void InkGesturesAndErasingSupportUndo()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "ink")),
                () => MessageBoxResult.Cancel);
            Type toolType = typeof(MainWindow).GetNestedType("BoardTool", BindingFlags.NonPublic);
            Call(window, "SetActiveTool", Enum.Parse(toolType, "Highlighter"));
            Call(window, "StartInputGesture", new Point(100, 100), false);
            Call(window, "ProcessInputPoint", new Point(200, 100));
            Call(window, "FinishInputGesture");
            BoardStroke stroke = document.Pages[0].Strokes.Single();
            Assert(stroke.Color == "#80FFD84A" && stroke.Thickness == 18 && stroke.Points.Count == 2,
                "Highlighter input did not preserve points and style.");
            Call(window, "SetActiveTool", Enum.Parse(toolType, "Eraser"));
            Call(window, "StartInputGesture", new Point(150, 100), false);
            Call(window, "FinishInputGesture");
            Assert(document.Pages[0].Strokes.Count == 0, "Eraser did not remove the intersecting stroke.");
            Get<CommandHistory>(window, "_history").Undo();
            Assert(document.Pages[0].Strokes.Single().Id == stroke.Id, "Undo did not restore erased ink.");

            Call(window, "SetActiveTool", Enum.Parse(toolType, "Pen"));
            Set(window, "_currentInputPressure", 0.2);
            Call(window, "StartInputGesture", new Point(20, 20), true);
            Set(window, "_currentInputPressure", 0.8);
            Call(window, "ProcessInputPoint", new Point(60, 20));
            Call(window, "FinishInputGesture");
            BoardStroke pressureStroke = document.Pages[0].Strokes.Last();
            Assert(pressureStroke.PressureSensitive && pressureStroke.Points[0].Pressure == 0.2 &&
                pressureStroke.Points[1].Pressure == 0.8,
                "Stylus input did not retain pressure samples in the saved stroke model.");

            Call(window, "StartInputGesture", new Point(20, 20), false);
            Set(window, "_strokePointBudget", 2);
            Call(window, "ProcessInputPoint", new Point(30, 30));
            Call(window, "ProcessInputPoint", new Point(40, 40));
            Call(window, "FinishInputGesture");
            Assert(document.Pages[0].Strokes.Last().Points.Count == 2, "Input continued beyond its remaining point budget.");
            document.Validate();
        }

        private static void StrokeSelectionEditingSupportsHistoryAndStorage()
        {
            var document = BoardDocument.CreateNew();
            BoardPage page = document.Pages[0];
            BoardStroke first = BoardStroke.Create("#FF202733", 3);
            first.PressureSensitive = true;
            first.Points.Add(new BoardStrokePoint { X = 100, Y = 100, Pressure = 0.35 });
            first.Points.Add(new BoardStrokePoint { X = 180, Y = 120, Pressure = 0.85 });
            BoardStroke second = BoardStroke.Create("#FF202733", 3);
            second.Points.Add(new BoardStrokePoint { X = 220, Y = 160 });
            second.Points.Add(new BoardStrokePoint { X = 280, Y = 180 });
            page.Strokes.AddRange(new[] { first, second });

            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "stroke-edit")),
                () => MessageBoxResult.Cancel);
            Call(window, "SelectStrokes", new[] { first, second }, second.Id);
            Call(window, "UpdateSelectionPanel");
            Call(window, "UpdateElementSelectionVisuals");
            Assert(Get<HashSet<string>>(window, "_selectedStrokeIds").SetEquals(new[] { first.Id, second.Id }) &&
                Get<string>(window, "_selectedStrokeId") == second.Id,
                "Multi-selecting ink did not preserve the primary stroke.");
            Assert(((Button)window.FindName("CopySelectedButton")).IsEnabled &&
                ((Button)window.FindName("DeleteSelectedButton")).IsEnabled,
                "Selected ink did not enable its copy and delete operations.");

            var colorCombo = (ComboBox)window.FindName("ElementFillColorCombo");
            colorCombo.SelectedItem = colorCombo.Items.OfType<ComboBoxItem>()
                .First(item => string.Equals(item.Tag as string, "#FF000000", StringComparison.OrdinalIgnoreCase));
            Assert(page.Strokes.All(stroke => stroke.Color == "#FF000000"),
                "The shared stroke color control did not update every selected stroke.");
            Get<CommandHistory>(window, "_history").Undo();
            Assert(page.Strokes.All(stroke => stroke.Color == "#FF202733"),
                "Undo did not restore each selected stroke's original color.");

            var widthCombo = (ComboBox)window.FindName("ElementLineWidthCombo");
            widthCombo.SelectedItem = widthCombo.Items.OfType<ComboBoxItem>()
                .First(item => string.Equals(item.Tag as string, "18", StringComparison.Ordinal));
            Assert(page.Strokes.All(stroke => stroke.Thickness == 18),
                "The shared stroke width control did not update every selected stroke.");
            Get<CommandHistory>(window, "_history").Undo();
            Assert(page.Strokes.All(stroke => stroke.Thickness == 3),
                "Undo did not restore each selected stroke's original width.");

            Call(window, "CopySelectedElement");
            List<BoardStroke> clipboard = Get<List<BoardStroke>>(window, "_clipboardStrokes");
            Assert(clipboard.Count == 2 && clipboard[0].Id == first.Id &&
                clipboard[0].PressureSensitive && clipboard[0].Points[0].Pressure == 0.35,
                "Copying ink lost the saved pressure data.");
            Call(window, "PasteClipboardElement");
            Assert(page.Strokes.Count == 4 && page.Strokes[2].Id != first.Id &&
                page.Strokes[2].Points[0].X > first.Points[0].X &&
                page.Strokes[2].Points[0].Pressure == first.Points[0].Pressure,
                "Pasting ink did not create offset copies with independent IDs and pressure data.");

            CommandHistory history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(page.Strokes.Count == 2 &&
                Get<HashSet<string>>(window, "_selectedStrokeIds").SetEquals(new[] { first.Id, second.Id }),
                "Undoing ink paste did not restore the previous selection.");
            history.Redo();
            string[] pastedIds = Get<HashSet<string>>(window, "_selectedStrokeIds").ToArray();
            Call(window, "DeleteSelectedElement");
            Assert(page.Strokes.Count == 2, "Deleting selected ink did not remove all selected strokes.");
            history.Undo();
            Assert(page.Strokes.Count == 4 && pastedIds.All(id => page.Strokes.Any(stroke => stroke.Id == id)),
                "Undo did not restore deleted strokes and their IDs.");

            double originalX = page.Strokes.First(stroke => stroke.Id == pastedIds[0]).Points[0].X;
            Call(window, "NudgeSelectedStrokes", 10.0, 0.0);
            Assert(page.Strokes.First(stroke => stroke.Id == pastedIds[0]).Points[0].X == originalX + 10,
                "Nudging selected ink did not move its points.");
            history.Undo();
            Assert(page.Strokes.First(stroke => stroke.Id == pastedIds[0]).Points[0].X == originalX,
                "Undo did not restore the stroke's original point positions.");

            string path = Path.Combine(_directory, "stroke-edit.wboard");
            new BoardDocumentStore().Save(path, document);
            BoardStroke reopened = new BoardDocumentStore().Open(path).Pages[0].Strokes
                .First(stroke => stroke.Id == first.Id);
            Assert(reopened.PressureSensitive && reopened.Points[0].Pressure == 0.35,
                "Editing selected strokes corrupted the saved pressure data.");
            document.Validate();
        }

        private static void SelectedObjectOpacityRotationAndCommonStylesSupportHistory()
        {
            var document = BoardDocument.CreateNew("对象属性编辑");
            BoardPage page = document.Pages[0];
            BoardElement firstShape = BoardElement.CreateShape(BoardElementType.Rectangle, 100, 100);
            BoardElement secondShape = BoardElement.CreateShape(BoardElementType.Ellipse, 320, 100);
            BoardElement line = BoardElement.CreateShape(BoardElementType.Line, 100, 300);
            BoardElement arrow = BoardElement.CreateShape(BoardElementType.Arrow, 320, 300);
            page.Elements.AddRange(new[] { firstShape, secondShape, line, arrow });

            MainWindow window = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "element-properties")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(window, "_history");

            Call(window, "SelectOnly", firstShape.Id);
            Call(window, "UpdateSelectionPanel");
            TextBox rotationBox = (TextBox)window.FindName("ElementRotationTextBox");
            rotationBox.Text = "45";
            Call(window, "CommitSelectedElementRotation");
            Assert(firstShape.Rotation == 45, "The numeric rotation field did not update the selected shape.");
            history.Undo();
            Assert(firstShape.Rotation == 0, "Undo did not restore numeric shape rotation.");

            TextBox opacityBox = (TextBox)window.FindName("ElementOpacityTextBox");
            opacityBox.Text = "35";
            Call(window, "CommitSelectedElementOpacity");
            Assert(Math.Abs(firstShape.Opacity - 0.35) < 0.0001,
                "The opacity field did not update the selected shape.");
            history.Undo();
            Assert(firstShape.Opacity == 1, "Undo did not restore the selected shape's opacity.");

            Call(window, "SelectMany", new[] { firstShape, secondShape }, secondShape.Id);
            Call(window, "UpdateSelectionPanel");
            StackPanel appearancePanel = (StackPanel)window.FindName("ElementAppearancePanel");
            StackPanel fillRow = (StackPanel)window.FindName("ElementFillColorRow");
            Assert(appearancePanel.Visibility == Visibility.Visible && fillRow.Visibility == Visibility.Visible,
                "Multi-selecting shapes did not expose their common fill color property.");
            ComboBox fillColor = (ComboBox)window.FindName("ElementFillColorCombo");
            fillColor.SelectedItem = fillColor.Items.OfType<ComboBoxItem>()
                .First(item => string.Equals(item.Tag as string, "#FFFF1000", StringComparison.OrdinalIgnoreCase));
            Assert(firstShape.FillColor == "#FFFF1000" && secondShape.FillColor == "#FFFF1000",
                "The common fill color did not update every selected shape.");
            history.Undo();
            Assert(firstShape.FillColor == "#FFB7D9F5" && secondShape.FillColor == "#FFB7D9F5",
                "Undo did not restore each selected shape's fill color.");

            opacityBox.Text = "60";
            Call(window, "CommitSelectedElementOpacity");
            Assert(Math.Abs(firstShape.Opacity - 0.6) < 0.0001 &&
                Math.Abs(secondShape.Opacity - 0.6) < 0.0001,
                "The common opacity property did not update every selected shape.");
            history.Undo();
            Assert(firstShape.Opacity == 1 && secondShape.Opacity == 1,
                "Undo did not restore opacity for every selected shape.");

            Call(window, "SelectMarqueeContents", new Rect(90, 90, 420, 150));
            Assert(Get<HashSet<string>>(window, "_selectedElementIds").SetEquals(
                new[] { firstShape.Id, secondShape.Id }),
                "Marquee selection did not select each shape intersecting the selection rectangle.");

            Call(window, "SelectMany", new[] { line, arrow }, arrow.Id);
            Call(window, "UpdateSelectionPanel");
            StackPanel lineWidthRow = (StackPanel)window.FindName("ElementLineWidthRow");
            Assert(lineWidthRow.Visibility == Visibility.Visible,
                "Multi-selecting lines did not expose their shared thickness property.");
            ComboBox lineWidth = (ComboBox)window.FindName("ElementLineWidthCombo");
            lineWidth.SelectedItem = lineWidth.Items.OfType<ComboBoxItem>()
                .First(item => string.Equals(item.Tag as string, "8", StringComparison.Ordinal));
            Assert(line.StrokeThickness == 8 && arrow.StrokeThickness == 8,
                "The common line thickness did not update every selected line.");
            history.Undo();
            Assert(line.StrokeThickness == 2 && arrow.StrokeThickness == 2,
                "Undo did not restore each selected line's thickness.");
            lineWidth.SelectedItem = lineWidth.Items.OfType<ComboBoxItem>()
                .First(item => string.Equals(item.Tag as string, "3", StringComparison.Ordinal));
            Assert(line.StrokeThickness == 3 && arrow.StrokeThickness == 3,
                "The existing width of 3 is no longer available for selected lines.");
            history.Undo();
            Assert(line.StrokeThickness == 2 && arrow.StrokeThickness == 2,
                "Undo did not restore the matched default width.");

            var imageAsset = new BoardAsset
            {
                Id = Guid.NewGuid().ToString("N"),
                FileName = "opacity-pixel.png",
                ContentType = "image/png",
                Data = Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5qU1cAAAAASUVORK5CYII=")
            };
            BoardElement imageElement = BoardElement.CreateImage(imageAsset.Id, 550, 300, 60, 60);
            document.Assets.Add(imageAsset);
            page.Elements.Add(imageElement);
            Call(window, "RenderAll");
            Call(window, "SelectOnly", imageElement.Id);
            Call(window, "UpdateSelectionPanel");
            StackPanel opacityRow = (StackPanel)window.FindName("ElementOpacityRow");
            Assert(opacityRow.Visibility == Visibility.Visible,
                "Selecting an image did not expose the opacity control.");
            opacityBox.Text = "25";
            Call(window, "CommitSelectedElementOpacity");
            FrameworkElement imageVisual = ((Canvas)window.FindName("BoardCanvas")).Children
                .OfType<FrameworkElement>().First(visual => visual.Tag as string == imageElement.Id);
            Assert(Math.Abs(imageElement.Opacity - 0.25) < 0.0001 &&
                Math.Abs(imageVisual.Opacity - 0.25) < 0.0001,
                "Image opacity was not applied to the rendered image visual.");
            history.Undo();
            Assert(imageElement.Opacity == 1,
                "Undo did not restore the image opacity.");

            document.Validate();
        }

        private static void StrokeGeometrySmoothsCurvesAndUsesStylusPressure()
        {
            var stroke = BoardStroke.Create("#FF202733", 12);
            stroke.PressureSensitive = true;
            stroke.Points.Add(new BoardStrokePoint { X = 20, Y = 20, Pressure = 0.1 });
            stroke.Points.Add(new BoardStrokePoint { X = 100, Y = 20, Pressure = 0.9 });

            Type builder = typeof(MainWindow).Assembly.GetType("Whiteboard.App.StrokeGeometryBuilder");
            MethodInfo create = builder.GetMethod("Create", BindingFlags.Public | BindingFlags.Static);
            MethodInfo getCenterline = builder.GetMethod("GetSmoothedCenterline",
                BindingFlags.NonPublic | BindingFlags.Static);
            Geometry geometry = (Geometry)create.Invoke(null, new object[] { stroke, 1.0 });
            IList<Point> centerline = (IList<Point>)getCenterline.Invoke(null, new object[] { stroke });

            Assert(centerline.Count > stroke.Points.Count && centerline[0] == new Point(20, 20) &&
                centerline[centerline.Count - 1] == new Point(100, 20),
                "Ink smoothing did not interpolate a continuous centerline through the recorded endpoints.");
            Assert(geometry.FillContains(new Point(20, 22)), "The low-pressure segment was narrower than expected.");
            Assert(!geometry.FillContains(new Point(20, 23)), "The low-pressure segment was wider than expected.");
            Assert(geometry.FillContains(new Point(95, 27)), "The high-pressure segment was narrower than expected.");
            Assert(!geometry.FillContains(new Point(95, 31)), "The high-pressure segment was wider than expected.");

            stroke.PressureSensitive = false;
            Geometry uniformGeometry = (Geometry)create.Invoke(null, new object[] { stroke, 1.0 });
            Assert(uniformGeometry.FillContains(new Point(20, 25)) &&
                uniformGeometry.FillContains(new Point(100, 25)),
                "Mouse and legacy strokes must keep a consistent selected width.");

            var curvedStroke = BoardStroke.Create("#FF202733", 4);
            curvedStroke.Points.Add(new BoardStrokePoint { X = 20, Y = 20 });
            curvedStroke.Points.Add(new BoardStrokePoint { X = 60, Y = 60 });
            curvedStroke.Points.Add(new BoardStrokePoint { X = 100, Y = 20 });
            IList<Point> curvedCenterline = (IList<Point>)getCenterline.Invoke(null, new object[] { curvedStroke });
            Assert(curvedCenterline.Count > curvedStroke.Points.Count &&
                curvedCenterline[0] == new Point(20, 20) && curvedCenterline[curvedCenterline.Count - 1] == new Point(100, 20),
                "Curved ink did not receive interpolated samples while preserving its endpoints.");
        }

        private static void CoursewareTemplatesCreateValidEditableDocuments()
        {
            Assert(CoursewareTemplateCatalog.Templates.Count == 5,
                "The template catalog is missing one or more built-in templates.");
            var store = new BoardDocumentStore();
            int index = 0;
            foreach (CoursewareTemplate template in CoursewareTemplateCatalog.Templates)
            {
                BoardDocument document = template.CreateDocument();
                document.Validate();
                Assert(document.Pages.Count > 0 && document.Title == template.Title,
                    "A courseware template did not create a titled document with pages.");

                string path = Path.Combine(_directory, "template-" + index++ + ".wboard");
                store.Save(path, document);
                BoardDocument reopened = store.Open(path);
                Assert(reopened.Title == document.Title && reopened.Pages.Count == document.Pages.Count,
                    "A template document did not survive a save and reopen round trip.");
            }

            Assert(CoursewareTemplateCatalog.Templates.Any(template =>
                    template.CreateDocument().Pages.Any(page => page.MatchActivity != null)) &&
                CoursewareTemplateCatalog.Templates.Any(template =>
                    template.CreateDocument().Pages.Any(page => page.ChoiceActivity != null)),
                "The template catalog did not provide both interactive activity types.");
        }

        private static void RecoveryManagerHandoffSkipsDuplicatePrompts()
        {
            var original = new RecoveryStore(Path.Combine(_directory, "recovery-manager-handoff"));
            original.Save(BoardDocument.CreateNew("管理器恢复课件"));
            string recoveryPath = original.RecoveryPath;
            original.Dispose();

            RecoveryStore claimed = RecoveryStore.TryClaim(recoveryPath);
            Assert(claimed != null, "The recovery manager could not claim an available snapshot.");
            int promptCount = 0;
            BoardDocument recovered = claimed.Open();
            MainWindow window = CreateWindow(recovered, claimed,
                () => { promptCount++; return MessageBoxResult.Cancel; }, true);
            Call(window, "MainWindow_Loaded", window, new RoutedEventArgs());

            Assert(Get<bool>(window, "_isRecoveredDocument") && promptCount == 0 &&
                RecoveryStore.TryClaim(recoveryPath) == null,
                "A manager-restored snapshot prompted again or lost its exclusive lease.");
        }

        private static void BackgroundRecoveryDoesNotLoseConcurrentEdits()
        {
            var document = BoardDocument.CreateNew();
            var recovery = new RecoveryStore(Path.Combine(_directory, "background"));
            MainWindow window = CreateWindow(document, recovery, () => MessageBoxResult.Cancel);
            Call(window, "AddRectangle_Click", null, new RoutedEventArgs());
            var pending = (Task)Call(window, "SaveRecoveryAsync");
            Call(window, "AddEllipse_Click", null, new RoutedEventArgs());
            WaitForTask(pending);
            Assert(Get<bool>(window, "_isDirty") && recovery.Open().Pages[0].Elements.Count == 1 &&
                document.Pages[0].Elements.Count == 2,
                "An earlier background snapshot cleared dirty state or included concurrent mutable edits.");
            pending = (Task)Call(window, "SaveRecoveryAsync");
            string path = Path.Combine(_directory, "background-explicit.wboard");
            Set(window, "_documentPath", path);
            Assert((bool)Call(window, "SaveCurrentDocument"), "Explicit save during background recovery failed.");
            WaitForTask(pending);
            Assert(!recovery.Exists && !Get<bool>(window, "_isRecoveredDocument") && !Get<bool>(window, "_isDirty"),
                "A late recovery continuation resurrected state after explicit save.");
            Assert(new BoardDocumentStore().Open(path).Pages[0].Elements.Count == 2,
                "Explicit save omitted changes made during background recovery.");
        }

        private static void PageCardMenusFollowReorderingAndUndo()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "page-cards")),
                () => MessageBoxResult.Cancel);
            var buttons = Get<Dictionary<string, Button>>(window, "_pageButtons");
            Button first = buttons[document.Pages[0].Id];
            MenuItem Item(Button button, string title) => button.ContextMenu.Items.OfType<MenuItem>().Single(i => (string)i.Header == title);
            Assert(!Item(first, "上移一页").IsEnabled && !Item(first, "下移一页").IsEnabled && !Item(first, "删除页面").IsEnabled,
                "The only page can be moved or deleted.");
            Call(window, "AddPage_Click", null, new RoutedEventArgs());
            string secondId = document.Pages[1].Id;
            var more = ((Grid)first.Parent).Children.OfType<Button>().Single(b => b.Content as string == "⋯");
            Assert(ReferenceEquals(first.ContextMenu, more.ContextMenu) && Item(first, "下移一页").IsEnabled &&
                ((TextBlock)window.FindName("PageCountBadge")).Text == "2", "Card menu or page count was not refreshed.");
            Item(more, "下移一页").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(document.Pages[0].Id == secondId && Get<string>(window, "_activePageId") == secondId &&
                ReferenceEquals(first, buttons[document.Pages[1].Id]) && !Item(first, "下移一页").IsEnabled &&
                System.Windows.Automation.AutomationProperties.GetName(first).StartsWith("第 2 页"),
                "Reordering changed the selected page, rebuilt an unchanged preview or left stale page controls.");
            Item(first, "上移一页").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(document.Pages[1].Id == secondId, "Moving a card up failed.");
            var history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(document.Pages[0].Id == secondId && Item(first, "上移一页").IsEnabled, "Undo left stale menu boundaries.");
            history.Redo();
            Assert(document.Pages[1].Id == secondId && !Item(first, "上移一页").IsEnabled, "Redo left stale menu boundaries.");
            history.Undo();
            history.Undo();
            history.Undo();
            Assert(document.Pages.Count == 1 && Get<string>(window, "_activePageId") == document.Pages[0].Id &&
                ((Border)first.Content).BorderThickness.Left == 2, "Undoing a new page lost the active card highlight.");
        }

        private static void PageRailScrollsToTheActiveCard()
        {
            var document = BoardDocument.CreateNew();
            for (int i = 2; i <= 10; i++) document.Pages.Add(BoardPage.Create("页面 " + i));
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "page-scroll")),
                () => MessageBoxResult.Cancel);
            var panel = (Border)window.FindName("PagePanelContent");
            var scroll = (ScrollViewer)window.FindName("PageListScrollViewer");
            var buttons = Get<Dictionary<string, Button>>(window, "_pageButtons");
            ((Grid)panel.Parent).Children.Remove(panel);
            using (var source = new HwndSource(new HwndSourceParameters("Page rail verification")
            {
                Width = 220, Height = 490, WindowStyle = unchecked((int)0x80000000)
            }))
            {
                source.RootVisual = panel;
                void Layout()
                {
                    panel.Measure(new Size(220, 490));
                    panel.Arrange(new Rect(0, 0, 220, 490));
                    panel.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
                }
                Layout();
                Assert(scroll.ScrollableHeight > 0, "The page rail fixture did not overflow.");
                Call(window, "SelectPage", document.Pages.Last().Id);
                Layout();
                var last = buttons[document.Pages.Last().Id];
                Assert(scroll.VerticalOffset > 0 && last.TranslatePoint(new Point(0, last.ActualHeight), scroll).Y <= scroll.ActualHeight + 1,
                    "Selecting the last page left its card outside the viewport.");
                var more = ((Grid)last.Parent).Children.OfType<Button>().Single(b => b.Content as string == "⋯");
                var hit = panel.InputHitTest(more.TranslatePoint(new Point(16, 15), panel)) as DependencyObject;
                while (hit != null && !(hit is Button)) hit = VisualTreeHelper.GetParent(hit);
                Assert(ReferenceEquals(hit, more), "The selection button intercepted the menu hit area.");
                Call(window, "SelectPage", document.Pages[0].Id);
                Layout();
                Assert(scroll.VerticalOffset < 1, "Selecting the first card did not scroll back to the top.");
                Call(window, "AddPage_Click", null, new RoutedEventArgs());
                Layout();
                var added = buttons[document.Pages.Last().Id];
                Assert(added.TranslatePoint(new Point(0, added.ActualHeight), scroll).Y <= scroll.ActualHeight + 1,
                    "Adding a page did not scroll to the new card.");
            }
        }

        private static void ThumbnailCacheTracksEditsUndoAndPageSize()
        {
            var document = BoardDocument.CreateNew();
            document.Pages.Add(BoardPage.Create("second"));
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "thumbnails")),
                () => MessageBoxResult.Cancel);
            var buttons = Get<Dictionary<string, Button>>(window, "_pageButtons");
            Button first = buttons[document.Pages[0].Id];
            Button second = buttons[document.Pages[1].Id];
            Call(window, "RenderAll");
            Assert(ReferenceEquals(first, buttons[document.Pages[0].Id]) &&
                ReferenceEquals(second, buttons[document.Pages[1].Id]), "Unchanged thumbnails were rebuilt.");
            Call(window, "AddRectangle_Click", null, new RoutedEventArgs());
            Button edited = buttons[document.Pages[0].Id];
            Assert(!ReferenceEquals(first, edited) && ReferenceEquals(second, buttons[document.Pages[1].Id]),
                "Thumbnail cache failed to update just the edited page.");
            Get<CommandHistory>(window, "_history").Undo();
            Assert(!ReferenceEquals(edited, buttons[document.Pages[0].Id]), "Undo left a stale thumbnail.");
            var combo = (ComboBox)window.FindName("PageAspectCombo");
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().First(item => (string)item.Tag == "1:1");
            Assert(!ReferenceEquals(second, buttons[document.Pages[1].Id]), "Page-size changes left a stale thumbnail.");
        }

        private static void ImageInsertionUndoPreservesAssets()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "images")),
                () => MessageBoxResult.Cancel);
            var asset = new BoardAsset
            {
                Id = Guid.NewGuid().ToString("N"), FileName = "pixel.png", ContentType = "image/png",
                Data = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5qU1cAAAAASUVORK5CYII=")
            };
            var image = new BitmapImage();
            using (var stream = new MemoryStream(asset.Data))
            {
                image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream; image.EndInit(); image.Freeze();
            }
            var element = BoardElement.CreateImage(asset.Id, 20, 20, 80, 80);
            Call(window, "AddImageElement", asset, element, image);
            var history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(document.Assets.Count == 0 && document.Pages[0].Elements.Count == 0,
                "Undoing image insertion left an unused asset behind.");
            history.Redo();
            Call(window, "SelectOnly", element.Id);
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(document.Assets.Count == 1 && document.Pages[0].Elements.Count == 2,
                "Image paste failed to reuse its embedded asset.");
            history.Undo();
            Assert(document.Assets.Count == 1 && document.Pages[0].Elements.Single().AssetId == asset.Id,
                "Undoing image paste removed a resource still in use.");
            document.Validate();
        }

        private static void MeasureEditorRefresh()
        {
            var document = BoardDocument.CreateNew();
            document.Pages.Clear();
            for (int p = 0; p < 100; p++)
            {
                var page = BoardPage.Create("Page " + p);
                for (int i = 0; i < 20; i++) page.Elements.Add(BoardElement.CreateText(i * 10, 20));
                for (int s = 0; s < 20; s++)
                {
                    var stroke = BoardStroke.Create("#FF202733", 3);
                    for (int i = 0; i < 100; i++) stroke.Points.Add(new BoardStrokePoint { X = i * 5, Y = s * 10 });
                    page.Strokes.Add(stroke);
                }
                document.Pages.Add(page);
            }
            var clock = Stopwatch.StartNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "benchmark")),
                () => MessageBoxResult.Cancel);
            long createMs = clock.ElapsedMilliseconds;
            clock.Restart();
            Call(window, "RenderAll");
            long refreshMs = clock.ElapsedMilliseconds;
            Set(window, "_isDirty", true);
            clock.Restart();
            Task pending = (Task)Call(window, "SaveRecoveryAsync");
            long snapshotMs = clock.ElapsedMilliseconds;
            WaitForTask(pending);
            Console.WriteLine("EDITOR BENCHMARK pages=100 objects=2000 inkPoints=200000 createMs=" + createMs +
                " refreshMs=" + refreshMs + " snapshotOnUiMs=" + snapshotMs + " recoveryTotalMs=" + clock.ElapsedMilliseconds + " privateMemoryMB=" +
                Process.GetCurrentProcess().PrivateMemorySize64 / (1024 * 1024) + " (hidden window, excludes display layout)");
        }

        private static byte[] ExportPixels(MainWindow window)
        {
            var bitmap = (RenderTargetBitmap)Call(window, "RenderCurrentPageBitmap");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                stream.Position = 0;
                BitmapFrame frame = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad).Frames[0];
                int stride = (frame.PixelWidth * frame.Format.BitsPerPixel + 7) / 8;
                var pixels = new byte[stride * frame.PixelHeight];
                frame.CopyPixels(pixels, stride, 0);
                return pixels;
            }
        }

        private static void WaitForRecovery(MainWindow window)
        {
            WaitForTask((Task)Call(window, "SaveRecoveryAsync"));
        }

        private static void WaitForTask(Task task)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            var clock = Stopwatch.StartNew();
            timer.Tick += (sender, args) =>
            {
                if (task.IsCompleted || clock.ElapsedMilliseconds > 15000) frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
            Assert(task.IsCompleted, "Background recovery timed out.");
            task.GetAwaiter().GetResult();
        }

        private static void SharedActivityDragDropDispatchesOnlyClassroomCards()
        {
            object received = null;
            var payload = new object();
            var valid = new DataObject(ClassroomActivityDragDrop.DataFormat, payload);
            var unrelated = new DataObject("Unrelated.Payload", payload);
            Assert(ClassroomActivityDragDrop.DispatchDrop(valid, value => received = value) &&
                ReferenceEquals(received, payload), "Shared drag/drop did not dispatch its classroom card payload.");
            Assert(!ClassroomActivityDragDrop.DispatchDrop(unrelated, value => received = value) &&
                ReferenceEquals(received, payload), "Shared drag/drop accepted or replaced an unrelated payload.");
            var target = new Button();
            ClassroomActivityDragDrop.EnableTarget(target, value => received = value);
            var ctor = typeof(DragEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
            var drop = (DragEventArgs)ctor.Invoke(new object[]
                { valid, DragDropKeyStates.None, DragDropEffects.Move, target, new Point(0, 0) });
            drop.RoutedEvent = UIElement.DropEvent;
            target.RaiseEvent(drop);
            Assert(ReferenceEquals(received, payload), "A WPF drop event did not reach the shared placement handler.");
        }

        private static void MatchActivitySelectionDoesNotRevealAnswers()
        {
            var activity = new BoardMatchActivity
            {
                Theme = 2,
                ShowTime = false,
                Pairs = new List<BoardMatchPair>
                {
                    new BoardMatchPair { Id = "one", Prompt = "1 + 1", Answer = "2" },
                    new BoardMatchPair { Id = "two", Prompt = "2 + 2", Answer = "4" }
                }
            };
            var document = BoardDocument.CreateNew("课堂活动回归");
            document.Pages[0].MatchActivity = activity;
            string path = Path.Combine(_directory, "activity.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            BoardMatchActivity savedMatch = store.Open(path).Pages[0].MatchActivity;
            var editor = new MatchActivityEditorWindow(savedMatch);
            Assert(editor.Theme.SelectedIndex == 2 && editor.ShowTime.IsChecked == false,
                "The match editor did not restore shared theme and timer settings.");
            editor.Theme.SelectedIndex = 1;
            editor.ShowTime.IsChecked = true;
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => Call(editor, "Save_Click", null, new RoutedEventArgs())));
            Assert(editor.ShowDialog() == true && editor.ResultActivity.Theme == 1 && editor.ResultActivity.ShowTime,
                "The match editor did not save shared theme and timer settings.");
            document.Pages[0].MatchActivity = editor.ResultActivity;
            store.Save(path, document);
            savedMatch = store.Open(path).Pages[0].MatchActivity;
            Assert(savedMatch.Theme == 1 && savedMatch.ShowTime,
                "The match theme and timer settings did not survive save/reopen.");
            var window = new MatchActivityWindow(savedMatch);
            try
            {
                var prompts = Get<Dictionary<string, Button>>(window, "_promptButtons");
                var answers = Get<Dictionary<string, Button>>(window, "_answerButtons");
                var session = Get<MatchActivitySession>(window, "_session");
                Assert(((Border)window.FindName("HeaderPanel")).Background is SolidColorBrush &&
                    ((TextBlock)window.FindName("ClockText")).Visibility == Visibility.Visible &&
                    prompts.Values.All(button => button.AllowDrop) && answers.Values.All(button => button.AllowDrop),
                    "Match activity did not apply the shared theme, timer, and drop targets.");
                prompts["one"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(answers.Values.All(button => ((SolidColorBrush)button.Background).Color == Colors.White),
                    "Selecting a prompt revealed its corresponding answer.");
                answers["two"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(session.CompletedPairCount == 0 && prompts.Values.All(button => button.IsEnabled),
                    "A wrong answer changed the completion count or disabled a prompt.");
                Assert(prompts.Values.All(button => ((SolidColorBrush)button.Background).Color == Colors.White),
                    "A wrong answer revealed its corresponding prompt.");
                var promptDrag = new MatchActivityWindow.MatchCardDrag("one", true);
                Call(window, "HandleCardDrop", "one", false, promptDrag);
                Assert(session.CompletedPairCount == 1 && session.Score == 1 &&
                    !prompts["one"].IsEnabled && !answers["one"].IsEnabled,
                    "Dragging a prompt onto its matching answer did not score and disable the pair.");
                var answerDrag = new MatchActivityWindow.MatchCardDrag("two", false);
                Call(window, "HandleCardDrop", "two", true, answerDrag);
                Assert(session.CompletedPairCount == 2 && session.Score == 2, "Dragging an answer onto its prompt did not complete the activity.");
                Call(window, "Restart_Click", null, new RoutedEventArgs());
                Assert(session.CompletedPairCount == 0 &&
                    Get<Dictionary<string, Button>>(window, "_promptButtons").Values.All(button => button.IsEnabled),
                    "Restart did not restore all cards.");
                BoardMatchActivity afterPlay = store.Open(path).Pages[0].MatchActivity;
                Assert(afterPlay.Pairs.Count == 2 && afterPlay.Theme == 1 && afterPlay.ShowTime &&
                    afterPlay.Pairs[0].Id == "one" && afterPlay.Pairs[1].Id == "two",
                    "Playing or restarting the activity changed its saved configuration.");
            }
            finally { window.Close(); }
        }

        private static void ChoiceActivityRunsFeedbackAcrossQuestions()
        {
            BoardChoiceActivity activity = new BoardChoiceActivity
            {
                Theme = 3,
                ShowTime = true,
                Questions = new List<BoardChoiceQuestion>
                {
                    new BoardChoiceQuestion
                    {
                        Id = "question-1",
                        Prompt = "第一题",
                        Options = new List<BoardChoiceOption>
                        {
                            new BoardChoiceOption { Id = "first-correct", Text = "正确" },
                            new BoardChoiceOption { Id = "first-wrong", Text = "错误" }
                        },
                        CorrectOptionId = "first-correct"
                    },
                    new BoardChoiceQuestion
                    {
                        Id = "question-2",
                        Prompt = "第二题",
                        Options = new List<BoardChoiceOption>
                        {
                            new BoardChoiceOption { Id = "second-correct", Text = "正确" },
                            new BoardChoiceOption { Id = "second-wrong", Text = "错误" }
                        },
                        CorrectOptionId = "second-correct"
                    }
                }
            };
            var choiceDocument = BoardDocument.CreateNew("选择题活动设置回归");
            choiceDocument.Pages[0].ChoiceActivity = activity;
            string choicePath = Path.Combine(_directory, "choice-activity.wboard");
            var choiceStore = new BoardDocumentStore();
            choiceStore.Save(choicePath, choiceDocument);
            var choiceEditor = new ChoiceActivityEditorWindow(choiceStore.Open(choicePath).Pages[0].ChoiceActivity);
            Assert(choiceEditor.Theme.SelectedIndex == 3 && choiceEditor.ShowTime.IsChecked == true,
                "The choice editor did not restore shared theme and timer settings.");
            choiceEditor.Theme.SelectedIndex = 2;
            choiceEditor.ShowTime.IsChecked = false;
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => Call(choiceEditor, "Save_Click", null, new RoutedEventArgs())));
            Assert(choiceEditor.ShowDialog() == true && choiceEditor.ResultActivity.Theme == 2 && !choiceEditor.ResultActivity.ShowTime,
                "The choice editor did not save shared theme and timer settings.");
            choiceDocument.Pages[0].ChoiceActivity = choiceEditor.ResultActivity;
            choiceStore.Save(choicePath, choiceDocument);
            activity = choiceStore.Open(choicePath).Pages[0].ChoiceActivity;
            var window = new ChoiceActivityWindow(activity);
            StackPanel options = (StackPanel)window.FindName("OptionsPanel");
            TextBlock feedback = (TextBlock)window.FindName("FeedbackText");
            TextBlock progress = (TextBlock)window.FindName("ProgressText");
            Button next = (Button)window.FindName("NextButton");
            var editor = new ChoiceActivityEditorWindow(activity);
            Assert(((StackPanel)editor.FindName("QuestionsPanel")).Children.Count == 2 &&
                ((TextBlock)window.FindName("ClockText")).Visibility == Visibility.Collapsed &&
                window.FindName("HeaderPanel") is Border,
                "The choice activity did not restore questions and apply shared theme/timer settings.");
            editor.Close();

            try
            {
                Call(window, "ChooseOption", "first-wrong");
                Assert(feedback.Text.Contains("正确") && next.IsEnabled && options.Children.Cast<Button>().All(button => !button.IsEnabled),
                    "An incorrect choice did not reveal the answer and advance state.");
                Call(window, "Next_Click", null, new RoutedEventArgs());
                Assert(progress.Text == "第 2 / 2 题" && ((TextBlock)window.FindName("QuestionText")).Text == "第二题" &&
                    ((TextBlock)window.FindName("ScoreText")).Text == "答对 0 / 2 题",
                    "The choice activity did not advance with shared score state.");
                Call(window, "ChooseOption", "second-correct");
                Call(window, "Next_Click", null, new RoutedEventArgs());
                Assert(progress.Text == "活动已完成" && ((TextBlock)window.FindName("QuestionText")).Text == "本次答对 1 / 2 题",
                    "The choice activity did not report its final score.");
                Call(window, "Restart_Click", null, new RoutedEventArgs());
                Assert(progress.Text == "第 1 / 2 题" && next.IsEnabled == false && feedback.Text.Length == 0 &&
                    ((TextBlock)window.FindName("ScoreText")).Text == "答对 0 / 2 题",
                    "Restarting the choice activity did not reset question state, score, and feedback.");
                BoardChoiceActivity afterPlay = choiceStore.Open(choicePath).Pages[0].ChoiceActivity;
                Assert(afterPlay.Theme == 2 && !afterPlay.ShowTime && afterPlay.Questions.Count == 2 &&
                    afterPlay.Questions[0].CorrectOptionId == "first-correct",
                    "Playing or restarting the choice activity changed its saved configuration.");
            }
            finally
            {
                window.Close();
            }
        }

        private static void MindMapsAndSubjectToolsAreGroupedAndUndoable()
        {
            var document = BoardDocument.CreateNew();
            var window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "diagram-tools")),
                () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");

            Call(window, "AddMindMap_Click", null, new RoutedEventArgs());
            BoardElement[] mindMap = document.Pages[0].Elements.ToArray();
            Assert(mindMap.Length == 9 && mindMap.Count(element => element.Type == BoardElementType.Arrow) == 4 &&
                mindMap.Count(element => element.Type == BoardElementType.Text) == 5 &&
                mindMap.Select(element => element.GroupId).Distinct().Count() == 1 &&
                mindMap.All(element => !string.IsNullOrWhiteSpace(element.GroupId)),
                "The mind map did not create a grouped center, branches, and connectors.");
            Assert(mindMap.Where(element => element.Type == BoardElementType.Text)
                    .All(element => element.FillColor != "#00FFFFFF"),
                "Mind-map topic nodes do not carry their editable card fill.");
            history.Undo();
            Assert(document.Pages[0].Elements.Count == 0, "Undo did not remove the whole mind map.");
            history.Redo();
            Assert(document.Pages[0].Elements.Count == 9, "Redo did not restore the whole mind map.");

            document.Pages[0].Elements.Clear();
            history.Clear();
            Call(window, "AddCoordinateGrid_Click", null, new RoutedEventArgs());
            BoardElement[] coordinateGrid = document.Pages[0].Elements.ToArray();
            Assert(coordinateGrid.Length >= 35 && coordinateGrid.Any(element => element.Type == BoardElementType.Arrow) &&
                coordinateGrid.Any(element => element.Content == "x") && coordinateGrid.Any(element => element.Content == "y") &&
                coordinateGrid.Select(element => element.GroupId).Distinct().Count() == 1,
                "The coordinate-grid subject tool did not insert a cohesive, labeled grouped diagram.");
            history.Undo();
            Assert(document.Pages[0].Elements.Count == 0, "Undo did not remove the coordinate grid as one action.");

            Call(window, "AddNumberLine_Click", null, new RoutedEventArgs());
            BoardElement[] numberLine = document.Pages[0].Elements.ToArray();
            Assert(numberLine.Length == 23 && numberLine.Any(element => element.Type == BoardElementType.Arrow) &&
                numberLine.Any(element => element.Content == "-5") && numberLine.Any(element => element.Content == "5") &&
                numberLine.Select(element => element.GroupId).Distinct().Count() == 1,
                "The number-line subject tool did not insert grouped integer ticks and labels.");
        }

        private static void StraightLinesAndArrowsFollowDraggedEndpoints()
        {
            var document = BoardDocument.CreateNew();
            var window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "line-tools")),
                () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");

            Call(window, "AddLine_Click", null, new RoutedEventArgs());
            Call(window, "StartLineGesture", new Point(110, 90), false);
            Call(window, "UpdateLineGesture", new Point(410, 260));
            Call(window, "FinishLineGesture");
            BoardElement line = document.Pages[0].Elements.Single();
            Assert(line.Type == BoardElementType.Line && line.Left == 110 && line.Top == 90 &&
                line.Width == 300 && line.Height == 170 && line.LineStartX == 0 && line.LineStartY == 0 &&
                line.LineEndX == 1 && line.LineEndY == 1 && line.StrokeThickness == 2,
                "Dragging a straight line did not persist the pointer endpoints.");
            history.Undo();
            Assert(document.Pages[0].Elements.Count == 0, "Undo did not remove a drawn straight line.");
            history.Redo();
            Assert(document.Pages[0].Elements.Single().LineEndY == 1,
                "Redo did not restore the drawn line direction.");

            Call(window, "AddArrow_Click", null, new RoutedEventArgs());
            Call(window, "StartLineGesture", new Point(430, 350), false);
            Call(window, "UpdateLineGesture", new Point(190, 150));
            Call(window, "FinishLineGesture");
            BoardElement arrow = document.Pages[0].Elements.Last();
            Assert(arrow.Type == BoardElementType.Arrow && arrow.LineStartX == 1 && arrow.LineStartY == 1 &&
                arrow.LineEndX == 0 && arrow.LineEndY == 0 && arrow.StrokeThickness == 2,
                "Dragging an arrow did not preserve its reverse/up-left direction.");
            Type geometryBuilder = typeof(MainWindow).Assembly.GetType("Whiteboard.App.BoardLineGeometryBuilder");
            MethodInfo getArrowHead = geometryBuilder.GetMethod("GetArrowHead",
                new[] { typeof(Point), typeof(Point), typeof(double) });
            PointCollection arrowHead = (PointCollection)getArrowHead.Invoke(null,
                new object[] { new Point(0, 0), new Point(100, 0), 1.0 });
            Assert(Math.Abs(arrowHead.Max(point => point.X) - arrowHead.Min(point => point.X) - 12) < 0.001,
                "The default arrowhead is larger than the matched reference size.");
            Point tip = (Point)geometryBuilder.GetMethod("GetEnd").Invoke(null,
                new object[] { arrow, arrow.Width, arrow.Height });
            Assert(Math.Abs(tip.X) < 0.001 && Math.Abs(tip.Y) < 0.001,
                "The arrowhead endpoint does not match the dragged destination.");

            Call(window, "SelectOnly", arrow.Id);
            Call(window, "UpdateSelectionPanel");
            ComboBox dashCombo = Get<ComboBox>(window, "ElementLineDashCombo");
            dashCombo.SelectedItem = dashCombo.Items.OfType<ComboBoxItem>()
                .Single(item => (string)item.Tag == "Dotted");
            Assert(arrow.LineDashStyle == BoardLineDashStyle.Dotted,
                "The line properties panel did not apply the dotted style.");
            history.Undo();
            Assert(arrow.LineDashStyle == BoardLineDashStyle.Solid,
                "Undo did not restore the previous line style.");
            history.Redo();
            dashCombo.SelectedItem = dashCombo.Items.OfType<ComboBoxItem>()
                .Single(item => (string)item.Tag == "DashDot");
            Assert(arrow.LineDashStyle == BoardLineDashStyle.DashDot,
                "The line properties panel did not apply the dash-dot style.");
            history.Undo();
            Assert(arrow.LineDashStyle == BoardLineDashStyle.Dotted,
                "Undo did not restore the dotted line style.");
            history.Redo();

            ComboBox startHeadCombo = Get<ComboBox>(window, "ElementLineStartHeadCombo");
            startHeadCombo.SelectedItem = startHeadCombo.Items.OfType<ComboBoxItem>()
                .Single(item => (string)item.Tag == "Open");
            ComboBox endHeadCombo = Get<ComboBox>(window, "ElementLineEndHeadCombo");
            endHeadCombo.SelectedItem = endHeadCombo.Items.OfType<ComboBoxItem>()
                .Single(item => (string)item.Tag == "None");
            Assert(arrow.LineStartHead == BoardLineHeadStyle.Open &&
                arrow.LineEndHead == BoardLineHeadStyle.None,
                "The line properties panel did not apply endpoint arrowhead styles.");

            startHeadCombo.SelectedItem = startHeadCombo.Items.OfType<ComboBoxItem>()
                .Single(item => (string)item.Tag == "Diamond");
            Assert(arrow.LineStartHead == BoardLineHeadStyle.Diamond,
                "The line properties panel did not apply a diamond arrowhead.");

            MethodInfo createLineDrawing = typeof(MainWindow).GetMethod("CreateLineDrawing",
                BindingFlags.Static | BindingFlags.NonPublic);
            var drawing = (Canvas)createLineDrawing.Invoke(null, new object[] { arrow, 1.0 });
            System.Windows.Shapes.Line shaft = drawing.Children.OfType<System.Windows.Shapes.Line>().Single();
            List<System.Windows.Shapes.Path> heads = drawing.Children.OfType<System.Windows.Shapes.Path>().ToList();
            Assert(shaft.StrokeDashArray != null && shaft.StrokeDashArray.Count == 4 && heads.Count == 1 &&
                heads[0].Data.GetArea() > 0,
                "The line renderer did not draw a dash-dot shaft with a filled diamond head.");

            startHeadCombo.SelectedItem = startHeadCombo.Items.OfType<ComboBoxItem>()
                .Single(item => (string)item.Tag == "Oval");
            drawing = (Canvas)createLineDrawing.Invoke(null, new object[] { arrow, 1.0 });
            System.Windows.Shapes.Path ovalHead = drawing.Children.OfType<System.Windows.Shapes.Path>().Single();
            Assert(arrow.LineStartHead == BoardLineHeadStyle.Oval && ovalHead.Data.GetArea() > 0,
                "The line renderer did not draw a filled oval arrowhead.");

            Type thumbnailRenderer = typeof(MainWindow).Assembly.GetType("Whiteboard.App.CoursewareThumbnailRenderer");
            MethodInfo renderThumbnail = thumbnailRenderer.GetMethod("Render", new[]
            {
                typeof(BoardDocument), typeof(BoardPage), typeof(int), typeof(int)
            });
            var thumbnail = (ImageSource)renderThumbnail.Invoke(null,
                new object[] { document, document.Pages[0], 256, 144 });
            Assert(thumbnail != null && thumbnail.Width > 0 && thumbnail.Height > 0,
                "The courseware thumbnail renderer failed on line styles.");
        }

        private static void CompactLayoutAndTeachingToolbarRemainUsable()
        {
            MainWindow window = CreateWindow(BoardDocument.CreateNew(),
                new RecoveryStore(Path.Combine(_directory, "compact-layout")), () => MessageBoxResult.Cancel);
            window.Width = 1092;
            window.Height = 580;
            window.Measure(new Size(1092, 580));
            window.Arrange(new Rect(0, 0, 1092, 580));
            Call(window, "UpdateEditorLayout");
            var root = (Grid)window.FindName("RootLayoutGrid");
            root.Measure(new Size(1076, 540));
            root.Arrange(new Rect(0, 0, 1076, 540));
            var tools = (ScrollViewer)window.FindName("AuthoringToolsScrollViewer");
            Assert(Grid.GetRow(tools) == 1 && tools.ViewportWidth >= tools.ExtentWidth - 1,
                "Compact editing layout clips authoring tools.");
            Call(window, "EnterTeachingMode");
            var toolbar = (Border)window.FindName("TeachingToolbar");
            var restore = (Button)window.FindName("RestoreTeachingToolbarButton");
            var boardLayout = (Grid)window.FindName("BoardLayoutGrid");
            Assert(Grid.GetRow(toolbar) == 1 && boardLayout.RowDefinitions[1].Height.IsAuto,
                "Teaching toolbar covers the bottom of the fitted page.");
            Call(window, "ToggleTeachingToolbar_Click", null, new RoutedEventArgs());
            Assert(toolbar.Visibility == Visibility.Collapsed && restore.Visibility == Visibility.Visible,
                "Collapsed teaching toolbar has no restore control.");
            restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(toolbar.Visibility == Visibility.Visible && restore.Visibility == Visibility.Collapsed,
                "Teaching toolbar cannot be restored.");
            Call(window, "ExitTeachingMode");
            Assert(restore.Visibility == Visibility.Collapsed, "Restore control leaked into editing mode.");
            var zoom = (Border)window.FindName("ZoomControlsPanel");
            Assert(zoom.Visibility == Visibility.Visible, "Exiting teaching hid the editor zoom controls.");
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Assert(!((System.Windows.Controls.Canvas)window.FindName("BoardCanvas")).IsHitTestVisible,
                "Preview canvas accepts editing input.");
            Call(window, "ExitTeachingMode");
            Assert(zoom.Visibility == Visibility.Visible, "Exiting preview hid the editor zoom controls.");
            Assert(((System.Windows.Controls.Canvas)window.FindName("BoardCanvas")).IsHitTestVisible,
                "Exiting preview did not restore editing input.");
            var sizing = typeof(MainWindow).Assembly.GetType("Whiteboard.App.WindowSizing");
            sizing.GetMethod("FitToWorkArea").Invoke(null,
                new object[] { window, new Rect(0, 0, 1092, 580) });
            Assert(window.Width <= 1092 && window.Height <= 580 && window.MinHeight <= 580,
                "Window sizing exceeds a small desktop work area.");
        }

        private static void PronunciationSettingsStoreEncryptsAndRoundTrips()
        {
            string settingsFile = Path.Combine(_directory, "pronunciation-api-test.json");
            var store = new PronunciationApiSettingsStore(settingsFile);
            string secretKey = "azure-test-secret-key-987654321";
            bool changedRaised = false;
            store.SettingsChanged += (s, e) => changedRaised = true;

            var saved = new ClassroomAi.Core.Feedback.AzurePronunciationOptions(
                enabled: true,
                region: "eastasia",
                subscriptionKey: secretKey,
                language: "en-US",
                timeout: TimeSpan.FromSeconds(12));
            store.Save(saved);

            Assert(changedRaised, "PronunciationApiSettingsStore did not raise SettingsChanged.");
            Assert(File.Exists(settingsFile), "Pronunciation settings file was not written.");
            string rawJson = File.ReadAllText(settingsFile, Encoding.UTF8);
            Assert(!rawJson.Contains(secretKey), "Azure subscription key must not be persisted in plaintext.");

            var reloadedStore = new PronunciationApiSettingsStore(settingsFile);
            ClassroomAi.Core.Feedback.AzurePronunciationOptions loaded = reloadedStore.Load();
            Assert(loaded.Enabled && loaded.IsConfigured, "Reloaded Azure pronunciation options should be enabled.");
            Assert(loaded.Region == "eastasia", "Reloaded Azure region mismatch.");
            Assert(loaded.SubscriptionKey == secretKey, "DPAPI decrypted Azure subscription key mismatch.");
            Assert(Math.Abs(loaded.Timeout.TotalSeconds - 12.0) < 0.01, "Reloaded Azure timeout mismatch.");
        }

        private static void DetachCanvasForRendering(MainWindow window)
        {
            ((Panel)window.BoardCanvas.Parent).Children.Remove(window.BoardCanvas);
        }

        private static object Call(object window, string name, params object[] args)
        {
            return window.GetType().GetMethod(name, PrivateInstance).Invoke(window, args);
        }

        private static T Get<T>(object window, string name)
        {
            return (T)window.GetType().GetField(name, PrivateInstance).GetValue(window);
        }

        private static void Set(MainWindow window, string name, object value)
        {
            typeof(MainWindow).GetField(name, PrivateInstance).SetValue(window, value);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

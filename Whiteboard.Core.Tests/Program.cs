using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--save-child")
            {
                var document = BoardDocument.CreateNew("interrupted write");
                var bytes = new byte[16 * 1024 * 1024];
                new Random(42).NextBytes(bytes);
                document.Assets.Add(new BoardAsset
                {
                    Id = "large-test-asset", FileName = "test.png", ContentType = "image/png", Data = bytes
                });
                new BoardDocumentStore().Save(args[1], document);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--recovery-child")
            {
                using (var recovery = new RecoveryStore(args[1]))
                {
                    recovery.Save(BoardDocument.CreateNew("interrupted session"));
                    Console.WriteLine(recovery.RecoveryPath);
                    Console.Out.Flush();
                    Console.ReadLine();
                }
                return 0;
            }
            try
            {
                DocumentPackageRoundTripsAllPagesAndElements();
                AnimationSettingsRoundTripAndValidate();
                FormulaStructuresValidateAndRoundTrip();
                FunctionGraphExpressionsValidateAndRoundTrip();
                DynamicGeometryConstraintsMeasureAndRoundTrip();
                SolidGeometrySettingsValidateAndRoundTrip();
                BoardChartsConvertValidateAndRoundTrip();
                PoemPracticeValidatesAndRoundTrips();
                EnglishPracticeValidatesAndRoundTrips();
                ChemicalEquationsParseAndFormatSubscripts();
                ClassroomExercisesRoundTripAndValidate();
                ClassroomExercisesRoundTripAndValidate();
                PictureSettingsValidation();
                EmbeddedMediaSurvivesSaveAndRecovery();
                MediaLimitsAndLazyIntegrityChecks();
                PowerPointInheritsPlaceholderGeometryAndReportsFallbacks();
                PowerPointFlattensGroupsIntoEditableObjects();
                PowerPointImportsCommonPresetAndFreeformShapes();
                PowerPointUsesThemeLinkedToEachMaster();
                PowerPointImportsShapeGradients();
                PowerPointImportsMotionAndPropertyAnimations();
                PowerPointImportPreservesPagesAndSupportedObjects();
                PowerPointOffice2024FixtureImportsAndRoundTrips();
                PowerPointImportsLinkedAudioAndVideo();
                PowerPointImportsOfficeMathFormula();
                StrokePressureRoundTripsAndLegacyInkKeepsItsWidth();
                LineEndpointsRoundTripAndLegacySchemaMigrates();
                LegacyPackageOpensWithoutAssetMetadata();
                SchemaTwoPackagesMigrateWithoutLosingActivities();
                SchemaThreePackagesMigrateWithoutLosingBackgroundsOrActivities();
                SchemaFourTextOpensWithDefaultFormatting();
                SchemaFiveTextRetainsWholeObjectStyles();
                RichTextPackagesPreserveFormattingAndRejectInvalidRuns();
                LegacyFileOperationsPreserveSchemaAndPayload();
                CoursewareFileOperationsRenameAndDuplicateSafely();
                SavingReplacesAnExistingPackage();
                OversizedJsonIsRejectedBeforeReplacingDocuments();
                CroppedInkRoundTripsWithoutLosingPoints();
                RecoverySnapshotsRoundTripAndDelete();
                RecoverySessionsAreIsolatedAndClaimedExclusively();
                KilledProcessLeavesRecoverableSnapshot();
                FailedSavePreservesTheExistingPackage();
                ReadOnlyFilePreservesTheExistingPackage();
                UnwritableDirectoryPreservesDocumentsAndRecovery();
                InterruptedWritePreservesTheLastCompletePackage();
                CapacityRejectionRollsBackWithoutChangingHistory();
                RollingLogWritesAndRotatesWithinRetentionLimit();
                RecentDocumentsAreDeduplicatedAndBounded();
                DocumentValidationRejectsInvalidData();
                RasterPdfWriterProducesMultiplePagesWithValidCrossReferences();
                RasterPdfWriterRejectsInvalidPagesAndPreservesExistingOutput();
                MatchActivitySessionTracksMatchesAndReplay();
                ChoiceActivitiesRoundTripAndValidateAnswers();
                HistoryScopesProtectEarlierChanges();
                CommandHistorySupportsUndoRedoAndBranching();
                ElementLayerOrderingSupportsUndoRedo();
                ElementLayoutAlignsAndDistributesObjects();
                RunCodeReviewRegressionTests();
                if (args.Contains("--benchmark")) MeasureLargeDocumentRoundTrip();
                Console.WriteLine("All core verification checks passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
        }

        private static void DocumentPackageRoundTripsAllPagesAndElements()
        {
            string path = NewTemporaryPath();
            try
            {
                var original = BoardDocument.CreateNew("单元测试课件");
                original.CanvasWidth = 1024;
                original.CanvasHeight = 768;
                Assert(BoardElement.CreateShape(BoardElementType.Line, 0, 0).StrokeThickness == 2 &&
                    BoardElement.CreateShape(BoardElementType.Arrow, 0, 0).StrokeThickness == 2,
                    "New straight lines and arrows do not use the matched default width.");
                var groupedText = BoardElement.CreateText(40, 50);
                groupedText.GroupId = "group-a";
                groupedText.FontFamily = "Arial";
                groupedText.IsBold = true;
                groupedText.IsItalic = true;
                original.Pages[0].Elements.Add(groupedText);
                var lockedEllipse = BoardElement.CreateShape(BoardElementType.Ellipse, 200, 120);
                lockedEllipse.IsLocked = true;
                lockedEllipse.GroupId = "group-a";
                original.Pages[0].Elements.Add(lockedEllipse);
                original.Pages[0].Elements.Add(BoardElement.CreateTable(100, 160));
                var line = BoardElement.CreateShape(BoardElementType.Line, 320, 180);
                line.StrokeThickness = 5;
                line.FillColor = "#FF2878D0";
                original.Pages[0].Elements.Add(line);
                var arrow = BoardElement.CreateShape(BoardElementType.Arrow, 420, 180);
                arrow.StrokeThickness = 8;
                original.Pages[0].Elements.Add(arrow);
                var stroke = BoardStroke.Create("#FF202733", 3);
                stroke.Points.Add(new BoardStrokePoint { X = 24, Y = 32 });
                stroke.Points.Add(new BoardStrokePoint { X = 80, Y = 96 });
                original.Pages[0].Strokes.Add(stroke);
                var imageAsset = new BoardAsset
                {
                    Id = Guid.NewGuid().ToString("N"),
                    FileName = "pixel.png",
                    ContentType = "image/png",
                    Data = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5qU1cAAAAASUVORK5CYII=")
                };
                original.Assets.Add(imageAsset);
                original.Pages[0].BackgroundAssetId = imageAsset.Id;
                original.Pages[0].Elements.Add(BoardElement.CreateImage(imageAsset.Id, 280, 80, 32, 32));
                var secondPage = BoardPage.Create("页面 2");
                secondPage.Elements.Add(BoardElement.CreateShape(BoardElementType.Rectangle, 300, 200));
                original.Pages.Add(secondPage);
                original.Pages[0].MatchActivity = new BoardMatchActivity
                {
                    Pairs = new List<BoardMatchPair>
                    {
                        new BoardMatchPair { Id = "pair-1", Prompt = "太阳", Answer = "恒星" },
                        new BoardMatchPair { Id = "pair-2", Prompt = "地球", Answer = "行星" }
                    }
                };

                var store = new BoardDocumentStore();
                store.Save(path, original);
                var loaded = store.Open(path);
                BoardDocumentSummary summary = store.ReadSummary(path);
                BoardDocumentPreview preview = store.ReadPreview(path);

                Assert(loaded.Id == original.Id, "Document ID did not round-trip.");
                Assert(loaded.Title == original.Title, "Document title did not round-trip.");
                Assert(loaded.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                    "The current document schema version did not round-trip.");
                Assert(loaded.CanvasWidth == 1024 && loaded.CanvasHeight == 768,
                    "Document canvas dimensions did not round-trip.");
                Assert(loaded.Pages.Count == 2, "Page order/count did not round-trip.");
                Assert(summary.Title == original.Title && summary.PageCount == 2 &&
                       summary.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                    "Reading document summary metadata did not return its title, page count, and version.");
                Assert(preview.CanvasWidth == 1024 && preview.CanvasHeight == 768 && preview.PageCount == 2,
                    "Reading document preview metadata did not preserve canvas dimensions or total page count.");
                Assert(preview.FirstPage.Id == original.Pages[0].Id && preview.FirstPage.Elements.Count == 6 &&
                       preview.FirstPage.BackgroundAssetId == imageAsset.Id &&
                       preview.FirstPage.Elements[5].AssetId == imageAsset.Id &&
                       preview.Assets.Count == 1 && preview.Assets[0].Id == imageAsset.Id &&
                       preview.Assets[0].Data.SequenceEqual(imageAsset.Data),
                    "Reading the first-page preview did not preserve its objects, background, and referenced image.");
                Assert(loaded.Pages[0].Elements.Count == 6, "First page elements did not round-trip.");
                Assert(loaded.Pages[0].Elements[0].FontFamily == "Arial" &&
                    loaded.Pages[0].Elements[0].IsBold && loaded.Pages[0].Elements[0].IsItalic &&
                    preview.FirstPage.Elements[0].FontFamily == "Arial" &&
                    preview.FirstPage.Elements[0].IsBold && preview.FirstPage.Elements[0].IsItalic,
                    "Text formatting was lost by saving or reading the home preview.");
                Assert(loaded.Pages[0].Elements[1].Type == BoardElementType.Ellipse, "Element type did not round-trip.");
                Assert(loaded.Pages[0].Elements[1].IsLocked, "Element lock state did not round-trip.");
                Assert(loaded.Pages[0].Elements[0].GroupId == "group-a" &&
                       loaded.Pages[0].Elements[1].GroupId == "group-a", "Element group membership did not round-trip.");
                Assert(loaded.Pages[1].Elements[0].Left == 300, "Element position did not round-trip.");
                Assert(loaded.Pages[0].MatchActivity != null && loaded.Pages[0].MatchActivity.Pairs.Count == 2 &&
                       loaded.Pages[0].MatchActivity.Pairs[1].Prompt == "地球" &&
                       loaded.Pages[0].MatchActivity.Pairs[1].Answer == "行星",
                    "The classroom matching activity did not round-trip.");
                Assert(loaded.Assets.Count == 1, "Embedded image asset did not round-trip.");
                Assert(loaded.Assets[0].Id == imageAsset.Id && loaded.Assets[0].Data.SequenceEqual(imageAsset.Data),
                    "Embedded image bytes did not round-trip.");
                Assert(loaded.Pages[0].BackgroundAssetId == imageAsset.Id,
                    "The embedded page background reference did not round-trip.");
                Assert(loaded.Pages[0].Elements[5].AssetId == imageAsset.Id, "Image asset reference did not round-trip.");
                Assert(loaded.Pages[0].Elements[2].Type == BoardElementType.Table &&
                       loaded.Pages[0].Elements[2].Content == "标题 1|标题 2|标题 3\n内容|内容|内容\n内容|内容|内容",
                    "Table structure or cell content did not round-trip.");
                Assert(loaded.Pages[0].Elements[3].Type == BoardElementType.Line &&
                       loaded.Pages[0].Elements[3].StrokeThickness == 5 &&
                       loaded.Pages[0].Elements[3].FillColor == "#FF2878D0",
                    "Line type, color, or stroke thickness did not round-trip.");
                Assert(loaded.Pages[0].Elements[4].Type == BoardElementType.Arrow &&
                       loaded.Pages[0].Elements[4].StrokeThickness == 8,
                    "Arrow type or stroke thickness did not round-trip.");
                Assert(loaded.Pages[0].Strokes.Count == 1 && loaded.Pages[0].Strokes[0].Points.Count == 2,
                    "Page ink strokes did not round-trip.");
                Assert(loaded.Pages[0].Strokes[0].Points[1].X == 80 && loaded.Pages[0].Strokes[0].Color == "#FF202733",
                    "Ink stroke geometry or style did not round-trip.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void PowerPointInheritsPlaceholderGeometryAndReportsFallbacks()
        {
            string path = NewTemporaryPath();
            const string relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string ns = " xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' " +
                "xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main' xmlns:r='" + relationships + "'";
            string Rel(string type, string target, string id = "r1") =>
                $"<Relationship Id='{id}' Type='{relationships}/{type}' Target='{target}'/>";
            string Rels(string items) => "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>" + items + "</Relationships>";
            string Tree(string kind, string shapes) => $"<p:{kind}{ns}><p:cSld><p:spTree>{shapes}</p:spTree></p:cSld></p:{kind}>";
            string Shape(string placeholder, string transform, string text, string style = "") =>
                $"<p:sp><p:nvSpPr><p:cNvSpPr txBox='1'/><p:nvPr>{placeholder}</p:nvPr></p:nvSpPr>" +
                $"<p:spPr>{transform}</p:spPr><p:txBody><a:p><a:r><a:rPr {style}/><a:t>{text}</a:t></a:r></a:p></p:txBody></p:sp>";
            string ShapeWithDefaults(string placeholder, string transform, string text, string style) =>
                $"<p:sp><p:nvSpPr><p:cNvSpPr txBox='1'/><p:nvPr>{placeholder}</p:nvPr></p:nvSpPr>" +
                $"<p:spPr>{transform}</p:spPr><p:txBody><a:p><a:pPr><a:defRPr {style}/></a:pPr>" +
                $"<a:r><a:rPr/><a:t>{text}</a:t></a:r></a:p></p:txBody></p:sp>";
            const string bounds = "<a:xfrm rot='1800000'><a:off x='300' y='600'/><a:ext cx='4800' cy='2400'/></a:xfrm>";
            try
            {
                using (var file = File.Create(path))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "ppt/presentation.xml", $"<p:presentation{ns}><p:sldSz cx='9600' cy='5400'/>" +
                        "<p:sldIdLst><p:sldId r:id='r1'/><p:sldId r:id='r2'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels", Rels(Rel("slide", "slides/a.xml") + Rel("slide", "slides/b.xml", "r2")));
                    WriteEntry(archive, "ppt/slides/_rels/a.xml.rels", Rels(Rel("slideLayout", "../layouts/lesson.xml")));
                    WriteEntry(archive, "ppt/layouts/_rels/lesson.xml.rels", Rels(Rel("slideMaster", "../templates/base.xml")));
                    WriteEntry(archive, "ppt/templates/base.xml", Tree("sldMaster",
                        ShapeWithDefaults("<p:ph type='title'/>", bounds, "master prompt", "b='1' sz='2600'") +
                        Shape("<p:ph type='body' idx='4'/>", bounds, "body prompt")));
                    WriteEntry(archive, "ppt/layouts/lesson.xml", Tree("sldLayout",
                        Shape("<p:ph type='ctrTitle'/>", "", "title prompt") +
                        Shape("<p:ph idx='1'/>", "<a:xfrm><a:off x='800' y='1100'/></a:xfrm>", "layout prompt")));
                    WriteEntry(archive, "ppt/slides/a.xml", Tree("sld",
                        Shape("<p:ph type='title'/>", "", "标题", "u='dbl' strike='sngStrike'") +
                        Shape("<p:ph idx='1'/>", "<a:xfrm rot='0'><a:ext cx='6600' cy='900'/></a:xfrm>", "正文", "u='none' strike='noStrike'") +
                        Shape("", bounds, "独立文本框", "u='sng'")));
                    WriteEntry(archive, "ppt/slides/b.xml", Tree("sld",
                        Shape("<p:ph idx='2'/>", "", "保留文字") + Shape("<p:ph idx='3'/>", "", "第二段") + "<p:grpSp/>"));
                }
                var result = PowerPointImporter.Import(path);
                var elements = result.Document.Pages[0].Elements;
                var title = elements[0];
                var body = elements[1];
                Assert(elements.Count == 3 && title.Content == "标题" && title.Left == 30 && title.Top == 60 &&
                    title.Rotation == 30 && title.RichText.Paragraphs[0].Runs[0].Underline &&
                    title.RichText.Paragraphs[0].Runs[0].Strikethrough &&
                    title.RichText.Paragraphs[0].Runs[0].Bold &&
                    title.RichText.Paragraphs[0].Runs[0].FontSize == 26, "Master geometry or text defaults were lost.");
                Assert(body.Content == "正文" && body.Left == 80 && body.Top == 110 && body.Width == 660 &&
                    body.Rotation == 0 && !body.RichText.Paragraphs[0].Runs[0].Underline &&
                    !body.RichText.Paragraphs[0].Runs[0].Strikethrough, "Layout or slide override was ignored.");
                Assert(elements[2].Rotation == 30 && elements[2].RichText.Paragraphs[0].Runs[0].Underline,
                    "A standalone text box lost its rotation or underline.");
                var fallback = result.Document.Pages[1].Elements;
                Assert(fallback.Count == 2 && fallback[0].Content == "保留文字" && fallback[1].Top > fallback[0].Top &&
                    result.SkippedItemCount == 1 && result.SkippedItemPages.SequenceEqual(new[] { 2 }) &&
                    result.ApproximateLayoutPages.SequenceEqual(new[] { 2 }) &&
                    result.SkippedItemKinds.ContainsKey("grpSp") && result.SkippedItemKinds["grpSp"] == 1,
                    "Missing layout text or skipped-object diagnostics were lost.");
            }
            finally { DeleteIfExists(path); }
        }

        private static void PowerPointUsesThemeLinkedToEachMaster()
        {
            string path = NewTemporaryPath();
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            const string officeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
            string relationships = "<Relationships xmlns='" + packageRelationships + "'>";
            string Relationship(string type, string target, string id = "rId1") =>
                "<Relationship Id='" + id + "' Type='" + officeRelationships + "/" + type + "' Target='" + target + "'/>";
            string Slide() =>
                "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "'><p:cSld><p:spTree>" +
                "<p:nvGrpSpPr/><p:grpSpPr/><p:sp><p:nvSpPr><p:cNvPr id='1' name='Theme shape'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                "<p:spPr><a:xfrm><a:off x='100' y='100'/><a:ext cx='1000' cy='1000'/></a:xfrm>" +
                "<a:solidFill><a:schemeClr val='accent1'/></a:solidFill><a:prstGeom prst='rect'/></p:spPr></p:sp>" +
                "<p:sp><p:nvSpPr><p:cNvPr id='2' name='Theme font'/><p:cNvSpPr txBox='1'/><p:nvPr/></p:nvSpPr>" +
                "<p:spPr><a:xfrm><a:off x='1200' y='100'/><a:ext cx='2000' cy='800'/></a:xfrm></p:spPr>" +
                "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr sz='2400'><a:latin typeface='+mj-lt'/></a:rPr>" +
                "<a:t>Theme font</a:t></a:r></a:p></p:txBody></p:sp>" +
                "<p:sp><p:nvSpPr><p:cNvPr id='3' name='Theme gradient'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                "<p:spPr><a:xfrm><a:off x='3400' y='100'/><a:ext cx='1000' cy='1000'/></a:xfrm><a:gradFill><a:gsLst>" +
                "<a:gs pos='0'><a:schemeClr val='bg1'/></a:gs><a:gs pos='50000'><a:schemeClr val='accent1'/></a:gs>" +
                "<a:gs pos='100000'><a:schemeClr val='bg1'/></a:gs></a:gsLst><a:lin ang='0'/></a:gradFill>" +
                "<a:prstGeom prst='rect'/></p:spPr></p:sp></p:spTree></p:cSld></p:sld>";
            string Theme(string color, string majorLatin) =>
                "<a:theme xmlns:a='" + drawingNamespace + "'><a:themeElements><a:clrScheme name='test'>" +
                "<a:dk1><a:sysClr val='windowText' lastClr='000000'/></a:dk1>" +
                "<a:lt1><a:sysClr val='window' lastClr='FFFFFF'/></a:lt1>" +
                "<a:accent1><a:srgbClr val='" + color + "'/></a:accent1>" +
                "</a:clrScheme><a:fontScheme name='test'><a:majorFont><a:latin typeface='" + majorLatin + "'/>" +
                "<a:ea typeface=''/></a:majorFont><a:minorFont><a:latin typeface='Arial'/>" +
                "<a:ea typeface=''/></a:minorFont></a:fontScheme></a:themeElements></a:theme>";
            string EmptyPart(string root) =>
                "<p:" + root + " xmlns:p='" + presentationNamespace + "'><p:cSld><p:spTree>" +
                "<p:nvGrpSpPr/><p:grpSpPr/></p:spTree></p:cSld></p:" + root + ">";

            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='" + officeRelationships + "'>" +
                        "<p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/>" +
                        "<p:sldId id='2' r:id='rId2'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels", relationships +
                        Relationship("slide", "slides/one.xml") + Relationship("slide", "slides/two.xml", "rId2") + "</Relationships>");
                    WriteEntry(archive, "ppt/slides/one.xml", Slide());
                    WriteEntry(archive, "ppt/slides/two.xml", Slide());
                    WriteEntry(archive, "ppt/slides/_rels/one.xml.rels", relationships +
                        Relationship("slideLayout", "../layouts/one.xml") + "</Relationships>");
                    WriteEntry(archive, "ppt/slides/_rels/two.xml.rels", relationships +
                        Relationship("slideLayout", "../layouts/two.xml") + "</Relationships>");
                    WriteEntry(archive, "ppt/layouts/one.xml", EmptyPart("sldLayout"));
                    WriteEntry(archive, "ppt/layouts/two.xml", EmptyPart("sldLayout"));
                    WriteEntry(archive, "ppt/layouts/_rels/one.xml.rels", relationships +
                        Relationship("slideMaster", "../masters/one.xml") + "</Relationships>");
                    WriteEntry(archive, "ppt/layouts/_rels/two.xml.rels", relationships +
                        Relationship("slideMaster", "../masters/two.xml") + "</Relationships>");
                    WriteEntry(archive, "ppt/masters/one.xml", EmptyPart("sldMaster"));
                    WriteEntry(archive, "ppt/masters/two.xml", EmptyPart("sldMaster"));
                    WriteEntry(archive, "ppt/masters/_rels/one.xml.rels", relationships +
                        Relationship("theme", "../theme/one.xml") + "</Relationships>");
                    WriteEntry(archive, "ppt/masters/_rels/two.xml.rels", relationships +
                        Relationship("theme", "../theme/two.xml") + "</Relationships>");
                    WriteEntry(archive, "ppt/theme/one.xml", Theme("FF0000", "Arial"));
                    WriteEntry(archive, "ppt/theme/two.xml", Theme("0000FF", "Georgia"));
                }

                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardElement firstShape = result.Document.Pages[0].Elements.First(element => element.Type == BoardElementType.Rectangle);
                    BoardElement secondShape = result.Document.Pages[1].Elements.First(element => element.Type == BoardElementType.Rectangle);
                    BoardElement firstGradient = result.Document.Pages[0].Elements.Single(element => element.Appearance?.GradientStops != null);
                    BoardElement secondGradient = result.Document.Pages[1].Elements.Single(element => element.Appearance?.GradientStops != null);
                    BoardElement firstText = result.Document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Text);
                    BoardElement secondText = result.Document.Pages[1].Elements.Single(element => element.Type == BoardElementType.Text);
                    Assert(firstShape.FillColor == "#FFFF0000" && secondShape.FillColor == "#FF0000FF" &&
                        firstGradient.Appearance.GradientStops.Select(stop => stop.Color).SequenceEqual(new[] { "#FFFFFFFF", "#FFFF0000", "#FFFFFFFF" }) &&
                        secondGradient.Appearance.GradientStops.Select(stop => stop.Color).SequenceEqual(new[] { "#FFFFFFFF", "#FF0000FF", "#FFFFFFFF" }) &&
                        firstText.RichText.Paragraphs[0].Runs[0].FontFamily == "Arial" &&
                        secondText.RichText.Paragraphs[0].Runs[0].FontFamily == "Georgia",
                        "Theme colors or major fonts were not selected from each slide's linked master.");
                }
                finally
                {
                    result.Document.Dispose();
                }
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void PowerPointFlattensGroupsIntoEditableObjects()
        {
            string path = NewTemporaryPath();
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            const string officeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
            string rectangle(string id, string x, string y, string width, string height) =>
                "<p:sp><p:nvSpPr><p:cNvPr id='" + id + "' name='Grouped rectangle'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                "<p:spPr><a:xfrm><a:off x='" + x + "' y='" + y + "'/><a:ext cx='" + width + "' cy='" + height + "'/></a:xfrm>" +
                "<a:solidFill><a:srgbClr val='FF0000'/></a:solidFill><a:prstGeom prst='rect'/></p:spPr></p:sp>";
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='" + officeRelationships + "'><p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns='" + packageRelationships + "'><Relationship Id='rId1' Type='" + officeRelationships + "/slide' Target='slides/slide1.xml'/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide1.xml",
                        "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "'><p:cSld><p:spTree><p:nvGrpSpPr/><p:grpSpPr/>" +
                        "<p:grpSp><p:nvGrpSpPr><p:cNvPr id='10' name='Outer'/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>" +
                        "<p:grpSpPr><a:xfrm><a:off x='1000' y='2000'/><a:ext cx='2000' cy='1000'/><a:chOff x='100' y='100'/><a:chExt cx='1000' cy='500'/></a:xfrm></p:grpSpPr>" +
                        rectangle("11", "200", "150", "100", "50") +
                        "<p:grpSp><p:nvGrpSpPr><p:cNvPr id='12' name='Inner'/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>" +
                        "<p:grpSpPr><a:xfrm><a:off x='300' y='200'/><a:ext cx='400' cy='200'/><a:chOff x='0' y='0'/><a:chExt cx='200' cy='100'/></a:xfrm></p:grpSpPr>" +
                        rectangle("13", "20", "10", "20", "10") +
                        "</p:grpSp></p:grpSp></p:spTree></p:cSld>" +
                        "<p:timing><p:tnLst><p:par><p:cTn id='1' dur='indefinite'><p:childTnLst>" +
                        "<p:par><p:cTn id='2' dur='500'><p:stCondLst><p:cond evt='onClick' delay='0'/></p:stCondLst><p:childTnLst>" +
                        "<p:animEffect transition='in' filter='fade'><p:cBhvr><p:cTn id='3' dur='500'/><p:tgtEl><p:spTgt spid='10'/></p:tgtEl></p:cBhvr></p:animEffect>" +
                        "</p:childTnLst></p:cTn></p:par>" +
                        "<p:par><p:cTn id='4' dur='500'><p:stCondLst><p:cond evt='withEffect' delay='0'/></p:stCondLst><p:childTnLst>" +
                        "<p:animEffect transition='in' filter='wipe(left)'><p:cBhvr><p:cTn id='5' dur='500'/><p:tgtEl><p:spTgt spid='12'/></p:tgtEl></p:cBhvr></p:animEffect>" +
                        "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing></p:sld>");
                }

                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardElement[] rectangles = result.Document.Pages[0].Elements.Where(element =>
                        element.Type == BoardElementType.Rectangle).ToArray();
                    BoardAnimation[] animations = result.Document.Pages[0].Animations.ToArray();
                    Assert(rectangles.Length == 2 && rectangles[0].Left == 120 && rectangles[0].Top == 210 &&
                        rectangles[0].Width == 20 && rectangles[0].Height == 10 &&
                        rectangles[1].Left == 148 && rectangles[1].Top == 224 &&
                        rectangles[1].Width == 8 && rectangles[1].Height == 4 &&
                        rectangles.All(element => element.GroupId == rectangles[0].GroupId) &&
                        !string.IsNullOrWhiteSpace(rectangles[0].GroupId) && result.SkippedItemCount == 0 &&
                        animations.Length == 3 && animations[0].TargetId == rectangles[0].Id &&
                        animations[0].Trigger == AnimationTrigger.OnClick && animations[1].TargetId == rectangles[1].Id &&
                        animations[1].Trigger == AnimationTrigger.WithPrevious && animations[2].TargetId == rectangles[1].Id &&
                        animations[2].Trigger == AnimationTrigger.WithPrevious,
                        "Nested groups did not preserve geometry or map group animations to their child objects. " +
                        string.Join(";", rectangles.Select(element => string.Join(",", element.Left, element.Top,
                            element.Width, element.Height, element.GroupId))) + "; skipped=" + result.SkippedItemCount +
                        "; animations=" + animations.Length);
                }
                finally { result.Document.Dispose(); }
            }
            finally { DeleteIfExists(path); }
        }

        private static void PowerPointImportsCommonPresetAndFreeformShapes()
        {
            string path = NewTemporaryPath();
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            const string officeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
            string Shape(string id, string name, string preset, string x, string y) =>
                "<p:sp><p:nvSpPr><p:cNvPr id='" + id + "' name='" + name + "'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                "<p:spPr><a:xfrm><a:off x='" + x + "' y='" + y + "'/><a:ext cx='2000' cy='1000'/></a:xfrm>" +
                (preset == null
                    ? "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l='0' t='0' r='r' b='b'/>" +
                      "<a:pathLst><a:path w='100' h='100'><a:moveTo><a:pt x='0' y='0'/></a:moveTo>" +
                      "<a:cubicBezTo><a:pt x='0' y='50'/><a:pt x='50' y='100'/><a:pt x='100' y='50'/></a:cubicBezTo>" +
                      "<a:lnTo><a:pt x='100' y='0'/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>"
                    : "<a:prstGeom prst='" + preset + "'><a:avLst/></a:prstGeom>") +
                "<a:solidFill><a:srgbClr val='336699'/></a:solidFill></p:spPr></p:sp>";
            string ConnectorAnimation(string shapeId) =>
                "<p:timing><p:tnLst><p:par><p:cTn id='1' dur='indefinite'><p:childTnLst><p:par>" +
                "<p:cTn id='2' dur='500'><p:stCondLst><p:cond evt='onClick' delay='0'/></p:stCondLst><p:childTnLst>" +
                "<p:animEffect transition='in' filter='fade'><p:cBhvr><p:cTn id='3' dur='500'/><p:tgtEl><p:spTgt spid='" + shapeId + "'/></p:tgtEl></p:cBhvr></p:animEffect>" +
                "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>";
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='" + officeRelationships + "'><p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns='" + packageRelationships + "'><Relationship Id='rId1' Type='" + officeRelationships + "/slide' Target='slides/slide1.xml'/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide1.xml",
                        "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "'><p:cSld><p:spTree><p:nvGrpSpPr/><p:grpSpPr/>" +
                        Shape("1", "Hexagon", "hexagon", "100", "200") + Shape("2", "Arrow", "rightArrow", "3000", "200") +
                        Shape("3", "Down arrow", "downArrow", "5000", "200") + Shape("4", "Freeform", null, "7000", "200") +
                        Shape("5", "Cloud", "cloud", "100", "1400") + Shape("6", "Cloud callout", "cloudCallout", "2200", "1400") +
                        Shape("7", "Burst", "irregularSeal1", "4300", "1400") + Shape("8", "Punched tape", "flowChartPunchedTape", "6400", "1400") +
                        Shape("9", "Left brace", "leftBrace", "100", "2600") + Shape("10", "Right brace", "rightBrace", "2200", "2600") +
                        Shape("11", "Border callout", "borderCallout2", "4300", "2600") +
                        "<p:sp><p:nvSpPr><p:cNvPr id='12' name='Unsupported shape'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                        "<p:spPr><a:xfrm><a:off x='100' y='1600'/><a:ext cx='2000' cy='1000'/></a:xfrm>" +
                        "<a:prstGeom prst='unsupportedPreset'><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val='336699'/></a:solidFill></p:spPr>" +
                        "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang='zh-CN'/><a:t>Unknown shape text remains</a:t></a:r><a:endParaRPr lang='zh-CN'/></a:p></p:txBody></p:sp>" +
                        "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id='13' name='Arrow connector'/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>" +
                        "<p:spPr><a:xfrm><a:off x='100' y='3800'/><a:ext cx='2000' cy='0'/></a:xfrm>" +
                        "<a:prstGeom prst='straightConnector1'><a:avLst/></a:prstGeom><a:ln w='12700'><a:tailEnd type='triangle'/></a:ln></p:spPr></p:cxnSp>" +
                        "</p:spTree></p:cSld>" + ConnectorAnimation("13") + "</p:sld>");
                }

                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardElement[] vectors = result.Document.Pages[0].Elements.Where(element => element.Type == BoardElementType.Vector).ToArray();
                    BoardElement retainedText = result.Document.Pages[0].Elements.FirstOrDefault(element =>
                        element.Type == BoardElementType.Text && element.Content == "Unknown shape text remains");
                    BoardElement connector = result.Document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Arrow);
                    Assert(vectors.Length == 11 && vectors[0].Vector.Kind == VectorKind.RegularPolygon && vectors[0].Vector.Sides == 6 &&
                        vectors[1].Vector.Kind == VectorKind.BlockArrow && vectors[2].Vector.Kind == VectorKind.BlockArrow &&
                        vectors[2].Rotation == 90 && vectors[3].Vector.Kind == VectorKind.Polygon &&
                        vectors[3].Vector.Points.Count == 10 && vectors.Skip(4).Take(4).All(element => element.Vector.Kind == VectorKind.Polygon) &&
                        vectors[8].Vector.Kind == VectorKind.Polyline && vectors[9].Vector.Kind == VectorKind.Polyline &&
                        Math.Abs(vectors[8].Vector.Points[0].X - .9) < .001 && Math.Abs(vectors[9].Vector.Points[0].X - .1) < .001 &&
                        vectors[10].Vector.Kind == VectorKind.Polygon && vectors.All(element => element.FillColor == "#FF336699") &&
                        retainedText != null && result.SkippedItemCount == 1 &&
                        result.SkippedItemKinds.TryGetValue("sp:unsupportedPreset", out int skippedPresets) && skippedPresets == 1 &&
                        result.Document.Pages[0].Animations.Count == 1 &&
                        result.Document.Pages[0].Animations[0].TargetId == connector.Id,
                        "Common Office vectors, retained text, or unsupported visual diagnostics were not imported as expected.");
                }
                finally { result.Document.Dispose(); }
            }
            finally { DeleteIfExists(path); }
        }

        private static void PowerPointImportPreservesPagesAndSupportedObjects()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pptx");
            PowerPointImportResult result = null;
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "[Content_Types].xml",
                        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"png\" ContentType=\"image/png\"/></Types>");
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\"/><p:sldId id=\"257\" r:id=\"rId2\"/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide2.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide1.xml\"/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide2.xml", PowerPointTestSlideXml(true));
                    WriteEntry(archive, "ppt/slides/slide1.xml", PowerPointTestSlideXml(false));
                    WriteEntry(archive, "ppt/slides/_rels/slide2.xml.rels",
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rIdImage\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/pixel.png\"/></Relationships>");
                    WriteEntry(archive, "ppt/media/pixel.png", Convert.FromBase64String(
                        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/nS8AAAAASUVORK5CYII="));
                }

                result = PowerPointImporter.Import(path);
                BoardDocument document = result.Document;
                Assert(document.Pages.Count == 2 && document.CanvasWidth == 960 && document.CanvasHeight == 540,
                    "PowerPoint import did not preserve slide order and widescreen dimensions.");
                Assert(document.Pages[0].BackgroundAssetId == document.Assets.Single().Id &&
                    document.Pages[1].BackgroundColor == "#FFF2F2F2" &&
                    document.Pages[0].Elements.Any(element => element.Type == BoardElementType.Rectangle &&
                        element.FillColor == "#FF0080FF"),
                    "PowerPoint import did not preserve a slide background image, solid background, or shape fill.");
                BoardElement text = document.Pages[0].Elements.FirstOrDefault(element => element.Type == BoardElementType.Text);
                Assert(text != null && text.Content == "First slide" && text.RichText != null &&
                    text.RichText.Paragraphs[0].Runs[0].Bold && text.RichText.Paragraphs[0].Runs[0].FontSize == 24 &&
                    text.FillColor == "#FFFFFF00",
                    "PowerPoint import did not preserve editable rich text formatting or text-box fill.");
                Assert(document.Pages[0].Elements.Any(element => element.Type == BoardElementType.Line) &&
                    document.Pages[0].Elements.Any(element => element.Type == BoardElementType.Arrow) &&
                    document.Pages[0].Elements.Any(element => element.Type == BoardElementType.Table),
                    "PowerPoint import did not map line direction, arrowheads, and tables to editable objects.");
                BoardElement importedTableElement = document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Table);
                BoardTable importedTable = importedTableElement.Table;
                Assert(importedTable != null && importedTable.Rows == 2 && importedTable.Columns == 2 &&
                    importedTable.At(0, 0).Fill == "#FFFFFF00" && importedTable.At(0, 0).Border == "#FF008000" &&
                    importedTable.At(0, 0).Alignment == 1 && importedTable.Widths[1] == importedTable.Widths[0] * 2 &&
                    importedTable.Heights[1] == importedTable.Heights[0] * 2 &&
                    importedTable.At(0, 0).Rows == 2 && importedTable.At(0, 0).Columns == 2 &&
                    importedTable.Owners().All(owner => owner == 0),
                    "PowerPoint table cell formatting, proportions, or merged spans were lost.");
                BoardElement importedLine = document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Line);
                Assert(importedLine.LineStartY == 0.5 && importedLine.LineEndY == 0.5 &&
                    importedLine.LineDashStyle == BoardLineDashStyle.Dotted,
                    "A horizontal dotted PowerPoint connector lost its orientation or style.");
                BoardElement importedArrow = document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Arrow);
                Assert(importedArrow.LineStartX == 1 && importedArrow.LineEndX == 0 && importedArrow.LineEndY == 0,
                    "PowerPoint connector flips or arrow-end direction were not preserved.");
                Assert(importedArrow.LineDashStyle == BoardLineDashStyle.DashDot &&
                    importedArrow.LineEndHead == BoardLineHeadStyle.Diamond &&
                    importedArrow.LineStartHead == BoardLineHeadStyle.None,
                    "PowerPoint dash-dot style or diamond arrowhead was not preserved.");
                Assert(document.Pages[0].Elements.Any(element => element.Type == BoardElementType.Image) &&
                    document.Assets.Count == 1 && document.Pages[0].Elements.Single(element =>
                        element.Type == BoardElementType.Image).AssetId == document.Assets[0].Id,
                    "PowerPoint import did not embed and link slide image resources.");
                Assert(document.Pages[0].Animations.Count == 1 &&
                    document.Pages[0].Animations[0].Effect == AnimationEffect.FadeIn &&
                    document.Pages[0].Animations[0].Trigger == AnimationTrigger.OnClick &&
                    document.Pages[0].Animations[0].DurationMs == 750 &&
                    document.Pages[0].Animations[0].TargetId == document.Pages[0].Elements.Single(element =>
                        element.Type == BoardElementType.Rectangle).Id,
                    "PowerPoint fade animation was not mapped to the editable animation model. " +
                    "Count=" + document.Pages[0].Animations.Count + "; skipped=" + result.SkippedItemCount + "; kinds=" +
                    string.Join(",", result.SkippedItemKinds.Select(item => item.Key + "=" + item.Value)) + "; " +
                    string.Join(";", document.Pages[0].Animations.Select(animation => animation.Effect + "/" + animation.TargetId + "/" + animation.DurationMs)));
                Assert(result.SkippedItemCount == 0, "PowerPoint import unexpectedly skipped a supported object.");

                string outputPath = Path.ChangeExtension(path, ".wboard");
                new BoardDocumentStore().Save(outputPath, document);
                using (BoardDocument reopened = new BoardDocumentStore().Open(outputPath))
                {
                    BoardElement reopenedTableElement = reopened.Pages[0].Elements.Single(element => element.Type == BoardElementType.Table);
                    BoardTable reopenedTable = reopenedTableElement.Table;
                    Assert(reopened.Pages.Count == 2 && reopened.Assets.Count == 1 &&
                        reopened.Pages[0].BackgroundAssetId == reopened.Assets[0].Id &&
                        reopened.Pages[1].BackgroundColor == "#FFF2F2F2" &&
                        reopened.Pages[0].Elements.Single(element => element.Type == BoardElementType.Image).AssetId ==
                            reopened.Assets[0].Id && reopened.Pages[0].Animations.Count == 1 &&
                        reopened.Pages[0].Animations[0].Effect == AnimationEffect.FadeIn &&
                        reopenedTable != null && reopenedTable.Rows == 2 &&
                        reopenedTable.At(0, 0).Fill == "#FFFFFF00" && reopenedTable.At(0, 0).Border == "#FF008000" &&
                        reopenedTable.At(0, 0).Alignment == 1 && reopenedTable.At(0, 0).Rows == 2 &&
                        reopenedTable.At(0, 0).Columns == 2 && reopenedTable.Widths[1] == reopenedTable.Widths[0] * 2,
                        "Imported PowerPoint table formatting or image data did not survive save and reopen.");
                }
            }
            finally
            {
                result?.Document?.Dispose();
                DeleteIfExists(path);
                DeleteIfExists(Path.ChangeExtension(path, ".wboard"));
                DeleteIfExists(Path.ChangeExtension(path, ".wboard.tmp"));
            }
        }

        private static void PowerPointOffice2024FixtureImportsAndRoundTrips()
        {
            string sourcePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures",
                "office2024-f01-sample-complete.pptx");
            string outputPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wboard");
            Assert(File.Exists(sourcePath), "The Office 2024 PowerPoint fixture was not copied to the test output.");

            PowerPointImportResult result = PowerPointImporter.Import(sourcePath);
            try
            {
                BoardDocument document = result.Document;
                Assert(document.CanvasWidth == 960 && document.CanvasHeight == 540 && document.Pages.Count == 5,
                    "The Office 2024 fixture did not preserve widescreen dimensions and page order.");
                Assert(result.SkippedItemCount == 0 && result.SkippedItemPages.Count == 0 &&
                    result.ApproximateLayoutPages.Count == 0,
                    "The supported Office 2024 fixture reported skipped content or approximate layout.");
                Assert(document.Pages[0].Elements.Count(element => element.Type == BoardElementType.Text) == 2,
                    "Office title and body placeholders were not imported as editable text.");

                BoardElement rotatedText = document.Pages[1].Elements.Single(element =>
                    element.Type == BoardElementType.Text && element.Content == "Editable text box");
                BoardTextRun rotatedRun = rotatedText.RichText.Paragraphs[0].Runs[0];
                Assert(rotatedText.Rotation == 15 && rotatedRun.Bold && rotatedRun.Underline &&
                    !rotatedRun.Italic && !rotatedRun.Strikethrough,
                    "Office text rotation or character formatting was not preserved.");
                Assert(document.Pages[1].Elements.Any(element => element.Type == BoardElementType.Rectangle) &&
                    document.Pages[1].Elements.Any(element => element.Type == BoardElementType.Ellipse) &&
                    document.Pages[1].Elements.Any(element => element.Type == BoardElementType.Line) &&
                    document.Pages[1].Elements.Any(element => element.Type == BoardElementType.Arrow),
                    "Office shapes, line, or arrow were not mapped to editable objects.");

                BoardElement table = document.Pages[2].Elements.Single(element => element.Type == BoardElementType.Table);
                Assert(table.Content == "Item|Count|Notes\nLesson|3|Editable\nMedia|1|Review",
                    "Office table cell text or row order was not preserved.");
                Assert(document.Pages[3].Elements.Any(element => element.Type == BoardElementType.Rectangle) &&
                    document.Pages[3].Elements.Any(element => element.Type == BoardElementType.Text &&
                        element.Content == "Text inside shape"),
                    "Text inside an Office shape was not retained as separately editable content.");

                BoardElement image = document.Pages[4].Elements.Single(element => element.Type == BoardElementType.Image);
                Assert(document.Assets.Count == 1 && image.AssetId == document.Assets[0].Id &&
                    document.Assets[0].ContentType == "image/png" && document.Assets[0].Data.Length == 6021,
                    "The Office image relationship or embedded image payload was not preserved.");

                var store = new BoardDocumentStore();
                store.Save(outputPath, document);
                using (BoardDocument reopened = store.Open(outputPath))
                {
                    BoardElement reopenedText = reopened.Pages[1].Elements.Single(element =>
                        element.Type == BoardElementType.Text && element.Content == "Editable text box");
                    BoardElement reopenedImage = reopened.Pages[4].Elements.Single(element => element.Type == BoardElementType.Image);
                    Assert(reopened.Pages.Count == 5 && reopened.Assets.Count == 1 &&
                        reopenedImage.AssetId == reopened.Assets[0].Id &&
                        reopened.Assets[0].Data.SequenceEqual(document.Assets[0].Data) &&
                        reopenedText.Rotation == 15 && reopenedText.RichText.Paragraphs[0].Runs[0].Underline,
                        "Office-imported text or image data did not survive whiteboard save and reopen.");
                }
            }
            finally
            {
                result.Document.Dispose();
                DeleteIfExists(outputPath);
                DeleteIfExists(outputPath + ".tmp");
            }
        }

        private static void PowerPointImportsLinkedAudioAndVideo()
        {
            string path = NewTemporaryPath();
            string outputPath = Path.ChangeExtension(path, ".wboard");
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            const string relationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
            byte[] audioBytes = Encoding.ASCII.GetBytes("synthetic mp3 payload");
            byte[] videoBytes = Encoding.ASCII.GetBytes("synthetic mp4 payload");
            byte[] posterBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5qU1cAAAAASUVORK5CYII=");
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "[Content_Types].xml",
                        "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>" +
                        "<Default Extension='xml' ContentType='application/xml'/><Default Extension='png' ContentType='image/png'/></Types>");
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='" + relationshipNamespace + "'>" +
                        "<p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns='" + packageRelationships + "'><Relationship Id='rId1' Type='" +
                        relationshipNamespace + "/slide' Target='slides/slide1.xml'/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide1.xml",
                        "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "' xmlns:r='" + relationshipNamespace + "'><p:cSld><p:spTree>" +
                        "<p:nvGrpSpPr/><p:grpSpPr/>" +
                        "<p:sp><p:nvSpPr><p:cNvPr id='1' name='Audio'/><p:cNvSpPr/><p:nvPr><a:audioFile r:link='rIdAudio'/></p:nvPr></p:nvSpPr>" +
                        "<p:spPr><a:xfrm><a:off x='914400' y='914400'/><a:ext cx='3657600' cy='914400'/></a:xfrm></p:spPr></p:sp>" +
                        "<p:pic><p:nvPicPr><p:cNvPr id='2' name='Video'/><p:cNvPicPr/><p:nvPr><a:videoFile r:link='rIdVideo'/></p:nvPr></p:nvPicPr>" +
                        "<p:blipFill><a:blip r:embed='rIdPoster'/></p:blipFill><p:spPr><a:xfrm><a:off x='4572000' y='914400'/><a:ext cx='3657600' cy='2057400'/></a:xfrm></p:spPr></p:pic>" +
                        "<p:sp><p:nvSpPr><p:cNvPr id='3' name='External video'/><p:cNvSpPr/><p:nvPr><a:videoFile r:link='rIdExternalVideo'/></p:nvPr></p:nvSpPr>" +
                        "<p:spPr><a:xfrm><a:off x='914400' y='3000000'/><a:ext cx='3657600' cy='900000'/></a:xfrm></p:spPr></p:sp>" +
                        "<p:sp><p:nvSpPr><p:cNvPr id='4' name='External audio'/><p:cNvSpPr/><p:nvPr><a:audioFile r:link='rIdExternalAudio'/></p:nvPr></p:nvSpPr>" +
                        "<p:spPr><a:xfrm><a:off x='4572000' y='3000000'/><a:ext cx='3657600' cy='900000'/></a:xfrm></p:spPr></p:sp>" +
                        "</p:spTree></p:cSld></p:sld>");
                    WriteEntry(archive, "ppt/slides/_rels/slide1.xml.rels",
                        "<Relationships xmlns='" + packageRelationships + "'><Relationship Id='rIdAudio' Type='" +
                        relationshipNamespace + "/audio' Target='../media/audio.mp3'/><Relationship Id='rIdVideo' Type='" +
                        relationshipNamespace + "/video' Target='../media/video.mp4'/><Relationship Id='rIdPoster' Type='" +
                        relationshipNamespace + "/image' Target='../media/poster.png'/><Relationship Id='rIdExternalVideo' Type='" +
                        relationshipNamespace + "/video' Target='https://example.org/lesson.mp4?start=5' TargetMode='External'/>" +
                        "<Relationship Id='rIdExternalAudio' Type='" + relationshipNamespace +
                        "/audio' Target='https://example.org/read-aloud.mp3' TargetMode='External'/></Relationships>");
                    WriteEntry(archive, "ppt/media/audio.mp3", audioBytes);
                    WriteEntry(archive, "ppt/media/video.mp4", videoBytes);
                    WriteEntry(archive, "ppt/media/poster.png", posterBytes);
                }

                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardElement audio = result.Document.Pages[0].Elements.FirstOrDefault(element => element.Type == BoardElementType.Audio);
                    BoardElement video = result.Document.Pages[0].Elements.FirstOrDefault(element => element.Type == BoardElementType.Video);
                    if (audio == null || video == null)
                        throw new InvalidOperationException("PowerPoint media element types: " +
                            string.Join(",", result.Document.Pages[0].Elements.Select(element => element.Type.ToString())) +
                            "; media=" + result.Document.Media.Items.Count + "; skipped=" + result.SkippedItemCount);
                    BoardMedia audioMedia = result.Document.Media.Find(audio.AssetId);
                    BoardMedia videoMedia = result.Document.Media.Find(video.AssetId);
                    BoardElement[] links = result.Document.Pages[0].Elements.Where(element => element.Type == BoardElementType.WebLink)
                        .OrderBy(element => element.Content, StringComparer.Ordinal).ToArray();
                    Assert(result.SkippedItemCount == 0 && result.Document.Media.Items.Count == 2 &&
                        audioMedia != null && audioMedia.FileName == "audio.mp3" && audioMedia.ContentType == "audio/mpeg" &&
                        videoMedia != null && videoMedia.FileName == "video.mp4" && videoMedia.ContentType == "video/mp4" &&
                        video.ImageAssetId != null && result.Document.Assets.Count == 1 &&
                        result.Document.Assets[0].Id == video.ImageAssetId && result.Document.Assets[0].Data.SequenceEqual(posterBytes) &&
                        links.Length == 2 && links[0].Content == "https://example.org/lesson.mp4?start=5" &&
                        links[1].Content == "https://example.org/read-aloud.mp3" &&
                        audio.Width == 365760 && audio.Height == 91440 && video.Width == 365760 && video.Height == 205740,
                        "PowerPoint media relationships or the video poster were not imported. " +
                        "Skipped=" + result.SkippedItemCount + "; media=" + result.Document.Media.Items.Count +
                        "; assets=" + result.Document.Assets.Count + "; cover=" + video.ImageAssetId +
                        "; links=" + string.Join(",", links.Select(link => link.Content)) +
                        "; audio=" + audioMedia?.FileName + "; video=" + videoMedia?.FileName);

                    new BoardDocumentStore().Save(outputPath, result.Document);
                    using (BoardDocument reopened = new BoardDocumentStore().Open(outputPath))
                    {
                        Assert(reopened.Media.Items.Count == 2 &&
                            reopened.Pages[0].Elements.Count(element => element.IsMedia) == 2 &&
                            reopened.Pages[0].Elements.Count(element => element.Type == BoardElementType.WebLink) == 2 &&
                            reopened.Pages[0].Elements.Single(element => element.Type == BoardElementType.Video).ImageAssetId != null &&
                            reopened.Assets.Count == 1 && reopened.Assets[0].Data.SequenceEqual(posterBytes),
                            "Imported PowerPoint media, links, or video poster did not survive whiteboard save and reopen.");
                    }
                }
                finally
                {
                    result.Document.Dispose();
                }
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(outputPath);
                DeleteIfExists(outputPath + ".tmp");
            }
        }

        private static void PowerPointImportsShapeGradients()
        {
            string path = NewTemporaryPath();
            string outputPath = Path.ChangeExtension(path, ".wboard");
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'><p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide' Target='slides/slide1.xml'/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide1.xml",
                        "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "'><p:cSld><p:spTree><p:nvGrpSpPr/><p:grpSpPr/>" +
                        "<p:sp><p:nvSpPr><p:cNvPr id='1' name='Linear gradient'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x='100' y='100'/><a:ext cx='2000' cy='1000'/></a:xfrm><a:gradFill rotWithShape='1'><a:gsLst>" +
                        "<a:gs pos='0'><a:srgbClr val='000000'/></a:gs><a:gs pos='50000'><a:srgbClr val='808080'><a:lumMod val='60000'/></a:srgbClr></a:gs>" +
                        "<a:gs pos='100000'><a:srgbClr val='FFFFFF'><a:alpha val='50000'/></a:srgbClr></a:gs></a:gsLst><a:lin ang='5400000' scaled='1'/></a:gradFill><a:prstGeom prst='rect'><a:avLst/></a:prstGeom></p:spPr></p:sp>" +
                        "<p:sp><p:nvSpPr><p:cNvPr id='2' name='Radial gradient'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x='3000' y='100'/><a:ext cx='2000' cy='1000'/></a:xfrm><a:gradFill><a:gsLst>" +
                        "<a:gs pos='0'><a:srgbClr val='112233'/></a:gs><a:gs pos='50000'><a:srgbClr val='445566'/></a:gs><a:gs pos='100000'><a:srgbClr val='778899'/></a:gs></a:gsLst><a:path path='circle'><a:fillToRect l='10000' t='10000' r='10000' b='10000'/></a:path></a:gradFill><a:prstGeom prst='ellipse'><a:avLst/></a:prstGeom></p:spPr></p:sp>" +
                        "</p:spTree></p:cSld></p:sld>");
                }

                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardElement linear = result.Document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Rectangle);
                    BoardElement radial = result.Document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Ellipse);
                    Assert(linear.Appearance.GradientKind == ShapeGradientKind.Linear && linear.Appearance.GradientAngle == 90 &&
                        linear.Appearance.GradientStops.Count == 3 && linear.Appearance.GradientStops[1].Color == "#FF4D4D4D" &&
                        linear.Appearance.GradientStops[2].Color == "#80FFFFFF" && linear.Appearance.GradientStops[2].Offset == 1 &&
                        radial.Appearance.GradientKind == ShapeGradientKind.Radial && radial.Appearance.GradientStops.Count == 3 &&
                        radial.Appearance.RadialCenterX == .5 && radial.Appearance.RadialCenterY == .5 &&
                        radial.Appearance.RadialRadiusX == .4 && radial.Appearance.RadialRadiusY == .4 &&
                        result.SkippedItemCount == 0,
                        "PowerPoint multi-stop linear or radial gradients were not imported with color transforms.");

                    var store = new BoardDocumentStore();
                    store.Save(outputPath, result.Document);
                    using (BoardDocument reopened = store.Open(outputPath))
                    {
                        BoardElement reopenedLinear = reopened.Pages[0].Elements.Single(element => element.Type == BoardElementType.Rectangle);
                        BoardElement reopenedRadial = reopened.Pages[0].Elements.Single(element => element.Type == BoardElementType.Ellipse);
                        Assert(reopenedLinear.Appearance.GradientStops.Count == 3 &&
                            reopenedLinear.Appearance.GradientStops[1].Color == "#FF4D4D4D" &&
                            reopenedLinear.Appearance.GradientAngle == 90 &&
                            reopenedRadial.Appearance.GradientKind == ShapeGradientKind.Radial &&
                            reopenedRadial.Appearance.RadialRadiusX == .4 &&
                            reopenedRadial.Appearance.GradientStops[2].Color == "#FF778899",
                            "PowerPoint gradient data did not survive whiteboard save and reopen.");
                    }
                }
                finally { result.Document.Dispose(); }

                var serializer = new DataContractJsonSerializer(typeof(ShapeAppearance));
                using (var legacyJson = new MemoryStream(Encoding.UTF8.GetBytes(
                    "{\"Outline\":\"#FF000000\",\"Thickness\":1,\"GradientEnd\":\"#FFFFFFFF\",\"Horizontal\":true}")))
                {
                    var legacyAppearance = (ShapeAppearance)serializer.ReadObject(legacyJson);
                    legacyAppearance.Validate();
                    Assert(legacyAppearance.GradientStops == null && legacyAppearance.GradientKind == ShapeGradientKind.Linear &&
                        !legacyAppearance.GradientAngle.HasValue,
                        "A legacy shape appearance without gradient metadata did not retain its defaults.");
                }
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(outputPath);
                DeleteIfExists(outputPath + ".tmp");
            }
        }

        private static void PowerPointImportsMotionAndPropertyAnimations()
        {
            string path = NewTemporaryPath();
            string outputPath = Path.ChangeExtension(path, ".wboard");
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            const string packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
            const string officeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            string propertyAnimation(string id, string attribute, string from, string to) =>
                "<p:anim><p:cBhvr><p:cTn id='" + id + "' dur='1000' fill='hold'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl>" +
                "<p:attrNameLst><p:attrName>" + attribute + "</p:attrName></p:attrNameLst></p:cBhvr><p:tavLst>" +
                "<p:tav tm='0'><p:val><p:strVal val='" + from + "'/></p:val></p:tav>" +
                "<p:tav tm='100000'><p:val><p:strVal val='" + to + "'/></p:val></p:tav></p:tavLst></p:anim>";
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='" + officeRelationships + "'><p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns='" + packageRelationships + "'><Relationship Id='rId1' Type='" + officeRelationships + "/slide' Target='slides/slide1.xml'/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide1.xml",
                        "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "'><p:cSld><p:spTree><p:nvGrpSpPr/><p:grpSpPr/>" +
                        "<p:sp><p:nvSpPr><p:cNvPr id='1' name='Animated rectangle'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" +
                        "<a:xfrm><a:off x='100' y='100'/><a:ext cx='2000' cy='1000'/></a:xfrm><a:solidFill><a:srgbClr val='336699'/></a:solidFill><a:prstGeom prst='rect'/></p:spPr></p:sp>" +
                        "</p:spTree></p:cSld><p:timing><p:tnLst><p:par><p:cTn id='1' dur='indefinite' nodeType='tmRoot'><p:childTnLst><p:par><p:cTn id='2' dur='2000' nodeType='clickEffect'><p:stCondLst><p:cond evt='onClick' delay='0'/></p:stCondLst><p:childTnLst>" +
                        "<p:animEffect transition='in' filter='fade'><p:cBhvr><p:cTn id='3' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl></p:cBhvr></p:animEffect>" +
                        "<p:animEffect transition='in' filter='wipe(up)'><p:cBhvr><p:cTn id='12' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl></p:cBhvr></p:animEffect>" +
                        "<p:animEffect transition='in' filter='wheel(4)'><p:cBhvr><p:cTn id='13' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl></p:cBhvr></p:animEffect>" +
                        "<p:animMotion origin='layout' path='M 0 0 C 0.1 0 0.2 0.25 0.25 0.5'><p:cBhvr><p:cTn id='4' dur='1000'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl></p:cBhvr></p:animMotion>" +
                        "<p:animScale><p:cBhvr><p:cTn id='5' dur='1000'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl></p:cBhvr><p:by x='150000' y='150000'/></p:animScale>" +
                        propertyAnimation("6", "ppt_x", "#ppt_x", "#ppt_x+0.1") +
                        propertyAnimation("7", "ppt_y", "#ppt_y", "#ppt_y-0.2") +
                        propertyAnimation("8", "ppt_w", "#ppt_w*0.05", "#ppt_w") +
                        propertyAnimation("9", "ppt_h", "#ppt_h*0.05", "#ppt_h") +
                        propertyAnimation("10", "style.rotation", "-90", "0") +
                        "<p:anim><p:cBhvr><p:cTn id='11' dur='1000'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl><p:attrNameLst><p:attrName>style.color</p:attrName></p:attrNameLst></p:cBhvr><p:tavLst>" +
                        "<p:tav tm='0'><p:val><a:srgbClr val='336699'/></p:val></p:tav><p:tav tm='100000'><p:val><a:srgbClr val='CC3333'/></p:val></p:tav></p:tavLst></p:anim>" +
                        "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing></p:sld>");
                }

                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardAnimation[] animations = result.Document.Pages[0].Animations.ToArray();
                    BoardAnimation motion = animations.Single(animation => animation.Effect == AnimationEffect.Path);
                    BoardAnimation scaleBy = animations.Single(animation => animation.Effect == AnimationEffect.Scale && !animation.ScaleFrom.HasValue);
                    BoardAnimation move = animations.Single(animation => animation.Effect == AnimationEffect.Move);
                    BoardAnimation size = animations.Single(animation => animation.Effect == AnimationEffect.Scale && animation.ScaleFrom.HasValue);
                    BoardAnimation rotation = animations.Single(animation => animation.Effect == AnimationEffect.Rotate);
                    BoardAnimation color = animations.Single(animation => animation.Effect == AnimationEffect.Color);
                    BoardAnimation wipe = animations.Single(animation => animation.Effect == AnimationEffect.WipeIn &&
                        animation.WipePattern == AnimationWipePattern.Edge);
                    BoardAnimation wheel = animations.Single(animation => animation.Effect == AnimationEffect.WipeIn &&
                        animation.WipePattern == AnimationWipePattern.Wheel);
                    Assert(animations.Length == 9 && animations[0].Effect == AnimationEffect.FadeIn &&
                        wipe.WipeDirection == AnimationWipeDirection.BottomToTop &&
                        wheel.WipeSpokes == 4 &&
                        animations.All(animation => animation.Trigger == AnimationTrigger.OnClick ||
                            animation.Trigger == AnimationTrigger.WithPrevious) &&
                        animations.Skip(1).All(animation => animation.Trigger == AnimationTrigger.WithPrevious) &&
                        motion.Path.Count == 11 && motion.Path[10].X == 240 && motion.Path[10].Y == 270 &&
                        scaleBy.Scale == 1.5 && Math.Abs(move.OffsetX - 96) < .001 && Math.Abs(move.OffsetY + 108) < .001 &&
                        Math.Abs(size.ScaleFrom.Value - .05) < .001 && size.Scale == 1 &&
                        rotation.DegreesFrom == -90 && rotation.Degrees == 0 && color.ColorFrom == "#FF336699" &&
                        color.ColorTo == "#FFCC3333" && result.SkippedItemCount == 0,
                        "PowerPoint motion paths, scale, movement, rotation or click grouping were not imported.");

                    var store = new BoardDocumentStore();
                    store.Save(outputPath, result.Document);
                    using (BoardDocument reopened = store.Open(outputPath))
                    {
                        BoardAnimation savedSize = reopened.Pages[0].Animations.Single(animation => animation.ScaleFrom.HasValue);
                        BoardAnimation savedRotation = reopened.Pages[0].Animations.Single(animation => animation.Effect == AnimationEffect.Rotate);
                        BoardAnimation savedColor = reopened.Pages[0].Animations.Single(animation => animation.Effect == AnimationEffect.Color);
                        BoardAnimation savedWheel = reopened.Pages[0].Animations.Single(animation =>
                            animation.Effect == AnimationEffect.WipeIn && animation.WipePattern == AnimationWipePattern.Wheel);
                        Assert(savedSize.ScaleFrom == .05 && savedSize.Scale == 1 && savedRotation.DegreesFrom == -90 &&
                            savedColor.ColorFrom == "#FF336699" && savedColor.ColorTo == "#FFCC3333" && savedWheel.WipeSpokes == 4,
                            "Imported animation endpoints were lost after saving and reopening.");
                    }
                }
                finally { result.Document.Dispose(); }
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(outputPath);
                DeleteIfExists(outputPath + ".tmp");
            }
        }

        private static void PowerPointImportsOfficeMathFormula()
        {
            string path = NewTemporaryPath();
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            const string mathNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/math";
            string matrixShape =
                "<p:sp><p:nvSpPr><p:cNvPr id='2' name='Matrix'/><p:cNvSpPr txBox='1'/><p:nvPr/></p:nvSpPr>" +
                "<p:spPr><a:xfrm><a:off x='914400' y='2500000'/><a:ext cx='3657600' cy='1500000'/></a:xfrm></p:spPr>" +
                "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><m:oMath><m:m><m:mPr/>" +
                "<m:mr><m:e><m:r><m:t>a</m:t></m:r></m:e><m:e><m:r><m:t>b</m:t></m:r></m:e></m:mr>" +
                "<m:mr><m:e><m:r><m:t>c</m:t></m:r></m:e><m:e><m:r><m:t>d</m:t></m:r></m:e></m:mr>" +
                "</m:m></m:oMath></a:p></p:txBody></p:sp>";
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'><p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide' Target='slides/slide1.xml'/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide1.xml",
                        "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "' xmlns:m='" + mathNamespace + "'><p:cSld><p:spTree><p:nvGrpSpPr/><p:grpSpPr/>" +
                        "<p:sp><p:nvSpPr><p:cNvPr id='1' name='Formula'/><p:cNvSpPr txBox='1'/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x='914400' y='914400'/><a:ext cx='3657600' cy='914400'/></a:xfrm></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><m:oMath><m:f><m:num><m:r><m:t>x</m:t></m:r></m:num><m:den><m:r><m:t>2</m:t></m:r></m:den></m:f><m:sSup><m:e><m:r><m:t>y</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup></m:oMath></a:p></p:txBody></p:sp>" +
                        matrixShape + "</p:spTree></p:cSld></p:sld>");
                }
                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardElement formula = result.Document.Pages[0].Elements.Single(element =>
                        element.Type == BoardElementType.Formula && element.Content == "\\frac{x}{2}y^{2}");
                    BoardElement matrix = result.Document.Pages[0].Elements.Single(element => element.Type == BoardElementType.Formula &&
                        element.Content == @"\matrix{a&b\\c&d}");
                    Assert(formula.Content == "\\frac{x}{2}y^{2}" &&
                        ((BoardFormulaSequence)BoardFormula.Parse(matrix.Content)).Items[0] is BoardFormulaMatrix &&
                        result.SkippedItemCount == 0,
                        "Office Math fraction, superscript or matrix was not converted to an editable formula.");
                }
                finally { result.Document.Dispose(); }
            }
            finally { DeleteIfExists(path); }
        }

        private static string PowerPointTestSlideXml(bool includeImage)
        {
            string background = includeImage
                ? "<p:bg><p:bgPr><a:blipFill><a:blip r:embed=\"rIdImage\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill></p:bgPr></p:bg>"
                : "<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"F2F2F2\"/></a:solidFill></p:bgPr></p:bg>";
            string image = includeImage
                ? "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Picture 1\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdImage\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"914400\" y=\"914400\"/><a:ext cx=\"1828800\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>"
                : string.Empty;
            string content = includeImage
                ? "<p:sp><p:nvSpPr><p:cNvPr id=\"1\" name=\"TextBox\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"914400\" y=\"914400\"/><a:ext cx=\"3657600\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr algn=\"ctr\"><a:defRPr sz=\"2400\"/></a:pPr><a:r><a:rPr b=\"1\" sz=\"2400\"><a:solidFill><a:srgbClr val=\"CC3300\"/></a:solidFill></a:rPr><a:t>First slide</a:t></a:r></a:p></p:txBody></p:sp><p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Rectangle 1\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"4572000\" y=\"914400\"/><a:ext cx=\"1828800\" cy=\"914400\"/></a:xfrm><a:solidFill><a:srgbClr val=\"0080FF\"/></a:solidFill><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp><p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"3\" name=\"Straight Connector 2\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr><a:xfrm><a:off x=\"4572000\" y=\"2743200\"/><a:ext cx=\"1828800\" cy=\"0\"/></a:xfrm><a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom><a:ln w=\"19050\"><a:solidFill><a:srgbClr val=\"222222\"/></a:solidFill><a:prstDash val=\"sysDot\"/></a:ln></p:spPr></p:cxnSp><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Table 1\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"4572000\" y=\"3657600\"/><a:ext cx=\"1828800\" cy=\"914400\"/></p:xfrm><a:graphic><a:graphicData><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"914400\"/><a:gridCol w=\"914400\"/></a:tblGrid><a:tr h=\"457200\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>A</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>B</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>" + image
                : "<p:sp><p:nvSpPr><p:cNvPr id=\"1\" name=\"TextBox\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"914400\" y=\"914400\"/><a:ext cx=\"3657600\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr sz=\"2000\"/><a:t>Second slide</a:t></a:r></a:p></p:txBody></p:sp>";
            string importedArrow = "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"6\" name=\"Arrow 1\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr><a:xfrm flipH=\"1\"><a:off x=\"6400800\" y=\"2743200\"/><a:ext cx=\"1828800\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom><a:ln w=\"25400\"><a:solidFill><a:srgbClr val=\"333333\"/></a:solidFill><a:prstDash val=\"dashDot\"/><a:tailEnd type=\"diamond\"/></a:ln></p:spPr></p:cxnSp>";
            if (includeImage)
            {
                content = content.Replace("</a:prstGeom></p:spPr><p:txBody>",
                    "</a:prstGeom><a:solidFill><a:srgbClr val=\"FFFF00\"/></a:solidFill></p:spPr><p:txBody>");
                content = content.Replace("<a:gridCol w=\"914400\"/><a:gridCol w=\"914400\"/>",
                    "<a:gridCol w=\"609600\"/><a:gridCol w=\"1219200\"/>");
                content = content.Replace("<a:tr h=\"457200\">", "<a:tr h=\"304800\">");
                content = content.Replace("<a:p><a:r><a:t>A</a:t></a:r></a:p>",
                    "<a:p><a:pPr algn=\"ctr\"/><a:r><a:t>A</a:t></a:r></a:p>");
                content = content.Replace("<a:tcPr/></a:tc><a:tc>",
                    "<a:tcPr><a:solidFill><a:srgbClr val=\"FFFF00\"/></a:solidFill><a:lnL><a:solidFill><a:srgbClr val=\"008000\"/></a:solidFill></a:lnL></a:tcPr></a:tc><a:tc>");
                content = content.Replace("<a:tcPr><a:solidFill><a:srgbClr val=\"FFFF00\"/>",
                    "<a:tcPr gridSpan=\"2\" rowSpan=\"2\"><a:solidFill><a:srgbClr val=\"FFFF00\"/>");
                content = content.Replace("<a:tcPr/></a:tc></a:tr></a:tbl>",
                    "<a:tcPr/></a:tc></a:tr><a:tr h=\"609600\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>C</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>D</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl>");
                content = content.Replace("<p:graphicFrame>", importedArrow + "<p:graphicFrame>");
            }
            string timing = includeImage
                ? "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" nodeType=\"tmRoot\"><p:childTnLst><p:par><p:cTn id=\"2\" dur=\"750\"><p:stCondLst><p:cond delay=\"0\" evt=\"onClick\"/></p:stCondLst><p:childTnLst><p:animEffect transition=\"in\" filter=\"fade\"><p:targetEl><p:spTgt spid=\"2\"/></p:targetEl></p:animEffect></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>"
                : string.Empty;
            return "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><p:cSld>" + background + "<p:spTree><p:nvGrpSpPr/><p:grpSpPr/>" + content + "</p:spTree></p:cSld>" + timing + "</p:sld>";
        }

        private static void RichTextPackagesPreserveFormattingAndRejectInvalidRuns()
        {
            string path = NewTemporaryPath();
            try
            {
                BoardDocument document = BoardDocument.CreateNew("字符格式");
                BoardElement element = BoardElement.CreateText(10, 10);
                element.Content = "普通文字\n强调文字";
                element.RichText = BoardRichText.FromPlainText(element);
                BoardTextRun run = element.RichText.Paragraphs[1].Runs[0];
                run.Bold = true;
                run.Italic = true;
                run.Underline = true;
                run.Strikethrough = true;
                run.Script = BoardTextScript.Superscript;
                run.Color = "#FFAA3300";
                run.Effects = new BoardTextEffects { ShadowColor = "#FF112233", ReflectionOpacity = 0.5,
                    OutlineColor = "#FF778899", GradientColor = "#FFFFAA33", Skew = -15,
                    HaloColor = "#FF04D321", HaloRadius = 8, HaloOpacity = 1,
                    Texture = BoardTextTexture.CrossHatch, TextureColor = "#FF548235",
                    PerspectiveColor = "#FF236BAD", PerspectiveAngle = 30, PerspectiveDepth = 0.3,
                    PerspectiveBlur = 1, PerspectiveOpacity = 1, GradientMiddleColor = "#FF4472C4", FillColor = "#FF203864" };
                element.RichText.Paragraphs[1].Alignment = BoardTextAlignment.Right;
                element.RichText.Paragraphs[1].LineSpacing = 2;
                element.RichText.Paragraphs[1].Marker = BoardTextMarker.Decimal;
                element.RichText.Paragraphs[1].LeftIndent = 28;
                element.TextVerticalAlignment = BoardTextVerticalAlignment.Bottom;
                document.Pages[0].Elements.Add(element);
                var store = new BoardDocumentStore();
                store.Save(path, document);
                BoardElement loaded = store.Open(path).Pages[0].Elements[0];
                Assert(BoardRichText.AreEqual(element.RichText, loaded.RichText) &&
                    loaded.TextVerticalAlignment == BoardTextVerticalAlignment.Bottom,
                    "Package round trip lost rich text or vertical alignment.");
                Assert(BoardRichText.AreEqual(element.RichText, store.ReadPreview(path).FirstPage.Elements[0].RichText),
                    "Home preview lost rich text.");
                long richBytes = DocumentCapacity.EstimatePageBytes(document.Pages[0]);
                BoardRichText retained = element.RichText;
                element.RichText = null;
                Assert(richBytes > DocumentCapacity.EstimatePageBytes(document.Pages[0]),
                    "Capacity checks must account for formatted runs.");
                element.RichText = retained;
                run.Effects.ShadowBlur = double.NaN;
                AssertThrows<InvalidOperationException>(document.Validate, "Invalid per-character effects must be rejected.");
                run.Effects.ShadowBlur = 5;
                run.FontSize = double.NaN;
                AssertThrows<InvalidOperationException>(document.Validate, "NaN font size must be rejected.");
                run.FontSize = 28;
                run.FontFamily = "https://untrusted/font";
                AssertThrows<InvalidOperationException>(document.Validate, "Remote font sources must be rejected.");
                run.FontFamily = BoardElement.DefaultFontFamily;
                element.Content = "不一致";
                AssertThrows<InvalidOperationException>(document.Validate, "Conflicting plain and rich text must be rejected.");
                element.Content = element.RichText.PlainText;
                element.RichText.Paragraphs[1].LineSpacing = 0;
                AssertThrows<InvalidOperationException>(document.Validate, "Invalid paragraph metrics must be rejected.");
            }
            finally { File.Delete(path); }
        }

        private static void SchemaFourTextOpensWithDefaultFormatting()
        {
            string path = NewTemporaryPath();
            try
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "manifest.json",
                        "{\"SchemaVersion\":4,\"DocumentId\":\"legacy-text\",\"Title\":\"旧文字课件\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1}");
                    WriteEntry(archive, "pages/page-0001.json",
                        "{\"Id\":\"page-1\",\"Title\":\"页面 1\",\"BackgroundColor\":\"#FFFFFFFF\",\"Elements\":[{\"Id\":\"text-1\",\"Type\":0,\"Content\":\"旧课件文字\",\"Left\":10,\"Top\":10,\"Width\":300,\"Height\":64,\"FontSize\":28,\"TextColor\":\"#FF202733\"}]}");
                }
                var store = new BoardDocumentStore();
                BoardDocument document = store.Open(path);
                BoardElement text = document.Pages[0].Elements.Single();
                Assert(document.SourceSchemaVersion == 4 && document.SchemaVersion == BoardDocument.CurrentSchemaVersion && text.FontFamily == null &&
                    !text.IsBold && !text.IsItalic && text.Content == "旧课件文字",
                    "A schema 4 text object must preserve its content and default formatting.");
                text.FontFamily = "Microsoft YaHei UI";
                text.IsBold = true;
                store.Save(path, document);
                Assert(store.Open(path).Pages[0].Elements[0].IsBold,
                    "An upgraded text document did not preserve new formatting.");
                text.FontFamily = "invalid\nfont";
                AssertThrows<InvalidOperationException>(() => document.Validate(),
                    "Invalid font names must be rejected before saving.");
            }
            finally { DeleteIfExists(path); }
        }

        private static void SchemaFiveTextRetainsWholeObjectStyles()
        {
            string path = NewTemporaryPath();
            try
            {
                using (var file = File.Create(path))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "manifest.json",
                        "{\"SchemaVersion\":5,\"DocumentId\":\"schema-five\",\"Title\":\"旧字体课件\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1}");
                    WriteEntry(archive, "pages/page-0001.json",
                        "{\"Id\":\"page-1\",\"Title\":\"页面 1\",\"Elements\":[{\"Id\":\"text-1\",\"Type\":0,\"Content\":\"保留旧格式\",\"Left\":10,\"Top\":10,\"Width\":300,\"Height\":64,\"FontFamily\":\"Arial\",\"IsBold\":true,\"IsItalic\":true,\"FontSize\":37.5,\"TextColor\":\"#FF112233\"}]}");
                }
                var store = new BoardDocumentStore();
                BoardDocument document = store.Open(path);
                BoardElement element = document.Pages[0].Elements[0];
                BoardTextRun run = BoardRichText.FromPlainText(element).Paragraphs[0].Runs[0];
                Assert(document.SchemaVersion == BoardDocument.CurrentSchemaVersion && element.RichText == null && run.FontFamily == "Arial" && run.Bold && run.Italic &&
                    run.FontSize == 37.5 && run.Color == "#FF112233", "Schema 5 migration lost the existing font or character appearance.");
                element.RichText = BoardRichText.FromPlainText(element);
                store.Save(path, document);
                Assert(BoardRichText.AreEqual(element.RichText, store.Open(path).Pages[0].Elements[0].RichText),
                    "Migrated schema 5 text did not survive rich text storage.");
            }
            finally { DeleteIfExists(path); }
        }

        private static void SavingReplacesAnExistingPackage()
        {
            string path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                var document = BoardDocument.CreateNew("第一版");
                store.Save(path, document);
                document.Title = "第二版";
                store.Save(path, document);
                Assert(store.Open(path).Title == "第二版", "Saving over an existing package failed.");
                Assert(!File.Exists(path + ".tmp"), "Temporary file was left behind after save.");
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(path + ".tmp");
            }
        }

        private static void OversizedJsonIsRejectedBeforeReplacingDocuments()
        {
            string path = NewTemporaryPath();
            string newPath = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                var original = BoardDocument.CreateNew("可读取的原课件");
                store.Save(path, original);
                byte[] originalBytes = File.ReadAllBytes(path);

                var oversizedPage = BoardDocument.CreateNew();
                for (int index = 0; index < 800; index++)
                {
                    var stroke = BoardStroke.Create("#FF202733", 3);
                    for (int point = 0; point < 300; point++)
                        stroke.Points.Add(new BoardStrokePoint
                        {
                            X = 100.12345678901234 + point * 0.7,
                            Y = 100.12345678901234
                        });
                    oversizedPage.Pages[0].Strokes.Add(stroke);
                }
                oversizedPage.Validate();
                AssertThrows<InvalidDataException>(() => store.Save(path, oversizedPage),
                    "A page whose serialized JSON exceeds the read limit must not replace an existing file.");
                AssertThrows<InvalidDataException>(() => store.Save(newPath, oversizedPage),
                    "An oversized page must not be reported as successfully saved to a new file.");
                Assert(!File.Exists(newPath), "A failed first save left an unreadable document behind.");

                var oversizedManifest = BoardDocument.CreateNew(new string('x', 1024 * 1024));
                AssertThrows<InvalidDataException>(() => store.Save(path, oversizedManifest),
                    "The serialized manifest must also respect its read limit.");
                Assert(File.ReadAllBytes(path).SequenceEqual(originalBytes) &&
                    store.Open(path).Title == original.Title,
                    "A rejected save changed the original readable document.");
                Assert(!File.Exists(path + ".tmp") && !File.Exists(newPath + ".tmp"),
                    "Rejected JSON left temporary package files behind.");
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(path + ".tmp");
                DeleteIfExists(newPath);
                DeleteIfExists(newPath + ".tmp");
            }
        }

        private static void CroppedInkRoundTripsWithoutLosingPoints()
        {
            string path = NewTemporaryPath();
            try
            {
                var document = BoardDocument.CreateNew();
                document.CanvasHeight = 960;
                var stroke = BoardStroke.Create("#80FFD84A", 18);
                stroke.Points.Add(new BoardStrokePoint { X = 100, Y = 500 });
                stroke.Points.Add(new BoardStrokePoint { X = 100, Y = 800 });
                document.Pages[0].Strokes.Add(stroke);
                document.CanvasHeight = 540;
                var store = new BoardDocumentStore();
                store.Save(path, document);
                BoardDocument loaded = store.Open(path);
                Assert(loaded.CanvasHeight == 540 && loaded.Pages[0].Strokes[0].Points[1].Y == 800 &&
                    loaded.Pages[0].Strokes[0].Color == "#80FFD84A",
                    "Cropping a page must preserve off-canvas highlighter points and style.");
                loaded.CanvasHeight = 960;
                loaded.Validate();
                Assert(loaded.Pages[0].Strokes[0].Points.Count == 2,
                    "Restoring the canvas size lost cropped ink points.");
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(path + ".tmp");
            }
        }

        private static void LegacyPackageOpensWithoutAssetMetadata()
        {
            string path = NewTemporaryPath();
            try
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "manifest.json",
                        "{\"SchemaVersion\":1,\"DocumentId\":\"legacy\",\"Title\":\"旧课件\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1}");
                    WriteEntry(archive, "pages/page-0001.json",
                        "{\"Id\":\"page-1\",\"Title\":\"页面 1\",\"BackgroundColor\":\"#FFFFFFFF\",\"Elements\":[]}");
                }

                var store = new BoardDocumentStore();
                var loaded = store.Open(path);
                Assert(loaded.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                    "A legacy document was not migrated to the current schema.");
                Assert(loaded.Assets.Count == 0, "A package without asset metadata should open with an empty asset list.");
                Assert(loaded.Pages.Count == 1 && loaded.Pages[0].Elements.Count == 0,
                    "A package from the previous editor build did not open.");
                Assert(loaded.Pages[0].Strokes != null && loaded.Pages[0].Strokes.Count == 0,
                    "A package without ink data should open with an empty stroke list.");
                Assert(loaded.Pages[0].MatchActivity == null,
                    "A legacy page without an activity should migrate with no activity configured.");
                store.Save(path, loaded);
                Assert(store.Open(path).SchemaVersion == BoardDocument.CurrentSchemaVersion,
                    "Saving a migrated document did not persist the current schema version.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void SchemaTwoPackagesMigrateWithoutLosingActivities()
        {
            string path = NewTemporaryPath();
            try
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "manifest.json",
                        "{\"SchemaVersion\":2,\"DocumentId\":\"schema-two\",\"Title\":\"旧版配对课件\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1,\"Assets\":[]}");
                    WriteEntry(archive, "pages/page-0001.json",
                        "{\"Id\":\"page-schema-two\",\"Title\":\"页面 1\",\"BackgroundColor\":\"#FFFFFFFF\",\"Elements\":[],\"MatchActivity\":{\"Pairs\":[{\"Id\":\"pair-a\",\"Prompt\":\"太阳\",\"Answer\":\"恒星\"},{\"Id\":\"pair-b\",\"Prompt\":\"地球\",\"Answer\":\"行星\"}]}}");
                }

                var store = new BoardDocumentStore();
                BoardDocument loaded = store.Open(path);
                Assert(loaded.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                    "A schema version 2 package was not upgraded to the current schema.");
                Assert(loaded.Pages[0].MatchActivity != null && loaded.Pages[0].MatchActivity.Pairs.Count == 2 &&
                       loaded.Pages[0].MatchActivity.Pairs[0].Answer == "恒星" &&
                       loaded.Pages[0].MatchActivity.Theme == 0 && loaded.Pages[0].MatchActivity.ShowTime,

                    "Migrating a schema version 2 package lost its matching activity.");
                Assert(string.IsNullOrEmpty(loaded.Pages[0].BackgroundAssetId),
                    "A schema version 2 page unexpectedly acquired a background asset reference.");

                store.Save(path, loaded);
                BoardDocument reopened = store.Open(path);
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                       reopened.Pages[0].MatchActivity.Pairs.Count == 2,
                    "Saving the migrated package did not preserve its activity in the current schema.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void SchemaThreePackagesMigrateWithoutLosingBackgroundsOrActivities()
        {
            string path = NewTemporaryPath();
            byte[] imageBytes = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5qU1cAAAAASUVORK5CYII=");
            try
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "manifest.json",
                        "{\"SchemaVersion\":3,\"DocumentId\":\"schema-three\",\"Title\":\"旧版背景课件\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1,\"Assets\":[{\"Id\":\"background-1\",\"FileName\":\"pixel.png\",\"ContentType\":\"image/png\",\"EntryIndex\":0}]}");
                    WriteEntry(archive, "pages/page-0001.json",
                        "{\"Id\":\"page-schema-three\",\"Title\":\"页面 1\",\"BackgroundColor\":\"#FFFFFFFF\",\"BackgroundAssetId\":\"background-1\",\"Elements\":[],\"MatchActivity\":{\"Pairs\":[{\"Id\":\"pair-a\",\"Prompt\":\"太阳\",\"Answer\":\"恒星\"},{\"Id\":\"pair-b\",\"Prompt\":\"地球\",\"Answer\":\"行星\"}]}}");
                    WriteEntry(archive, "assets/asset-0001.bin", imageBytes);
                }

                var store = new BoardDocumentStore();
                BoardDocument loaded = store.Open(path);
                Assert(loaded.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                    "A schema version 3 package was not upgraded to the current schema.");
                Assert(loaded.Assets.Count == 1 && loaded.Assets[0].Data.SequenceEqual(imageBytes) &&
                       loaded.Pages[0].BackgroundAssetId == "background-1",
                    "Migrating a schema version 3 package lost its embedded page background.");
                Assert(loaded.Pages[0].MatchActivity != null && loaded.Pages[0].MatchActivity.Pairs.Count == 2 &&
                       loaded.Pages[0].MatchActivity.Pairs[1].Answer == "行星",
                    "Migrating a schema version 3 package lost its matching activity.");

                store.Save(path, loaded);
                BoardDocument reopened = store.Open(path);
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                       reopened.Pages[0].BackgroundAssetId == "background-1" &&
                       reopened.Assets[0].Data.SequenceEqual(imageBytes) &&
                       reopened.Pages[0].MatchActivity.Pairs.Count == 2,
                    "Saving the migrated package did not preserve its background and activity.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void LegacyFileOperationsPreserveSchemaAndPayload()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "原件.wboard");
                const string page = "{\"Id\":\"p1\",\"Title\":\"页面 1\",\"BackgroundColor\":\"#FFFFFFFF\",\"Elements\":[]}";
                using (var file = File.Create(path))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "manifest.json", "{\"SchemaVersion\":4,\"DocumentId\":\"legacy\",\"Title\":\"原件\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1}");
                    WriteEntry(archive, "pages/page-0001.json", page);
                    WriteEntry(archive, "extras/note.txt", "keep me");
                }
                var manager = new CoursewareFileManager();
                var store = new BoardDocumentStore();
                byte[] original = File.ReadAllBytes(path);
                AssertThrows<IOException>(() => store.SaveFromEditor(path, BoardDocument.CreateNew()),
                    "The final editor write guard allowed a legacy destination.");
                Assert(original.SequenceEqual(File.ReadAllBytes(path)), "A blocked save modified the legacy file.");
                string copy = manager.Duplicate(path);
                string renamed = manager.Rename(path, "新名字");
                foreach (string filePath in new[] { copy, renamed })
                {
                    Assert(store.ReadSummary(filePath).SchemaVersion == 4 &&
                        store.Open(filePath).Title == Path.GetFileNameWithoutExtension(filePath),
                        "Managing a legacy file changed its schema or missed its title.");
                    using (var file = File.OpenRead(filePath))
                    using (var archive = new ZipArchive(file, ZipArchiveMode.Read))
                    using (var reader = new StreamReader(archive.GetEntry("pages/page-0001.json").Open()))
                        Assert(reader.ReadToEnd() == page && archive.GetEntry("extras/note.txt") != null,
                            "Renaming or copying rewrote legacy page data or dropped an extra entry.");
                }
            }
            finally { Directory.Delete(directory, true); }
        }

        private static void CoursewareFileOperationsRenameAndDuplicateSafely()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(directory);
                string sourcePath = Path.Combine(directory, "原始课件.wboard");
                var store = new BoardDocumentStore();
                BoardDocument sourceDocument = BoardDocument.CreateNew("原始课件内容");
                BoardElement sourceText = BoardElement.CreateText(24, 36);
                sourceText.Content = "保留的课件正文";
                sourceDocument.Pages[0].Elements.Add(sourceText);
                store.Save(sourcePath, sourceDocument);
                var manager = new CoursewareFileManager();

                string firstCopyPath = manager.Duplicate(sourcePath);
                Assert(File.Exists(sourcePath) && File.Exists(firstCopyPath) &&
                       store.Open(sourcePath).Title == "原始课件内容" &&
                       store.Open(firstCopyPath).Title == "原始课件 - 副本" &&
                       store.Open(firstCopyPath).Pages[0].Elements[0].Content == "保留的课件正文",
                    "Duplicating a courseware package did not preserve the source and its contents.");
                string secondCopyPath = manager.Duplicate(sourcePath);
                Assert(Path.GetFileName(secondCopyPath) == "原始课件 - 副本 (2).wboard" &&
                       store.Open(secondCopyPath).Title == "原始课件 - 副本 (2)",
                    "Duplicate names did not advance when a copy already existed.");

                string renamedPath = manager.Rename(firstCopyPath, "新名称.wboard");
                Assert(!File.Exists(firstCopyPath) && File.Exists(renamedPath) &&
                       Path.GetFileName(renamedPath) == "新名称.wboard" &&
                       store.Open(renamedPath).Title == "新名称" &&
                       store.Open(renamedPath).Pages[0].Elements[0].Content == "保留的课件正文",
                    "Renaming a courseware file did not update the document title.");

                string occupiedPath = Path.Combine(directory, "已存在.wboard");
                store.Save(occupiedPath, BoardDocument.CreateNew("不可覆盖"));
                AssertThrows<IOException>(() => manager.Rename(renamedPath, "已存在"),
                    "Renaming over an existing courseware should be rejected.");
                AssertThrows<ArgumentException>(() => manager.Rename(renamedPath, "../目录外"),
                    "A courseware name containing a path should be rejected.");
                Assert(store.Open(occupiedPath).Title == "不可覆盖" && File.Exists(renamedPath),
                    "A rejected rename changed an existing package or removed its source.");
                Assert(Directory.GetFiles(directory, ".whiteboard-copy-*.tmp").Length == 0,
                    "Duplicating courseware left a temporary file behind.");
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void RecoverySnapshotsRoundTripAndDelete()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                using (var store = new RecoveryStore(directory))
                {
                    var document = BoardDocument.CreateNew("未命名草稿");
                    var stroke = BoardStroke.Create("#FF202733", 3);
                    stroke.Points.Add(new BoardStrokePoint { X = 12, Y = 24 });
                    stroke.Points.Add(new BoardStrokePoint { X = 120, Y = 96 });
                    document.Pages[0].Strokes.Add(stroke);

                    store.Save(document);
                    Assert(store.Exists, "Saving a recovery snapshot did not create its file.");
                    Assert(store.Open().Pages[0].Strokes.Count == 1,
                        "The recovery snapshot did not preserve page ink.");

                    document.Title = "更新后的草稿";
                    store.Save(document);
                    Assert(store.Open().Title == "更新后的草稿",
                        "Replacing a recovery snapshot did not save the latest document.");

                    store.Delete();
                    Assert(!store.Exists && !File.Exists(store.RecoveryPath + ".tmp"),
                        "Deleting the recovery snapshot left recovery data behind.");
                }
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void RecoverySessionsAreIsolatedAndClaimedExclusively()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                string abandonedPath;
                using (var first = new RecoveryStore(directory))
                using (var second = new RecoveryStore(directory))
                {
                    first.Save(BoardDocument.CreateNew("first"));
                    second.Save(BoardDocument.CreateNew("second"));
                    Assert(first.RecoveryPath != second.RecoveryPath && first.Open().Title == "first" &&
                        second.Open().Title == "second", "Concurrent recovery sessions overwrite one another.");
                    Assert(RecoveryStore.TryClaim(first.RecoveryPath) == null,
                        "A live editor's recovery snapshot must not be offered to another editor.");
                    first.Delete();
                    Assert(second.Exists, "Deleting one recovery removed another session's work.");
                    abandonedPath = second.RecoveryPath;
                }
                using (RecoveryStore claimed = RecoveryStore.TryClaim(abandonedPath))
                {
                    Assert(claimed != null && claimed.Open().Title == "second", "Abandoned recovery was not claimable.");
                    Assert(RecoveryStore.TryClaim(abandonedPath) == null, "Two editors claimed the same recovery.");
                    claimed.Delete();
                }
                string legacyPath = Path.Combine(directory, "draft.recovery.wboard");
                new BoardDocumentStore().Save(legacyPath, BoardDocument.CreateNew("legacy"));
                Assert(RecoveryStore.FindSnapshots(directory).Contains(legacyPath), "Legacy drafts are no longer discoverable.");
                using (RecoveryStore legacy = RecoveryStore.TryClaim(legacyPath))
                    Assert(legacy != null && legacy.Open().Title == "legacy", "Legacy drafts cannot be recovered.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static void KilledProcessLeavesRecoverableSnapshot()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Whiteboard-crash-" + Guid.NewGuid().ToString("N"));
            Process child = null;
            try
            {
                child = Process.Start(new ProcessStartInfo(typeof(Program).Assembly.Location,
                    "--recovery-child \"" + directory + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardInput = true
                });
                var ready = child.StandardOutput.ReadLineAsync();
                Assert(ready.Wait(15000), "The crash-test child did not produce a snapshot in time.");
                string path = ready.Result;
                Assert(!string.IsNullOrWhiteSpace(path) && File.Exists(path) && RecoveryStore.TryClaim(path) == null,
                    "The live child did not protect its recovery snapshot.");
                child.Kill();
                Assert(child.WaitForExit(5000), "The crash-test child did not terminate.");
                using (RecoveryStore recovered = RecoveryStore.TryClaim(path))
                    Assert(recovered != null && recovered.Open().Title == "interrupted session",
                        "A forced process exit left an unrecoverable snapshot.");
            }
            finally
            {
                if (child != null)
                {
                    if (!child.HasExited) { child.Kill(); child.WaitForExit(5000); }
                    child.Dispose();
                }
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void MeasureLargeDocumentRoundTrip()
        {
            string path = NewTemporaryPath();
            try
            {
                var document = BoardDocument.CreateNew("100-page benchmark");
                document.Pages.Clear();
                for (int index = 0; index < 100; index++)
                {
                    var page = BoardPage.Create("Page " + index);
                    for (int element = 0; element < 20; element++)
                        page.Elements.Add(BoardElement.CreateText(10 + element * 10, 10));
                    for (int s = 0; s < 20; s++)
                    {
                        var stroke = BoardStroke.Create("#FF202733", 3);
                        for (int p = 0; p < 100; p++)
                            stroke.Points.Add(new BoardStrokePoint { X = p * 5, Y = s * 10 });
                        page.Strokes.Add(stroke);
                    }
                    document.Pages.Add(page);
                }
                var clock = Stopwatch.StartNew();
                new BoardDocumentStore().Save(path, document);
                long saveMs = clock.ElapsedMilliseconds;
                clock.Restart();
                var loaded = new BoardDocumentStore().Open(path);
                Console.WriteLine("BENCHMARK pages=100 objects=2000 inkPoints=200000 saveMs=" + saveMs +
                    " openMs=" + clock.ElapsedMilliseconds + " packageBytes=" + new FileInfo(path).Length +
                    " privateMemoryMB=" + Process.GetCurrentProcess().PrivateMemorySize64 / (1024 * 1024));
                Assert(loaded.Pages.Count == 100, "Large document failed to round-trip.");
            }
            finally { DeleteIfExists(path); DeleteIfExists(path + ".tmp"); }
        }

        private static void FailedSavePreservesTheExistingPackage()
        {
            string path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                store.Save(path, BoardDocument.CreateNew("original"));
                byte[] original = File.ReadAllBytes(path);
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    AssertThrows<IOException>(() => store.Save(path, BoardDocument.CreateNew("replacement")),
                        "Replacing a file without delete sharing should fail.");
                Assert(original.SequenceEqual(File.ReadAllBytes(path)) && store.Open(path).Title == "original",
                    "A failed replacement damaged the saved document.");
                Assert(!File.Exists(path + ".tmp"), "A failed replacement left a temporary file behind.");
            }
            finally { DeleteIfExists(path); DeleteIfExists(path + ".tmp"); }
        }

        private static void ReadOnlyFilePreservesTheExistingPackage()
        {
            string path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                store.Save(path, BoardDocument.CreateNew("original"));
                byte[] original = File.ReadAllBytes(path);
                File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
                AssertThrows<UnauthorizedAccessException>(() => store.Save(path, BoardDocument.CreateNew("replacement")),
                    "Replacing a read-only document should fail.");
                Assert(original.SequenceEqual(File.ReadAllBytes(path)) && store.Open(path).Title == "original",
                    "A read-only save damaged the original document.");
                Assert(!File.Exists(path + ".tmp"), "A read-only save left a temporary file behind.");
                File.SetAttributes(path, FileAttributes.Normal);
                store.Save(path, BoardDocument.CreateNew("retry"));
                Assert(store.Open(path).Title == "retry", "Saving after removing read-only status failed.");
            }
            finally
            {
                if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
                DeleteIfExists(path);
                DeleteIfExists(path + ".tmp");
            }
        }

        private static void UnwritableDirectoryPreservesDocumentsAndRecovery()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Whiteboard-access-" + Guid.NewGuid().ToString("N"));
            var info = Directory.CreateDirectory(directory);
            DirectorySecurity originalSecurity = info.GetAccessControl();
            try
            {
                var store = new BoardDocumentStore();
                string path = Path.Combine(directory, "lesson.wboard");
                store.Save(path, BoardDocument.CreateNew("original"));
                byte[] original = File.ReadAllBytes(path);
                using (var recovery = new RecoveryStore(directory))
                {
                    recovery.Save(BoardDocument.CreateNew("draft"));
                    byte[] draft = File.ReadAllBytes(recovery.RecoveryPath);
                    var restricted = info.GetAccessControl();
                    using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                        restricted.AddAccessRule(new FileSystemAccessRule(identity.User,
                            FileSystemRights.CreateFiles, AccessControlType.Deny));
                    try
                    {
                        info.SetAccessControl(restricted);
                        AssertThrows<UnauthorizedAccessException>(() => store.Save(path, BoardDocument.CreateNew("replacement")),
                            "Saving in an unwritable directory should fail.");
                        AssertThrows<UnauthorizedAccessException>(() => recovery.Save(BoardDocument.CreateNew("new draft")),
                            "Recovery saving in an unwritable directory should fail.");
                        Assert(original.SequenceEqual(File.ReadAllBytes(path)) && store.Open(path).Title == "original",
                            "Denied directory access damaged the saved document.");
                        Assert(draft.SequenceEqual(File.ReadAllBytes(recovery.RecoveryPath)) && recovery.Open().Title == "draft",
                            "Denied directory access damaged the recovery snapshot.");
                        Assert(Directory.GetFiles(directory, "*.tmp").Length == 0,
                            "Denied directory access left temporary files.");
                    }
                    finally
                    {
                        // Mark the saved descriptor as modified so SetAccessControl writes it back.
                        originalSecurity.SetSecurityDescriptorBinaryForm(originalSecurity.GetSecurityDescriptorBinaryForm());
                        info.SetAccessControl(originalSecurity);
                    }
                    store.Save(path, BoardDocument.CreateNew("retry"));
                    recovery.Save(BoardDocument.CreateNew("retry draft"));
                    Assert(store.Open(path).Title == "retry" && recovery.Open().Title == "retry draft",
                        "Saving did not recover after write access was restored.");
                }
            }
            finally
            {
                originalSecurity.SetSecurityDescriptorBinaryForm(originalSecurity.GetSecurityDescriptorBinaryForm());
                info.SetAccessControl(originalSecurity);
                Directory.Delete(directory, true);
            }
        }

        private static void InterruptedWritePreservesTheLastCompletePackage()
        {
            string path = NewTemporaryPath();
            Process child = null;
            try
            {
                var store = new BoardDocumentStore();
                store.Save(path, BoardDocument.CreateNew("original"));
                byte[] original = File.ReadAllBytes(path);
                child = Process.Start(new ProcessStartInfo(typeof(Program).Assembly.Location,
                    "--save-child \"" + path + "\"") { UseShellExecute = false, CreateNoWindow = true });
                var timeout = Stopwatch.StartNew();
                string interruptedTempPath = null;
                string directory = Path.GetDirectoryName(path);
                string tempPattern = Path.GetFileName(path) + ".*.tmp";
                while (!child.HasExited && timeout.ElapsedMilliseconds < 15000)
                {
                    foreach (string candidate in Directory.GetFiles(directory, tempPattern))
                    {
                        var temporary = new FileInfo(candidate);
                        if (temporary.Exists && temporary.Length >= 65536)
                        {
                            interruptedTempPath = candidate;
                            break;
                        }
                    }
                    if (interruptedTempPath != null) break;
                    Thread.Sleep(1);
                }
                Assert(interruptedTempPath != null, "The crash test did not observe a partially written package.");
                child.Kill();
                Assert(child.WaitForExit(5000), "The interrupted writer did not terminate.");
                Assert(original.SequenceEqual(File.ReadAllBytes(path)) && store.Open(path).Title == "original",
                    "Interrupting a temporary write damaged the last complete package.");
                Assert(File.Exists(interruptedTempPath), "The test did not interrupt a temporary write.");
                store.Save(path, BoardDocument.CreateNew("retry"));
                Assert(store.Open(path).Title == "retry",
                    "Saving after an interrupted write failed to replace the package.");
                string[] remainingTemps = Directory.GetFiles(directory, tempPattern);
                Assert(remainingTemps.Length == 1 && string.Equals(remainingTemps[0], interruptedTempPath, StringComparison.OrdinalIgnoreCase),
                    "Saving after an interrupted write left a new temporary file behind.");
                DeleteIfExists(interruptedTempPath);
            }
            finally
            {
                if (child != null)
                {
                    if (!child.HasExited) { child.Kill(); child.WaitForExit(5000); }
                    child.Dispose();
                }
                DeleteIfExists(path);
                foreach (string leftover in Directory.GetFiles(Path.GetDirectoryName(path), Path.GetFileName(path) + ".*.tmp"))
                    DeleteIfExists(leftover);
            }
        }

        private static void CapacityRejectionRollsBackWithoutChangingHistory()
        {
            int value = 0;
            var history = new CommandHistory { ValidateApplied = () => value > 1 ? "limit" : null };
            int rejections = 0;
            history.Rejected += message => rejections++;
            history.Execute(new UndoableCommand("one", () => value = 1, () => value = 0));
            history.Undo();
            Assert(!history.Execute(new UndoableCommand("too many", () => value = 2, () => value = 0)) &&
                value == 0 && history.CanRedo && !history.CanUndo && rejections == 1,
                "Rejected edits must roll back and preserve the redo branch.");
            history.Redo();
            value = 2;
            Assert(!history.RecordApplied(new UndoableCommand("applied", () => value = 2, () => value = 1)) && value == 1,
                "Already applied gestures must also roll back when rejected.");

            var document = BoardDocument.CreateNew();
            document.Pages[0].Elements.Add(BoardElement.CreateText(0, 0));
            document.Pages[0].Elements[0].Content = new string('a', 1400000);
            Assert(DocumentCapacity.GetError(document) != null, "Text capacity overflow was not detected before save.");
            document.Pages[0].Elements.Clear();
            var table = BoardElement.CreateTable(0, 0);
            table.Content = string.Join("\n", Enumerable.Repeat("row", 51));
            document.Pages[0].Elements.Add(table);
            Assert(DocumentCapacity.GetError(document) != null, "Invalid table row count was not detected during editing.");
        }

        private static void RollingLogWritesAndRotatesWithinRetentionLimit()
        {
            string directory = Path.Combine(Path.GetTempPath(), "WhiteboardLog-" + Guid.NewGuid().ToString("N"));
            try
            {
                var log = new RollingLog(directory, 128, 2);
                log.Write("info", "record-one-" + new string('a', 40));
                log.Write("info", "record-two-" + new string('b', 40));
                log.Write("info", "record-three-" + new string('c', 40));

                Assert(File.ReadAllText(log.CurrentLogPath).Contains("record-three-"),
                    "The rolling log did not write the newest record to the active file.");
                Assert(File.ReadAllText(log.CurrentLogPath + ".1").Contains("record-two-"),
                    "The rolling log did not retain the immediately previous file.");
                Assert(File.ReadAllText(log.CurrentLogPath + ".2").Contains("record-one-"),
                    "The rolling log did not retain the oldest file within the configured limit.");

                log.Write("error", "operation failed", new InvalidOperationException("simulated fault"));
                string currentLog = File.ReadAllText(log.CurrentLogPath);
                Assert(currentLog.Contains("[ERROR] operation failed") &&
                       currentLog.Contains("InvalidOperationException: simulated fault"),
                    "The rolling log did not include the level, message, and exception details.");
                Assert(Directory.GetFiles(directory, "whiteboard.log*").Length <= 3,
                    "The rolling log exceeded its active-file and archive retention limit.");

                string boundedDirectory = Path.Combine(directory, "bounded");
                var boundedLog = new RollingLog(boundedDirectory, 64, 1);
                boundedLog.Write("error", new string('x', 500));
                Assert(new FileInfo(boundedLog.CurrentLogPath).Length <= 64 &&
                       File.ReadAllText(boundedLog.CurrentLogPath).Contains("[log entry truncated]"),
                    "An oversized log record was not truncated to the configured file size.");
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void RecentDocumentsAreDeduplicatedAndBounded()
        {
            string directory = Path.Combine(Path.GetTempPath(), "WhiteboardRecent-" + Guid.NewGuid().ToString("N"));
            try
            {
                string metadataDirectory = Path.Combine(directory, "metadata");
                string libraryDirectory = Path.Combine(directory, "library");
                Directory.CreateDirectory(libraryDirectory);
                var recentStore = new RecentDocumentStore(metadataDirectory, libraryDirectory);
                var paths = new string[24];
                for (int i = 0; i < paths.Length; i++)
                {
                    paths[i] = Path.Combine(libraryDirectory, "lesson-" + i + ".wboard");
                    File.WriteAllText(paths[i], "test");
                    recentStore.Add(paths[i]);
                }

                recentStore.Add(paths[0]);
                var reopenedStore = new RecentDocumentStore(metadataDirectory, libraryDirectory);
                var recent = reopenedStore.GetRecentDocuments();
                Assert(recent.Count == 20, "Recent document history did not enforce its size limit.");
                Assert(string.Equals(recent[0].Path, paths[0], StringComparison.OrdinalIgnoreCase),
                    "Reopening a recent document did not move it to the front.");
                Assert(recent.Select(item => item.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == recent.Count,
                    "Recent document history contains duplicate paths.");
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void WriteEntry(ZipArchive archive, string name, string value)
        {
            var entry = archive.CreateEntry(name);
            byte[] data = Encoding.UTF8.GetBytes(value);
            using (var stream = entry.Open())
                stream.Write(data, 0, data.Length);
        }

        private static void WriteEntry(ZipArchive archive, string name, byte[] data)
        {
            var entry = archive.CreateEntry(name);
            using (var stream = entry.Open())
                stream.Write(data, 0, data.Length);
        }

        private static void DocumentValidationRejectsInvalidData()
        {
            var document = BoardDocument.CreateNew();
            document.Pages[0].Elements.Add(BoardElement.CreateText(0, 0));
            document.Pages[0].Elements[0].FontSize = -1;
            AssertThrows<InvalidOperationException>(document.Validate, "Negative font size should be rejected.");

            document = BoardDocument.CreateNew();
            var duplicatePage = BoardPage.Create("Duplicate");
            duplicatePage.Id = document.Pages[0].Id;
            document.Pages.Add(duplicatePage);
            AssertThrows<InvalidOperationException>(document.Validate, "Duplicate page IDs should be rejected.");

            document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(0, 0);
            document.Pages[0].Elements.Add(element);
            var secondPage = BoardPage.Create("页面 2");
            secondPage.Elements.Add(new BoardElement
            {
                Id = element.Id,
                Type = BoardElementType.Rectangle,
                Width = 20,
                Height = 20
            });
            document.Pages.Add(secondPage);
            AssertThrows<InvalidOperationException>(document.Validate, "Duplicate element IDs should be rejected.");

            document = BoardDocument.CreateNew();
            document.Pages[0].Elements.Add(BoardElement.CreateImage("missing-asset", 0, 0, 40, 40));
            AssertThrows<InvalidOperationException>(document.Validate, "Missing image assets should be rejected.");

            document = BoardDocument.CreateNew();
            document.Pages[0].BackgroundAssetId = "missing-background";
            AssertThrows<InvalidOperationException>(document.Validate,
                "Missing page background assets should be rejected.");

            document = BoardDocument.CreateNew();
            var invalidStroke = BoardStroke.Create("#FF202733", 3);
            invalidStroke.Points.Add(new BoardStrokePoint { X = -1, Y = 10 });
            document.Pages[0].Strokes.Add(invalidStroke);
            AssertThrows<InvalidOperationException>(document.Validate, "Negative ink coordinates should be rejected.");
            invalidStroke.Points[0].X = double.NaN;
            AssertThrows<InvalidOperationException>(document.Validate, "Non-finite ink coordinates should be rejected.");

            document = BoardDocument.CreateNew();
            invalidStroke = BoardStroke.Create("#FF202733", 3);
            invalidStroke.Points.Add(new BoardStrokePoint { X = 10, Y = 10, Pressure = 1.1 });
            document.Pages[0].Strokes.Add(invalidStroke);
            AssertThrows<InvalidOperationException>(document.Validate, "Ink pressure above one should be rejected.");

            document = BoardDocument.CreateNew();
            var invalidGroup = BoardElement.CreateText(0, 0);
            invalidGroup.GroupId = " ";
            document.Pages[0].Elements.Add(invalidGroup);
            AssertThrows<InvalidOperationException>(document.Validate, "Whitespace-only group IDs should be rejected.");

            document = BoardDocument.CreateNew();
            var invalidTable = BoardElement.CreateTable(0, 0);
            invalidTable.Content = string.Join("|", Enumerable.Repeat("cell", 51));
            document.Pages[0].Elements.Add(invalidTable);
            AssertThrows<InvalidOperationException>(document.Validate, "Tables wider than 50 columns should be rejected.");

            document = BoardDocument.CreateNew();
            document.Pages[0].MatchActivity = new BoardMatchActivity
            {
                Pairs = new List<BoardMatchPair>
                {
                    new BoardMatchPair { Id = "only-one", Prompt = "问题", Answer = "答案" }
                }
            };
            AssertThrows<InvalidOperationException>(document.Validate,
                "Matching activities with fewer than two pairs should be rejected.");
        }

        private static void StrokePressureRoundTripsAndLegacyInkKeepsItsWidth()
        {
            string path = NewTemporaryPath();
            try
            {
                var document = BoardDocument.CreateNew("笔压笔迹");
                var stroke = BoardStroke.Create("#FF202733", 4);
                stroke.PressureSensitive = true;
                stroke.Points.Add(new BoardStrokePoint { X = 20, Y = 24, Pressure = 0.2 });
                stroke.Points.Add(new BoardStrokePoint { X = 80, Y = 96, Pressure = 0.8 });
                stroke.Points.Add(new BoardStrokePoint { X = 120, Y = 136, Pressure = 1 });
                document.Pages[0].Strokes.Add(stroke);

                var store = new BoardDocumentStore();
                store.Save(path, document);
                BoardStroke reopened = store.Open(path).Pages[0].Strokes.Single();
                Assert(reopened.PressureSensitive && reopened.Points[0].Pressure == 0.2 &&
                    reopened.Points[1].Pressure == 0.8 && reopened.Points[2].Pressure == 1,
                    "Pressure-sensitive ink did not preserve pressure across a courseware round trip.");

                var legacy = BoardDocument.CreateNew("旧版笔迹");
                legacy.SchemaVersion = 6;
                var legacyStroke = BoardStroke.Create("#FF202733", 4);
                legacyStroke.Points.Add(new BoardStrokePoint { X = 20, Y = 24, Pressure = 0 });
                legacyStroke.Points.Add(new BoardStrokePoint { X = 80, Y = 96, Pressure = 0.3 });
                legacy.Pages[0].Strokes.Add(legacyStroke);
                legacy.Validate();
                Assert(legacy.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                    legacy.Pages[0].Strokes[0].Points.All(point => point.Pressure == 1) &&
                    !legacy.Pages[0].Strokes[0].PressureSensitive,
                    "Legacy strokes must migrate to uniform-width rendering.");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        private static void LineEndpointsRoundTripAndLegacySchemaMigrates()
        {
            string path = NewTemporaryPath();
            try
            {
                var document = BoardDocument.CreateNew("方向线条");
                BoardElement arrow = BoardElement.CreateShape(BoardElementType.Arrow, 50, 60);
                arrow.Width = 280;
                arrow.Height = 160;
                arrow.LineStartX = 0;
                arrow.LineStartY = 0;
                arrow.LineEndX = 1;
                arrow.LineEndY = 1;
                arrow.LineDashStyle = BoardLineDashStyle.DashDotDot;
                arrow.LineStartHead = BoardLineHeadStyle.Diamond;
                arrow.LineEndHead = BoardLineHeadStyle.Oval;
                arrow.Opacity = 0.35;
                document.Pages[0].Elements.Add(arrow);
                var store = new BoardDocumentStore();
                store.Save(path, document);
                BoardElement reopened = store.Open(path).Pages[0].Elements.Single();
                Assert(reopened.LineStartX == 0 && reopened.LineStartY == 0 &&
                    reopened.LineEndX == 1 && reopened.LineEndY == 1 &&
                    reopened.LineDashStyle == BoardLineDashStyle.DashDotDot &&
                    reopened.LineStartHead == BoardLineHeadStyle.Diamond &&
                    reopened.LineEndHead == BoardLineHeadStyle.Oval &&
                    Math.Abs(reopened.Opacity - 0.35) < 0.0001,
                    "Directional line styles, opacity, or endpoints did not survive a document round trip.");

                var legacy = BoardDocument.CreateNew("旧版线条");
                legacy.SchemaVersion = 7;
                BoardElement oldArrow = BoardElement.CreateShape(BoardElementType.Arrow, 40, 40);
                oldArrow.LineStartX = 0;
                oldArrow.LineStartY = 0;
                oldArrow.LineEndX = 0;
                oldArrow.LineEndY = 0;
                oldArrow.StrokeThickness = 0;
                legacy.Pages[0].Elements.Add(oldArrow);
                legacy.Validate();
                Assert(legacy.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                    oldArrow.LineStartX == 0 && oldArrow.LineStartY == 1 &&
                    oldArrow.LineEndX == 1 && oldArrow.LineEndY == 0 &&
                    oldArrow.StrokeThickness == 3 &&
                    oldArrow.LineDashStyle == BoardLineDashStyle.Solid &&
                    oldArrow.LineStartHead == BoardLineHeadStyle.None &&
                    oldArrow.LineEndHead == BoardLineHeadStyle.Triangle,
                    "Schema 7 lines did not migrate to their established default geometry and style.");

                oldArrow.LineEndX = oldArrow.LineStartX;
                oldArrow.LineEndY = oldArrow.LineStartY;
                AssertThrows<InvalidOperationException>(legacy.Validate,
                    "A zero-length saved line should be rejected.");

                var legacyOpacity = BoardDocument.CreateNew("旧版对象透明度");
                legacyOpacity.SchemaVersion = 10;
                BoardElement oldShape = BoardElement.CreateShape(BoardElementType.Rectangle, 20, 20);
                oldShape.Opacity = 0;
                legacyOpacity.Pages[0].Elements.Add(oldShape);
                legacyOpacity.Validate();
                Assert(legacyOpacity.SchemaVersion == BoardDocument.CurrentSchemaVersion && oldShape.Opacity == 1,
                    "Schema 10 objects did not migrate to fully opaque rendering.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void HistoryScopesProtectEarlierChanges()
        {
            int value = 0, notifications = 0;
            var history = new CommandHistory();
            history.Changed += (sender, args) => notifications++;
            var increment = new UndoableCommand("increment", () => value++, () => value--);
            for (int i = 0; i < 300; i++) history.Execute(increment);
            history.Undo();
            int initial = notifications;
            history.BeginScope();
            history.Undo();
            history.Redo();
            Assert(value == 299 && !history.CanRedo && !history.CanUndo, "Prior edits leaked into an empty scope.");
            history.EndScope();
            Assert(notifications == initial && history.CanRedo && history.CanUndo, "An empty scope changed history.");
            history.BeginScope();
            history.ValidateApplied = () => "reject";
            Assert(!history.Execute(increment) && !history.CanRedo, "Rejected edits exposed the old redo branch.");
            history.ValidateApplied = null;
            history.Execute(increment);
            history.Execute(increment);
            history.Undo();
            history.Undo();
            history.Undo();
            Assert(value == 299 && !history.CanUndo && history.CanRedo, "History trimming moved the undo boundary.");
            history.Redo();
            history.Execute(increment);
            Assert(!history.CanRedo && value == 301, "A new scoped edit kept a stale redo branch.");
            for (int i = 0; i < 301; i++) history.Execute(increment);
            while (history.CanUndo) history.Undo();
            Assert(value == 302, "A trimmed scope did not retain the most recent 300 edits.");
            history.EndScope();
        }

        private static void CommandHistorySupportsUndoRedoAndBranching()
        {
            var history = new CommandHistory();
            int value = 0;
            var first = new UndoableCommand("set one", () => value = 1, () => value = 0);
            history.Execute(first);
            Assert(value == 1 && history.CanUndo, "Execute did not update command history.");
            history.Undo();
            Assert(value == 0 && history.CanRedo, "Undo did not restore the previous value.");
            history.Redo();
            Assert(value == 1 && !history.CanRedo, "Redo did not reapply the command.");
            history.Undo();
            history.Execute(new UndoableCommand("set two", () => value = 2, () => value = 0));
            Assert(value == 2 && !history.CanRedo, "A new command did not discard the redo branch.");
        }

        private static void ElementLayerOrderingSupportsUndoRedo()
        {
            var page = BoardPage.Create("图层测试");
            BoardElement first = BoardElement.CreateShape(BoardElementType.Rectangle, 0, 0);
            BoardElement second = BoardElement.CreateShape(BoardElementType.Ellipse, 0, 0);
            BoardElement third = BoardElement.CreateText(0, 0);
            page.Elements.Add(first);
            page.Elements.Add(second);
            page.Elements.Add(third);

            var history = new CommandHistory();
            history.Execute(new UndoableCommand("置顶",
                () => page.MoveElementToIndex(first.Id, 2),
                () => page.MoveElementToIndex(first.Id, 0)));
            Assert(page.Elements.Select(item => item.Id).SequenceEqual(new[] { second.Id, third.Id, first.Id }),
                "Moving an element to the top did not update its z-order.");

            history.Undo();
            Assert(page.Elements.Select(item => item.Id).SequenceEqual(new[] { first.Id, second.Id, third.Id }),
                "Undo did not restore the previous element order.");
            history.Redo();
            Assert(page.Elements.Select(item => item.Id).SequenceEqual(new[] { second.Id, third.Id, first.Id }),
                "Redo did not restore the reordered element order.");

            Assert(page.MoveElementToIndex(third.Id, 99), "Moving an element to an oversized index should clamp to the top.");
            Assert(page.Elements[2].Id == third.Id, "An oversized layer index did not clamp to the top.");
            Assert(!page.MoveElementToIndex("missing", 0), "A missing element should not change page order.");
        }

        private static void ElementLayoutAlignsAndDistributesObjects()
        {
            var first = BoardElement.CreateShape(BoardElementType.Rectangle, 0, 20);
            first.Width = 20;
            first.Height = 10;
            var second = BoardElement.CreateShape(BoardElementType.Rectangle, 40, 0);
            second.Width = 40;
            second.Height = 20;
            var third = BoardElement.CreateShape(BoardElementType.Rectangle, 180, 40);
            third.Width = 60;
            third.Height = 30;
            var elements = new[] { first, second, third };

            var centered = BoardElementLayout.Calculate(elements,
                BoardElementLayoutOperation.AlignCenterHorizontally).ToDictionary(item => item.ElementId);
            Assert(Math.Abs(centered[first.Id].Left + first.Width / 2 - 120) < 0.001 &&
                   Math.Abs(centered[second.Id].Left + second.Width / 2 - 120) < 0.001 &&
                   Math.Abs(centered[third.Id].Left + third.Width / 2 - 120) < 0.001,
                "Horizontal center alignment did not give all objects a shared center.");

            var distributed = BoardElementLayout.Calculate(elements,
                BoardElementLayoutOperation.DistributeHorizontally).ToDictionary(item => item.ElementId);
            double firstGap = distributed[second.Id].Left - (distributed[first.Id].Left + first.Width);
            double secondGap = distributed[third.Id].Left - (distributed[second.Id].Left + second.Width);
            Assert(Math.Abs(firstGap - secondGap) < 0.001 && Math.Abs(distributed[first.Id].Left) < 0.001 &&
                   Math.Abs(distributed[third.Id].Left + third.Width - 240) < 0.001,
                "Horizontal distribution did not preserve endpoints and equalize gaps.");

            var topAligned = BoardElementLayout.Calculate(elements,
                BoardElementLayoutOperation.AlignTop).ToDictionary(item => item.ElementId);
            Assert(Math.Abs(topAligned[first.Id].Top) < 0.001 && Math.Abs(topAligned[second.Id].Top) < 0.001 &&
                   Math.Abs(topAligned[third.Id].Top) < 0.001,
                "Top alignment did not place all objects on the same edge.");
            AssertThrows<ArgumentException>(() => BoardElementLayout.Calculate(elements.Take(2),
                BoardElementLayoutOperation.DistributeVertically),
                "Vertical distribution should require at least three objects.");
        }

        private static void RasterPdfWriterProducesMultiplePagesWithValidCrossReferences()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                RasterPdfWriter.Write(path, 2, pageIndex => new RasterPdfPage
                {
                    PixelWidth = 2,
                    PixelHeight = 3,
                    WidthPoints = 72,
                    HeightPoints = 108,
                    JpegData = new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }
                });

                byte[] bytes = File.ReadAllBytes(path);
                string pdf = Encoding.ASCII.GetString(bytes);
                Assert(pdf.StartsWith("%PDF-1.4", StringComparison.Ordinal), "PDF header was not written.");
                Assert(CountOccurrences(pdf, "/Type /Page /Parent") == 2,
                    "The PDF did not contain the requested number of pages.");

                int startXrefMarker = pdf.LastIndexOf("startxref\n", StringComparison.Ordinal);
                Assert(startXrefMarker >= 0, "PDF startxref marker was missing.");
                int offsetStart = startXrefMarker + "startxref\n".Length;
                int offsetEnd = pdf.IndexOf('\n', offsetStart);
                long xrefOffset;
                Assert(long.TryParse(pdf.Substring(offsetStart, offsetEnd - offsetStart), out xrefOffset),
                    "PDF cross-reference offset was invalid.");
                Assert(xrefOffset >= 0 && xrefOffset < bytes.Length &&
                       pdf.Substring((int)xrefOffset, 5) == "xref\n",
                    "PDF cross-reference offset did not point to the xref table.");
                Assert(!File.Exists(path + ".tmp"), "PDF temporary file was left behind after success.");
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(path + ".tmp");
            }
        }

        private static void RasterPdfWriterRejectsInvalidPagesAndPreservesExistingOutput()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                File.WriteAllText(path, "existing pdf contents");
                AssertThrows<InvalidDataException>(() => RasterPdfWriter.Write(path, 1, pageIndex =>
                    new RasterPdfPage
                    {
                        PixelWidth = 10,
                        PixelHeight = 10,
                        WidthPoints = 72,
                        HeightPoints = 72,
                        JpegData = new byte[] { 1, 2, 3, 4 }
                    }), "An invalid JPEG page should be rejected.");
                Assert(File.ReadAllText(path) == "existing pdf contents",
                    "A failed export replaced the existing destination file.");
                Assert(!File.Exists(path + ".tmp"), "Temporary PDF was left behind after invalid page data.");

                AssertThrows<ArgumentOutOfRangeException>(() => RasterPdfWriter.Write(path, 0,
                    pageIndex => null), "A PDF with zero pages should be rejected.");
                AssertThrows<InvalidOperationException>(() => RasterPdfWriter.Write(path, 2, pageIndex =>
                {
                    if (pageIndex == 1) throw new InvalidOperationException("simulated rendering failure");
                    return new RasterPdfPage
                    {
                        PixelWidth = 1,
                        PixelHeight = 1,
                        WidthPoints = 72,
                        HeightPoints = 72,
                        JpegData = new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }
                    };
                }), "A rendering failure should abort the PDF export.");
                Assert(File.ReadAllText(path) == "existing pdf contents",
                    "A rendering failure replaced the existing destination file.");
                Assert(!File.Exists(path + ".tmp"), "Temporary PDF was left behind after rendering failure.");
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(path + ".tmp");
            }
        }

        private static void MatchActivitySessionTracksMatchesAndReplay()
        {
            var activity = new BoardMatchActivity
            {
                Pairs = new List<BoardMatchPair>
                {
                    new BoardMatchPair { Id = "pair-1", Prompt = "太阳", Answer = "恒星" },
                    new BoardMatchPair { Id = "pair-2", Prompt = "地球", Answer = "行星" },
                    new BoardMatchPair { Id = "pair-3", Prompt = "水", Answer = "H₂O" }
                }
            };
            var session = new MatchActivitySession(activity, new Random(7));
            Assert(session.ShuffledAnswers.Select(pair => pair.Id).OrderBy(id => id)
                    .SequenceEqual(activity.Pairs.Select(pair => pair.Id).OrderBy(id => id)),
                "Shuffling the answer cards changed or lost a matching pair.");
            Assert(session.TryMatch("pair-1", "pair-2") == MatchAttemptResult.Incorrect &&
                   session.CompletedPairCount == 0 && session.Score == 0 && session.Correct == false &&
                   session.Feedback.Contains("不对应"),
                "An incorrect selection should report feedback without scoring a pair.");
            Assert(session.TryMatch("pair-1", "pair-1") == MatchAttemptResult.Correct &&
                   session.IsMatched("pair-1") && session.CompletedPairCount == 1 && session.Score == 1 &&
                   session.Correct == true,
                "A correct selection did not mark its pair as completed.");
            Assert(session.TryMatch("pair-1", "pair-1") == MatchAttemptResult.AlreadyMatched &&
                   session.CompletedPairCount == 1,
                "A completed pair should not count twice.");
            Assert(session.TryMatch("pair-2", "pair-2") == MatchAttemptResult.Correct &&
                   session.TryMatch("pair-3", "pair-3") == MatchAttemptResult.Completed,
                "The final correct selection did not complete the activity.");

            session.Restart();
            Assert(session.CompletedPairCount == 0 && !session.IsMatched("pair-1") && session.Score == 0 &&
                   session.Feedback.Length == 0 && session.ShuffledAnswers.Select(pair => pair.Id).Distinct().Count() == activity.Pairs.Count,
                "Restarting the activity did not reset match state and answer cards.");
        }

        private static void ChoiceActivitiesRoundTripAndValidateAnswers()
        {
            string path = NewTemporaryPath();
            try
            {
                var document = BoardDocument.CreateNew("选择题课件");
                document.Pages[0].ChoiceActivity = new BoardChoiceActivity
                {
                    Theme = 2,
                    ShowTime = false,
                    Questions = new List<BoardChoiceQuestion>
                    {
                        new BoardChoiceQuestion
                        {
                            Id = "question-1",
                            Prompt = "水的化学式是什么？",
                            Options = new List<BoardChoiceOption>
                            {
                                new BoardChoiceOption { Id = "option-a", Text = "H₂O" },
                                new BoardChoiceOption { Id = "option-b", Text = "CO₂" },
                                new BoardChoiceOption { Id = "option-c", Text = "O₂" }
                            },
                            CorrectOptionId = "option-a"
                        },
                        new BoardChoiceQuestion
                        {
                            Id = "question-2",
                            Prompt = "2 + 2 = ?",
                            Options = new List<BoardChoiceOption>
                            {
                                new BoardChoiceOption { Id = "option-d", Text = "3" },
                                new BoardChoiceOption { Id = "option-e", Text = "4" }
                            },
                            CorrectOptionId = "option-e"
                        }
                    }
                };

                var store = new BoardDocumentStore();
                store.Save(path, document);
                BoardChoiceActivity reopened = store.Open(path).Pages[0].ChoiceActivity;
                Assert(reopened != null && reopened.Questions.Count == 2 &&
                    reopened.Questions[0].Options.Count == 3 &&
                    reopened.Questions[0].CorrectOptionId == "option-a" &&
                    reopened.Questions[1].Options[1].Text == "4" && reopened.Theme == 2 && !reopened.ShowTime,
                    "Choice activity settings did not survive saving and reopening a courseware package.");

                var session = new ChoiceActivitySession(reopened, new Random(2));
                Assert(session.Choose("option-b") && session.Answered && session.Score == 0 &&
                    session.Correct == false && session.Feedback.Contains("H₂O"),
                    "Choice session did not share scoring and feedback behavior.");
                Assert(session.Next() && session.Index == 1 && !session.Answered && session.Feedback.Length == 0,
                    "Choice session did not advance and clear feedback.");
                Assert(session.Choose("option-e") && session.Next() && session.Complete && session.Score == 1,
                    "Choice session did not finish with the accumulated score.");
                session.Restart();
                Assert(!session.Complete && session.Index == 0 && session.Score == 0 && !session.Answered,
                    "Choice session replay did not reset the run state.");

                reopened.Questions[0].CorrectOptionId = "missing-option";
                BoardDocument invalid = BoardDocument.CreateNew("不正确答案");
                invalid.Pages[0].ChoiceActivity = reopened;
                AssertThrows<InvalidOperationException>(invalid.Validate,
                    "Choice activities must reject answer IDs that do not reference an option.");

                reopened.Questions[0].CorrectOptionId = "option-a";
                reopened.Questions[0].Options.Add(new BoardChoiceOption { Id = "option-f", Text = "extra" });
                reopened.Questions[0].Options.Add(new BoardChoiceOption { Id = "option-g", Text = "too many" });
                invalid.Pages[0].ChoiceActivity = reopened;
                AssertThrows<InvalidOperationException>(invalid.Validate,
                    "Choice questions must reject more than four options.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void PictureSettingsValidation()
        {
            var doc = BoardDocument.CreateNew();
            doc.SchemaVersion = 14;
            var shape = BoardElement.CreateShape(BoardElementType.Rectangle, 10, 20);
            doc.Pages[0].Elements.Add(shape);
            doc.Validate();
            Assert(doc.SchemaVersion == BoardDocument.CurrentSchemaVersion && shape.Picture == null, "Pre-picture documents must remain unedited.");
            shape.Picture = new PictureSettings();
            AssertThrows<InvalidOperationException>(doc.Validate, "Picture settings attached to a rectangle.");
            foreach (var invalid in new[] { new PictureSettings { X = .3 }, new PictureSettings { Height = 0 },
                new PictureSettings { Width = double.NaN }, new PictureSettings { BorderWidth = 25 },
                new PictureSettings { CornerRadius = double.PositiveInfinity }, new PictureSettings { TransparentColor = "#GGG000" },
                new PictureSettings { BorderColor = null }, new PictureSettings { Tolerance = 101 } })
                AssertThrows<InvalidOperationException>(invalid.Validate, "Invalid picture settings accepted.");
        }

        private static void AnimationSettingsRoundTripAndValidate()
        {
            string path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                using (var file = File.Create(path))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "manifest.json",
                        "{\"SchemaVersion\":12,\"DocumentId\":\"v12\",\"Title\":\"无动画\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1}");
                    WriteEntry(archive, "pages/page-0001.json", "{\"Id\":\"page1\",\"Title\":\"页面\",\"Elements\":[]}");
                }
                BoardDocument document = store.Open(path);
                BoardPage page = document.Pages.Single();
                Assert(document.SourceSchemaVersion == 12 && document.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                    page.Transition == BoardTransition.None && page.Animations.Count == 0,
                    "A schema 12 page should have no animations or transition.");
                AssertThrows<IOException>(() => store.SaveFromEditor(path, document), "The old file must be protected.");
                page.Transition = BoardTransition.Wipe;
                var answer = BoardElement.CreateText(60, 100);
                var button = BoardElement.CreateShape(BoardElementType.Ellipse, 110, 200);
                button.Interaction = new BoardInteraction { Action = InteractionAction.Toggle, TargetId = answer.Id };
                answer.InitiallyHidden = true;
                page.Elements.AddRange(new[] { answer, button });
                long initialSize = DocumentCapacity.EstimatePageBytes(page);
                var movement = new BoardAnimation
                {
                    TargetId = button.Id, Effect = AnimationEffect.Path, Trigger = AnimationTrigger.AfterPrevious,
                    DurationMs = 250, DelayMs = 400, OffsetX = 20, OffsetY = -10, Scale = 2, Degrees = 180,
                    Path = new List<MotionPoint> { new MotionPoint(), new MotionPoint { X = 45, Y = -90 } }
                };
                page.Animations.Add(new BoardAnimation { TargetId = answer.Id, Effect = AnimationEffect.FadeIn });
                page.Animations.Add(movement);
                Assert(DocumentCapacity.EstimatePageBytes(page) > initialSize, "Animation payload did not count towards capacity.");
                store.Save(path, document);
                var opened = store.Open(path).Pages[0];
                var animation = opened.Animations[1];
                Assert(opened.Transition == BoardTransition.Wipe && opened.Animations[0].IsEntrance &&
                    opened.Elements[0].InitiallyHidden && opened.Elements[1].Interaction.TargetId == answer.Id &&
                    opened.Elements[1].Interaction.Action == InteractionAction.Toggle &&
                    animation.TargetId == button.Id && animation.Effect == AnimationEffect.Path &&
                    animation.Trigger == AnimationTrigger.AfterPrevious && animation.DelayMs == 400 && animation.DurationMs == 250 &&
                    animation.Path[1].Y == -90 && animation.OffsetX == 20 && animation.Degrees == 180 && animation.Scale == 2,
                    "Lost stored transition, trigger, motion or interaction settings.");
                var duplicate = animation.Clone(new Dictionary<string, string> { [button.Id] = "copy" });
                duplicate.Path[1].Y = 30;
                Assert(duplicate.TargetId == "copy" && animation.Path[1].Y == -90, "Motion paths share mutable points.");
                movement.DelayMs = -1;
                AssertThrows<InvalidOperationException>(document.Validate, "Negative delays must be rejected.");
                movement.DelayMs = 0;
                movement.Path[0].Y = double.NaN;
                AssertThrows<InvalidOperationException>(document.Validate, "Invalid path coordinates must be rejected.");
                movement.Path[0].Y = 0;
                page.Transition = (BoardTransition)99;
                AssertThrows<InvalidOperationException>(document.Validate, "Invalid transitions must be rejected.");
                page.Transition = BoardTransition.None;
                button.Interaction.TargetId = null;
                AssertThrows<InvalidOperationException>(document.Validate, "A toggle needs a target.");
                button.Interaction = null;
                page.Animations = Enumerable.Repeat(movement, DocumentCapacity.MaximumAnimationsPerPage + 1).ToList();
                Assert(DocumentCapacity.GetError(document) != null, "Animation count limit not enforced during editing.");
                AssertThrows<InvalidOperationException>(document.Validate, "Animation count limit not enforced on load.");
            }
            finally { DeleteIfExists(path); }
        }

        private static int CountOccurrences(string value, string token)
        {
            int count = 0;
            int position = 0;
            while ((position = value.IndexOf(token, position, StringComparison.Ordinal)) >= 0)
            {
                count++;
                position += token.Length;
            }
            return count;
        }

        private static string NewTemporaryPath()
        {
            return Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wboard");
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertThrows<TException>(Action action, string message) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }

            throw new InvalidOperationException(message);
        }
    }
}

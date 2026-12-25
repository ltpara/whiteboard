using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void RunCodeReviewRegressionTests()
        {
            BoardDocumentStoreReadJsonEnforcesActualDecompressedSize();
            BoardDocumentStoreSaveFromEditorOverwritesCorruptAndEmptyFiles();
            PowerPointImporterHandlesNullAnimationColorDeepRecursionAndClamping();
            RollingLogTruncationNeverSplitsSurrogatePairs();
            CoursewareFileManagerRejectsWindowsReservedDeviceNames();
            BoardAnimationDeserializationDefaultsColorJumpProgress();
            BoardDocumentLegacyMigrationsGuardNullPages();
            RecoveryStoreDoesNotLeakOrphanedLockFiles();
        }

        private static void BoardDocumentStoreReadJsonEnforcesActualDecompressedSize()
        {
            string path = NewTemporaryPath();
            try
            {
                int oversizedLength = (int)DocumentCapacity.MaximumManifestBytes + 64 * 1024;
                string payload = "{\"SchemaVersion\":" + BoardDocument.CurrentSchemaVersion +
                    ",\"DocumentId\":\"bomb\",\"Title\":\"" + new string(' ', oversizedLength) +
                    "\",\"CanvasWidth\":960,\"CanvasHeight\":540,\"PageCount\":1}";
                byte[] utf8 = Encoding.UTF8.GetBytes(payload);

                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    var entry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                    using (var entryStream = entry.Open())
                        entryStream.Write(utf8, 0, utf8.Length);
                    WriteEntry(archive, "pages/page-0001.json",
                        "{\"Id\":\"p1\",\"Title\":\"页面 1\",\"BackgroundColor\":\"#FFFFFFFF\",\"Elements\":[]}");
                }

                // Forge the ZIP uncompressed size headers to a tiny value while keeping the oversized deflated stream.
                byte[] zipBytes = File.ReadAllBytes(path);
                int forgedSize = 64;
                int patchedHeaders = 0;
                for (int i = 0; i <= zipBytes.Length - 30; i++)
                {
                    if (zipBytes[i] == 0x50 && zipBytes[i + 1] == 0x4B && zipBytes[i + 2] == 0x03 && zipBytes[i + 3] == 0x04)
                    {
                        int uncompressed = BitConverter.ToInt32(zipBytes, i + 22);
                        if (uncompressed == utf8.Length)
                        {
                            Array.Copy(BitConverter.GetBytes(forgedSize), 0, zipBytes, i + 22, 4);
                            patchedHeaders++;
                        }
                    }
                    else if (i <= zipBytes.Length - 46 &&
                        zipBytes[i] == 0x50 && zipBytes[i + 1] == 0x4B && zipBytes[i + 2] == 0x01 && zipBytes[i + 3] == 0x02)
                    {
                        int uncompressed = BitConverter.ToInt32(zipBytes, i + 24);
                        if (uncompressed == utf8.Length)
                        {
                            Array.Copy(BitConverter.GetBytes(forgedSize), 0, zipBytes, i + 24, 4);
                            patchedHeaders++;
                        }
                    }
                }
                Assert(patchedHeaders >= 2, "Failed to forge ZIP headers for actual-size test.");
                File.WriteAllBytes(path, zipBytes);

                var store = new BoardDocumentStore();
                AssertThrows<InvalidDataException>(() => store.ReadSummary(path),
                    "ReadJson did not enforce actual decompressed byte limit on a forged ZIP entry.");
                AssertThrows<InvalidDataException>(() => store.Open(path),
                    "Open did not enforce actual decompressed byte limit on a forged ZIP entry.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void BoardDocumentStoreSaveFromEditorOverwritesCorruptAndEmptyFiles()
        {
            string emptyPath = NewTemporaryPath();
            string corruptPath = NewTemporaryPath();
            try
            {
                File.WriteAllBytes(emptyPath, new byte[0]);
                File.WriteAllText(corruptPath, "not-a-zip-file");

                var store = new BoardDocumentStore();
                store.SaveFromEditor(emptyPath, BoardDocument.CreateNew("覆盖空文件"));
                store.SaveFromEditor(corruptPath, BoardDocument.CreateNew("覆盖损坏文件"));

                Assert(store.Open(emptyPath).Title == "覆盖空文件",
                    "SaveFromEditor failed to overwrite a 0-byte .wboard file.");
                Assert(store.Open(corruptPath).Title == "覆盖损坏文件",
                    "SaveFromEditor failed to overwrite a corrupted .wboard file.");
            }
            finally
            {
                DeleteIfExists(emptyPath);
                DeleteIfExists(corruptPath);
            }
        }

        private static void PowerPointImporterHandlesNullAnimationColorDeepRecursionAndClamping()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pptx");
            const string presentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string drawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
            const string mathNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/math";
            const string officeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

            try
            {
                // Build deeply nested groups (> 70 levels)
                var deepGroupOpen = new StringBuilder();
                var deepGroupClose = new StringBuilder();
                for (int i = 0; i < 72; i++)
                {
                    deepGroupOpen.Append("<p:grpSp><p:nvGrpSpPr><p:cNvPr id='").Append(100 + i)
                        .Append("' name='g'/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>")
                        .Append("<p:grpSpPr><a:xfrm><a:off x='0' y='0'/><a:ext cx='1000' cy='1000'/>")
                        .Append("<a:chOff x='0' y='0'/><a:chExt cx='1000' cy='1000'/></a:xfrm></p:grpSpPr>");
                    deepGroupClose.Insert(0, "</p:grpSp>");
                }
                string deepGroupXml = deepGroupOpen +
                    "<p:sp><p:nvSpPr><p:cNvPr id='500' name='deep'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                    "<p:spPr><a:xfrm><a:off x='10' y='10'/><a:ext cx='100' cy='100'/></a:xfrm><a:prstGeom prst='rect'/></p:spPr></p:sp>" +
                    deepGroupClose;

                // Build deeply nested math (> 70 levels)
                var deepMath = new StringBuilder();
                for (int i = 0; i < 72; i++) deepMath.Append("<m:rad><m:e>");
                deepMath.Append("<m:r><m:t>x</m:t></m:r>");
                for (int i = 0; i < 72; i++) deepMath.Append("</m:e></m:rad>");

                // Build gradient with 40 out-of-range stops and extreme line width
                var gradientStops = new StringBuilder();
                for (int i = 0; i < 40; i++)
                {
                    int pos = -20000 + i * 4000;
                    gradientStops.Append("<a:gs pos='").Append(pos).Append("'><a:srgbClr val='112233'/></a:gs>");
                }

                // Build custom vector with > 2048 points
                var hugePath = new StringBuilder("<a:moveTo><a:pt x='0' y='0'/></a:moveTo>");
                for (int i = 1; i <= 2100; i++)
                    hugePath.Append("<a:lnTo><a:pt x='").Append(i % 100).Append("' y='").Append((i * 3) % 100).Append("'/></a:lnTo>");
                hugePath.Append("<a:close/>");

                string slideXml =
                    "<p:sld xmlns:p='" + presentationNamespace + "' xmlns:a='" + drawingNamespace + "' xmlns:m='" + mathNamespace + "'><p:cSld><p:spTree>" +
                    "<p:nvGrpSpPr/><p:grpSpPr/>" +
                    // 1. Shape with out-of-range gradient stops and extreme border thickness + theme color
                    "<p:sp><p:nvSpPr><p:cNvPr id='1' name='ClampedGrad'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                    "<p:spPr><a:xfrm><a:off x='960' y='540'/><a:ext cx='1920' cy='1080'/></a:xfrm>" +
                    "<a:gradFill><a:gsLst>" + gradientStops + "</a:gsLst><a:lin ang='0'/></a:gradFill>" +
                    "<a:ln w='91440000'><a:solidFill><a:schemeClr val='accent1'/></a:solidFill></a:ln>" +
                    "<a:prstGeom prst='rect'/></p:spPr></p:sp>" +
                    // 2. Open vector (leftBrace) with gradFill (must not assign Appearance)
                    "<p:sp><p:nvSpPr><p:cNvPr id='2' name='OpenGrad'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                    "<p:spPr><a:xfrm><a:off x='100' y='100'/><a:ext cx='500' cy='500'/></a:xfrm>" +
                    "<a:gradFill><a:gsLst><a:gs pos='0'><a:srgbClr val='112233'/></a:gs><a:gs pos='100000'><a:srgbClr val='445566'/></a:gs></a:gsLst></a:gradFill>" +
                    "<a:prstGeom prst='leftBrace'/></p:spPr></p:sp>" +
                    // 3. Text with out-of-range indents
                    "<p:sp><p:nvSpPr><p:cNvPr id='3' name='IndentedText'/><p:cNvSpPr txBox='1'/><p:nvPr/></p:nvSpPr>" +
                    "<p:spPr><a:xfrm><a:off x='100' y='100'/><a:ext cx='1000' cy='500'/></a:xfrm></p:spPr>" +
                    "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:pPr marL='99999999' indent='-99999999'/><a:r><a:t>Clamped</a:t></a:r></a:p></p:txBody></p:sp>" +
                    // 4. Custom vector exceeding 2048 points (must be skipped)
                    "<p:sp><p:nvSpPr><p:cNvPr id='4' name='TooManyPts'/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" +
                    "<p:spPr><a:xfrm><a:off x='100' y='100'/><a:ext cx='500' cy='500'/></a:xfrm>" +
                    "<a:custGeom><a:pathLst><a:path w='100' h='100'>" + hugePath + "</a:path></a:pathLst></a:custGeom></p:spPr></p:sp>" +
                    // 5. Deeply nested math formula
                    "<p:sp><p:nvSpPr><p:cNvPr id='5' name='DeepMath'/><p:cNvSpPr txBox='1'/><p:nvPr/></p:nvSpPr>" +
                    "<p:spPr><a:xfrm><a:off x='100' y='100'/><a:ext cx='500' cy='500'/></a:xfrm></p:spPr>" +
                    "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><m:oMath>" + deepMath + "</m:oMath></a:p></p:txBody></p:sp>" +
                    // 6. Deeply nested groups
                    deepGroupXml +
                    "</p:spTree></p:cSld>" +
                    // Animations: null color value, extreme move/scale/rotation, divide-by-zero expression, #ppt_x absolute target
                    "<p:timing><p:tnLst><p:par><p:cTn id='1' dur='indefinite'><p:childTnLst>" +
                    "<p:par><p:cTn id='2' dur='500'><p:childTnLst>" +
                    "<p:anim><p:cBhvr><p:cTn id='3' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl><p:attrNameLst><p:attrName>style.color</p:attrName></p:attrNameLst></p:cBhvr>" +
                    "<p:tavLst><p:tav tm='0'><p:val><p:clrVal/></p:val></p:tav><p:tav tm='100000'><p:val/></p:tav></p:tavLst></p:anim>" +
                    "<p:anim><p:cBhvr><p:cTn id='4' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName></p:attrNameLst></p:cBhvr>" +
                    "<p:tavLst><p:tav tm='0'><p:val><p:strVal val='#ppt_x'/></p:val></p:tav><p:tav tm='100000'><p:val><p:strVal val='0.5'/></p:val></p:tav></p:tavLst></p:anim>" +
                    "<p:anim><p:cBhvr><p:cTn id='5' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl><p:attrNameLst><p:attrName>ppt_w</p:attrName></p:attrNameLst></p:cBhvr>" +
                    "<p:tavLst><p:tav tm='0'><p:val><p:strVal val='#ppt_w'/></p:val></p:tav><p:tav tm='100000'><p:val><p:strVal val='0.000001'/></p:val></p:tav></p:tavLst></p:anim>" +
                    "<p:anim><p:cBhvr><p:cTn id='6' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl><p:attrNameLst><p:attrName>style.rotation</p:attrName></p:attrNameLst></p:cBhvr>" +
                    "<p:tavLst><p:tav tm='0'><p:val><p:strVal val='-99999'/></p:val></p:tav><p:tav tm='100000'><p:val><p:strVal val='99999'/></p:val></p:tav></p:tavLst></p:anim>" +
                    "<p:anim><p:cBhvr><p:cTn id='7' dur='500'/><p:tgtEl><p:spTgt spid='1'/></p:tgtEl><p:attrNameLst><p:attrName>ppt_y</p:attrName></p:attrNameLst></p:cBhvr>" +
                    "<p:tavLst><p:tav tm='0'><p:val><p:strVal val='1/0'/></p:val></p:tav><p:tav tm='100000'><p:val><p:strVal val='0.5'/></p:val></p:tav></p:tavLst></p:anim>" +
                    "</p:childTnLst></p:cTn></p:par>" +
                    "</p:childTnLst></p:cTn></p:par></p:tnLst></p:timing></p:sld>";

                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, false))
                {
                    WriteEntry(archive, "ppt/presentation.xml",
                        "<p:presentation xmlns:p='" + presentationNamespace + "' xmlns:r='" + officeRelationships + "'><p:sldSz cx='9600' cy='5400'/><p:sldIdLst><p:sldId id='1' r:id='rId1'/></p:sldIdLst></p:presentation>");
                    WriteEntry(archive, "ppt/_rels/presentation.xml.rels",
                        "<Relationships xmlns='" + packageRelationships + "'><Relationship Id='rId1' Type='" + officeRelationships + "/slide' Target='slides/slide1.xml'/></Relationships>");
                    WriteEntry(archive, "ppt/slides/slide1.xml", slideXml);
                    // Use backslash path for theme entry to test normalized theme lookup.
                    WriteEntry(archive, @"ppt\theme\theme1.xml",
                        "<a:theme xmlns:a='" + drawingNamespace + "'><a:themeElements><a:clrScheme name='test'>" +
                        "<a:accent1><a:srgbClr val='12AB34'/></a:accent1></a:clrScheme>" +
                        "<a:fontScheme name='test'><a:majorFont><a:latin typeface='Arial'/></a:majorFont><a:minorFont><a:latin typeface='Arial'/></a:minorFont></a:fontScheme></a:themeElements></a:theme>");
                }

                PowerPointImportResult result = PowerPointImporter.Import(path);
                try
                {
                    BoardPage page = result.Document.Pages[0];
                    BoardElement gradRect = page.Elements.Single(element => element.Type == BoardElementType.Rectangle);
                    Assert(gradRect.Appearance != null && gradRect.Appearance.Thickness <= 24 &&
                        gradRect.Appearance.GradientStops.Count == 32 &&
                        gradRect.Appearance.GradientStops.All(stop => stop.Offset >= 0 && stop.Offset <= 1) &&
                        gradRect.Appearance.Outline == "#FF12AB34",
                        "Gradient clamping or backslash-normalized theme loading failed.");

                    BoardElement openBrace = page.Elements.Single(element => element.Type == BoardElementType.Vector);
                    Assert(!openBrace.IsClosedShape && openBrace.Appearance == null,
                        "Open vector shape must not receive ShapeAppearance.");

                    BoardElement indentedText = page.Elements.Single(element => element.Type == BoardElementType.Text);
                    BoardTextParagraph paragraph = indentedText.RichText.Paragraphs[0];
                    Assert(paragraph.LeftIndent == 2000 && paragraph.FirstLineIndent == -2000,
                        "Paragraph indents were not clamped to BoardRichText limits.");

                    BoardAnimation move = page.Animations.Single(animation => animation.Effect == AnimationEffect.Move);
                    // Rectangle Left=96, Width=192 -> center X = 192 -> #ppt_x = 192/960 = 0.2 -> delta to 0.5 is 0.3 * 960 = 288
                    Assert(Math.Abs(move.OffsetX - 288) < 0.01,
                        "Expression #ppt_x did not evaluate to the shape center position.");

                    BoardAnimation scale = page.Animations.Single(animation => animation.Effect == AnimationEffect.Scale);
                    Assert(scale.Scale >= 0.01, "Scale animation was not clamped to >= 0.01.");

                    BoardAnimation rotate = page.Animations.Single(animation => animation.Effect == AnimationEffect.Rotate);
                    Assert(rotate.DegreesFrom == -3600 && rotate.Degrees == 3600,
                        "Rotation animation was not clamped to [-3600, 3600].");

                    Assert(result.SkippedItemKinds.ContainsKey("grpSpDepth") &&
                        result.SkippedItemKinds.ContainsKey("animationProperty:style.color"),
                        "Deep group recursion or null animation color was not skipped cleanly.");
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

        private static void RollingLogTruncationNeverSplitsSurrogatePairs()
        {
            string directory = Path.Combine(Path.GetTempPath(), "WhiteboardLogSurrogate-" + Guid.NewGuid().ToString("N"));
            try
            {
                string emojiPayload = string.Concat(Enumerable.Repeat("\uD83D\uDE00", 40));
                var strictUtf8 = new UTF8Encoding(false, true);
                for (int maxBytes = 64; maxBytes <= 72; maxBytes++)
                {
                    string subDir = Path.Combine(directory, "size-" + maxBytes);
                    var log = new RollingLog(subDir, maxBytes, 1);
                    log.Write("info", emojiPayload);
                    byte[] rawBytes = File.ReadAllBytes(log.CurrentLogPath);
                    Assert(rawBytes.Length <= maxBytes, "Truncated surrogate log exceeded maximum byte limit.");
                    string decoded = strictUtf8.GetString(rawBytes);
                    Assert(!decoded.Contains("\uFFFD") && decoded.Contains("[log entry truncated]"),
                        "Truncated log contained invalid UTF-8 or replacement character.");
                }
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void CoursewareFileManagerRejectsWindowsReservedDeviceNames()
        {
            string directory = Path.Combine(Path.GetTempPath(), "WhiteboardReserved-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string sourcePath = Path.Combine(directory, "正常课件.wboard");
                new BoardDocumentStore().Save(sourcePath, BoardDocument.CreateNew("正常课件"));
                var manager = new CoursewareFileManager();

                foreach (string reserved in new[] { "CON", "con", "PRN", "AUX", "NUL", "nul.backup", "COM1", "com9.extra", "LPT1", "lpt9" })
                {
                    AssertThrows<ArgumentException>(() => manager.Rename(sourcePath, reserved),
                        "Reserved Windows device name was not rejected: " + reserved);
                }
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void BoardAnimationDeserializationDefaultsColorJumpProgress()
        {
            var serializer = new DataContractJsonSerializer(typeof(BoardAnimation));
            string json = "{\"TargetId\":\"el-1\",\"Effect\":14,\"Scale\":1.25,\"ColorFrom\":\"#FF112233\",\"ColorTo\":\"#FF445566\"}";
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var animation = (BoardAnimation)serializer.ReadObject(stream);
                Assert(animation.ColorJumpProgress == 1 && animation.WipeSpokes == 1,
                    "BoardAnimation deserialization did not initialize ColorJumpProgress and WipeSpokes to 1.");
                animation.Validate();
            }
        }

        private static void BoardDocumentLegacyMigrationsGuardNullPages()
        {
            foreach (int schemaVersion in new[] { 10, 19, 25 })
            {
                var document = new BoardDocument
                {
                    SchemaVersion = schemaVersion,
                    Id = "legacy-null-pages",
                    Title = "空页面列表",
                    CanvasWidth = 960,
                    CanvasHeight = 540,
                    Pages = null
                };
                AssertThrows<InvalidOperationException>(document.Validate,
                    "Legacy migration for schema " + schemaVersion + " threw an unexpected exception instead of InvalidOperationException.");
            }
        }

        private static void RecoveryStoreDoesNotLeakOrphanedLockFiles()
        {
            string directory = Path.Combine(Path.GetTempPath(), "WhiteboardRecoveryLock-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string snapshotPath;
                using (var recovery = new RecoveryStore(directory))
                {
                    recovery.Save(BoardDocument.CreateNew("lease test"));
                    snapshotPath = recovery.RecoveryPath;
                    Assert(File.Exists(snapshotPath + ".lock"), "Active lease did not create a lock file.");
                }
                Assert(!File.Exists(snapshotPath + ".lock"), "Disposing RecoveryStore left an orphaned .lock file.");
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}

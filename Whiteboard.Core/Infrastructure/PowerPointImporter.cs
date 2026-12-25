using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class PowerPointImportResult
    {
        public BoardDocument Document { get; internal set; }
        public int SkippedItemCount { get; internal set; }
        public IReadOnlyList<int> SkippedItemPages { get; internal set; }
        public IReadOnlyList<int> ApproximateLayoutPages { get; internal set; }
        public IReadOnlyDictionary<string, int> SkippedItemKinds { get; internal set; }
    }

    /// <summary>
    /// Imports the editable subset of PresentationML that maps to whiteboard objects.
    /// The package is read in place and no package entries are extracted to disk.
    /// </summary>
    public sealed class PowerPointImporter
    {
        private const long EmuPerInch = 914400;
        private const long MaximumPackageLength = 250L * 1024 * 1024;
        private const int MaximumXmlPartLength = 16 * 1024 * 1024;
        private const long MaximumImageLength = 20L * 1024 * 1024;
        private const int MaximumRecursionDepth = 64;
        private const string PresentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
        private const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private const string MathNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/math";
        private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string PackageRelationshipNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string ContentTypeNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

        private static readonly XNamespace P = PresentationNamespace;
        private static readonly XNamespace A = DrawingNamespace;
        private static readonly XNamespace M = MathNamespace;
        private static readonly XNamespace R = RelationshipNamespace;
        private static readonly XNamespace Rel = PackageRelationshipNamespace;
        private static readonly XNamespace Ct = ContentTypeNamespace;

        private readonly Dictionary<string, ZipArchiveEntry> _entries;
        private readonly Dictionary<string, string> _defaultContentTypes;
        private readonly Dictionary<string, string> _overrideContentTypes;
        private Dictionary<string, string> _themeColors;
        private readonly Dictionary<string, Dictionary<string, string>> _themeColorsByPart =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> _themeFontsByPart =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        private Dictionary<string, string> _themeFonts;
        private readonly Dictionary<string, string> _assetIdsByPart = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _mediaIdsByPart = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlaceholderMap> _layouts = new Dictionary<string, PlaceholderMap>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlaceholderMap> _masters = new Dictionary<string, PlaceholderMap>(StringComparer.Ordinal);
        private readonly List<BoardAsset> _assets = new List<BoardAsset>();
        private BoardDocument _document;
        private double _scale;
        private int _skippedItemCount;
        private readonly Dictionary<string, int> _skippedItemKinds = new Dictionary<string, int>(StringComparer.Ordinal);

        private PowerPointImporter(ZipArchive archive)
        {
            _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            long totalLength = 0;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string partName = NormalizePartPath(entry.FullName);
                if (partName.Length == 0 || partName.EndsWith("/", StringComparison.Ordinal)) continue;
                if (_entries.ContainsKey(partName))
                    throw new InvalidDataException("PowerPoint 文件包含重复的包路径。");
                if (entry.Length < 0 || entry.Length > MaximumPackageLength - totalLength)
                    throw new InvalidDataException("PowerPoint 文件的解压内容超过安全读取上限。");
                totalLength += entry.Length;
                _entries.Add(partName, entry);
            }

            ParseContentTypes(out _defaultContentTypes, out _overrideContentTypes);
            _themeColors = LoadThemeColors(null);
            _themeFonts = LoadThemeFonts(null);
        }

        public static PowerPointImportResult Import(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("PowerPoint 文件路径不能为空。", "path");

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, false))
            {
                var importer = new PowerPointImporter(archive);
                return importer.ImportPresentation(Path.GetFileNameWithoutExtension(path));
            }
        }

        private PowerPointImportResult ImportPresentation(string title)
        {
            try
            {
                return ImportPresentationCore(title);
            }
            catch
            {
                _document?.Dispose();
                _document = null;
                throw;
            }
        }

        private PowerPointImportResult ImportPresentationCore(string title)
        {
            XDocument presentation = ReadXml("ppt/presentation.xml");
            XElement slideSize = presentation.Root?.Element(P + "sldSz");
            long slideWidth = ParsePositiveLong((string)slideSize?.Attribute("cx"));
            long slideHeight = ParsePositiveLong((string)slideSize?.Attribute("cy"));
            if (slideWidth <= 0 || slideHeight <= 0)
                throw new InvalidDataException("PowerPoint 页面尺寸无效。");

            double maxDimension = Math.Max(slideWidth, slideHeight);
            _scale = 960.0 / maxDimension;
            _document = BoardDocument.CreateNew(string.IsNullOrWhiteSpace(title) ? "导入的 PowerPoint" : title);
            _document.CanvasWidth = slideWidth * _scale;
            _document.CanvasHeight = slideHeight * _scale;

            var presentationRelationships = ReadRelationships("ppt/presentation.xml", null, out _);
            List<string> slideParts = presentation.Root?.Element(P + "sldIdLst")?.Elements(P + "sldId")
                .Select(slideId => (string)slideId.Attribute(R + "id"))
                .Where(id => !string.IsNullOrWhiteSpace(id) && presentationRelationships.ContainsKey(id))
                .Select(id => presentationRelationships[id]).ToList() ?? new List<string>();

            if (slideParts.Count == 0 || slideParts.Count > DocumentCapacity.MaximumPages)
                throw new InvalidDataException("PowerPoint 必须包含 1 到 500 张幻灯片。");

            var skippedPages = new List<int>();
            var approximatePages = new List<int>();
            for (int index = 0; index < slideParts.Count; index++)
            {
                string slidePart = slideParts[index];
                XDocument slide = ReadXml(slidePart);
                var slideRelationships = ReadRelationships(slidePart, "slideLayout", out string layoutPart);
                string themePart = ThemePartForLayout(layoutPart);
                _themeColors = LoadThemeColors(themePart);
                _themeFonts = LoadThemeFonts(themePart);
                PlaceholderMap layout = ReadPlaceholders(layoutPart, true);
                var unplacedText = new List<BoardElement>();
                int skippedBefore = _skippedItemCount;
                BoardPage page = BoardPage.Create("页面 " + (index + 1).ToString(CultureInfo.InvariantCulture));
                page.BackgroundColor = ReadSlideBackground(slide.Root);
                XElement backgroundBlip = slide.Root?.Element(P + "cSld")?.Element(P + "bg")?.Element(P + "bgPr")?
                    .Element(A + "blipFill")?.Element(A + "blip");
                string backgroundRelationshipId = (string)backgroundBlip?.Attribute(R + "embed");
                if (!string.IsNullOrWhiteSpace(backgroundRelationshipId) &&
                    TryImportImageAsset(backgroundRelationshipId, slideRelationships, out string backgroundAssetId))
                    page.BackgroundAssetId = backgroundAssetId;
                var shapeElementIds = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                XElement shapeTree = slide.Root?.Element(P + "cSld")?.Element(P + "spTree");
                foreach (XElement item in shapeTree?.Elements() ?? Enumerable.Empty<XElement>())
                {
                    int elementCountBefore = page.Elements.Count;
                    if (TryImportMedia(item, page, slideRelationships))
                    {
                        RegisterShapeElement(item, page, elementCountBefore, shapeElementIds);
                        continue;
                    }
                    if (item.Name == P + "grpSp")
                        ImportGroup(item, page, layout, unplacedText, shapeElementIds, slideRelationships,
                            GroupTransform.Identity, Guid.NewGuid().ToString("N"));
                    else if (item.Name == P + "sp" || item.Name == P + "cxnSp")
                        ImportShape(item, page, layout, unplacedText);
                    else if (item.Name == P + "pic")
                        ImportPicture(item, page, slideRelationships);
                    else if (item.Name == P + "graphicFrame")
                        ImportTable(item, page);
                    else if (item.Name != P + "nvGrpSpPr" && item.Name != P + "grpSpPr")
                        SkipItem(item.Name.LocalName);
                    RegisterShapeElement(item, page, elementCountBefore, shapeElementIds);
                }
                ImportAnimations(slide.Root, page, shapeElementIds);
                if (_skippedItemCount != skippedBefore) skippedPages.Add(index + 1);
                if (unplacedText.Count > 0)
                {
                    approximatePages.Add(index + 1);
                    double start = page.Elements.Count == unplacedText.Count ? 0.05 : 0.25;
                    double row = _document.CanvasHeight * (0.95 - start) / unplacedText.Count;
                    for (int i = 0; i < unplacedText.Count; i++)
                    {
                        unplacedText[i].Top = _document.CanvasHeight * start + i * row;
                        unplacedText[i].Height = Math.Max(1, row * 0.95);
                    }
                }
                _document.Pages.Add(page);
            }

            _document.Pages.RemoveAt(0);
            _document.Assets.AddRange(_assets);
            _document.Validate();
            return new PowerPointImportResult
            {
                Document = _document,
                SkippedItemCount = _skippedItemCount,
                SkippedItemPages = skippedPages.AsReadOnly(),
                ApproximateLayoutPages = approximatePages.AsReadOnly(),
                SkippedItemKinds = new Dictionary<string, int>(_skippedItemKinds, StringComparer.Ordinal)
            };
        }

        private void SkipItem(string kind)
        {
            _skippedItemCount++;
            kind = string.IsNullOrWhiteSpace(kind) ? "unknown" : kind;
            _skippedItemKinds.TryGetValue(kind, out int count);
            _skippedItemKinds[kind] = count + 1;
        }

        private sealed class PlaceholderMap : Dictionary<string, XElement>
        {
            public Dictionary<string, XElement> TextDefaults { get; } =
                new Dictionary<string, XElement>(StringComparer.Ordinal);

            public bool TryGetTextDefaults(string key, out XElement properties) =>
                TextDefaults.TryGetValue(key, out properties);
        }

        private struct GroupTransform
        {
            public double ScaleX;
            public double ScaleY;
            public double OffsetX;
            public double OffsetY;

            public static GroupTransform Identity => new GroupTransform { ScaleX = 1, ScaleY = 1 };
        }

        private void ImportGroup(XElement group, BoardPage page, PlaceholderMap layout, List<BoardElement> unplacedText,
            IDictionary<string, List<string>> shapeElementIds, IDictionary<string, string> slideRelationships,
            GroupTransform parentTransform, string groupId, int depth = 0)
        {
            if (depth >= MaximumRecursionDepth)
            {
                SkipItem("grpSpDepth");
                return;
            }
            if (!group.Elements().Any(child => child.Name != P + "nvGrpSpPr" && child.Name != P + "grpSpPr"))
            {
                SkipItem("grpSp");
                return;
            }

            XElement transform = group.Element(P + "grpSpPr")?.Element(A + "xfrm");
            long offsetX = ParseLong((string)transform?.Element(A + "off")?.Attribute("x"));
            long offsetY = ParseLong((string)transform?.Element(A + "off")?.Attribute("y"));
            long extentX = ParsePositiveLong((string)transform?.Element(A + "ext")?.Attribute("cx"));
            long extentY = ParsePositiveLong((string)transform?.Element(A + "ext")?.Attribute("cy"));
            long childOffsetX = ParseLong((string)transform?.Element(A + "chOff")?.Attribute("x"));
            long childOffsetY = ParseLong((string)transform?.Element(A + "chOff")?.Attribute("y"));
            long childExtentX = ParsePositiveLong((string)transform?.Element(A + "chExt")?.Attribute("cx"));
            long childExtentY = ParsePositiveLong((string)transform?.Element(A + "chExt")?.Attribute("cy"));
            if (extentX == 0 || extentY == 0 || childExtentX == 0 || childExtentY == 0)
            {
                SkipItem("grpSpTransform");
                return;
            }

            var childTransform = new GroupTransform
            {
                ScaleX = parentTransform.ScaleX * extentX / childExtentX,
                ScaleY = parentTransform.ScaleY * extentY / childExtentY,
                OffsetX = parentTransform.OffsetX + parentTransform.ScaleX *
                    (offsetX - childOffsetX * (double)extentX / childExtentX),
                OffsetY = parentTransform.OffsetY + parentTransform.ScaleY *
                    (offsetY - childOffsetY * (double)extentY / childExtentY)
            };

            foreach (XElement child in group.Elements())
            {
                if (child.Name == P + "nvGrpSpPr" || child.Name == P + "grpSpPr") continue;
                int elementCountBefore = page.Elements.Count;
                if (child.Name == P + "grpSp")
                {
                    ImportGroup(child, page, layout, unplacedText, shapeElementIds, slideRelationships, childTransform, groupId, depth + 1);
                    RegisterShapeElement(child, page, elementCountBefore, shapeElementIds);
                }
                else
                {
                    XElement transformed = new XElement(child);
                    if (!TryApplyGroupTransform(transformed, childTransform))
                    {
                        SkipItem("groupChildTransform");
                        continue;
                    }
                    if (!TryImportMedia(transformed, page, slideRelationships))
                    {
                        if (transformed.Name == P + "sp" || transformed.Name == P + "cxnSp")
                            ImportShape(transformed, page, layout, unplacedText);
                        else if (transformed.Name == P + "pic")
                            ImportPicture(transformed, page, slideRelationships);
                        else if (transformed.Name == P + "graphicFrame")
                            ImportTable(transformed, page);
                        else
                            SkipItem(transformed.Name.LocalName);
                    }
                    RegisterShapeElement(transformed, page, elementCountBefore, shapeElementIds);
                }

                for (int index = elementCountBefore; index < page.Elements.Count; index++)
                    page.Elements[index].GroupId = groupId;
            }
        }

        private bool TryApplyGroupTransform(XElement item, GroupTransform transform)
        {
            XElement properties = item.Name == P + "graphicFrame" ? item.Element(P + "xfrm")
                : item.Element(P + "spPr")?.Element(A + "xfrm");
            XElement offset = properties?.Element(A + "off");
            XElement extent = properties?.Element(A + "ext");
            if (offset == null || extent == null) return false;

            long x = ParseLong((string)offset.Attribute("x"));
            long y = ParseLong((string)offset.Attribute("y"));
            long width = ParseLong((string)extent.Attribute("cx"));
            long height = ParseLong((string)extent.Attribute("cy"));
            offset.SetAttributeValue("x", FormatEmu(transform.OffsetX + transform.ScaleX * x));
            offset.SetAttributeValue("y", FormatEmu(transform.OffsetY + transform.ScaleY * y));
            extent.SetAttributeValue("cx", FormatEmu(transform.ScaleX * width));
            extent.SetAttributeValue("cy", FormatEmu(transform.ScaleY * height));
            return true;
        }

        private static string FormatEmu(double value) =>
            Math.Round(value).ToString(CultureInfo.InvariantCulture);

        private static void RegisterShapeElement(XElement item, BoardPage page, int elementCountBefore,
            IDictionary<string, List<string>> shapeElementIds)
        {
            if (page.Elements.Count <= elementCountBefore) return;
            string shapeId = (string)item.Element(P + "nvSpPr")?.Element(P + "cNvPr")?.Attribute("id") ??
                (string)item.Element(P + "nvCxnSpPr")?.Element(P + "cNvPr")?.Attribute("id") ??
                (string)item.Element(P + "nvPicPr")?.Element(P + "cNvPr")?.Attribute("id") ??
                (string)item.Element(P + "nvGraphicFramePr")?.Element(P + "cNvPr")?.Attribute("id") ??
                (string)item.Element(P + "nvGrpSpPr")?.Element(P + "cNvPr")?.Attribute("id");
            if (string.IsNullOrWhiteSpace(shapeId)) return;

            List<string> elementIds = page.Elements.Skip(elementCountBefore)
                .Select(element => element.Id).Distinct(StringComparer.Ordinal).ToList();
            if (elementIds.Count > 0) shapeElementIds[shapeId] = elementIds;
        }

        private void ImportAnimations(XElement slideRoot, BoardPage page,
            IDictionary<string, List<string>> shapeElementIds)
        {
            var sourceAnimations = slideRoot?.Element(P + "timing")?.Descendants()
                .Where(element => element.Name == P + "animEffect" || element.Name == P + "anim" ||
                    element.Name == P + "animMotion" || element.Name == P + "animScale")
                .ToList() ?? new List<XElement>();
            var imported = new List<ImportedAnimationStep>();
            var processedPropertyAnimations = new HashSet<XElement>();

            foreach (XElement source in sourceAnimations)
            {
                if (source.Name == P + "anim")
                {
                    if (!processedPropertyAnimations.Add(source)) continue;
                    ImportPropertyAnimations(source, sourceAnimations, page, shapeElementIds,
                        processedPropertyAnimations, imported);
                    continue;
                }

                string shapeId = ReadAnimationTargetId(source);
                if (!TryGetAnimationTargets(shapeId, shapeElementIds, out List<string> targetIds))
                {
                    SkipItem("animationTarget");
                    continue;
                }

                XElement timingGroup = AnimationTimingGroup(source);
                XElement behaviorTiming = source.Element(P + "cBhvr")?.Element(P + "cTn") ??
                    source.Ancestors(P + "cTn").FirstOrDefault(node => node.Attribute("dur") != null);
                if (source.Name == P + "animEffect")
                {
                    string transition = (string)source.Attribute("transition");
                    string filter = ((string)source.Attribute("filter") ?? string.Empty).ToLowerInvariant();
                    AnimationEffect effect = ReadAnimationEffect(transition, filter);
                    var animation = new BoardAnimation
                    {
                        Effect = effect,
                        DurationMs = ReadAnimationDuration(behaviorTiming)
                    };
                    animation.WipeDirection = ReadWipeDirection(filter);
                    animation.WipePattern = ReadWipePattern(filter);
                    animation.WipeSpokes = ReadWipeSpokes(filter);
                    SetFlyDirection(animation, filter, transition == "out");
                    AddAnimationTargets(imported, source, timingGroup, targetIds, animation, sourceAnimations.IndexOf(source));
                }
                else if (source.Name == P + "animMotion")
                {
                    List<MotionPoint> path = ReadMotionPath((string)source.Attribute("path"),
                        (string)source.Attribute("origin"), _document.CanvasWidth, _document.CanvasHeight);
                    if (path == null || path.Count < 2)
                    {
                        SkipItem("animationPath");
                        continue;
                    }
                    AddAnimationTargets(imported, source, timingGroup, targetIds, new BoardAnimation
                    {
                        Effect = AnimationEffect.Path,
                        Path = path,
                        DurationMs = ReadAnimationDuration(behaviorTiming)
                    }, sourceAnimations.IndexOf(source));
                }
                else
                {
                    BoardAnimation animation = ReadAnimationScale(source, ReadAnimationDuration(behaviorTiming));
                    if (animation == null)
                    {
                        SkipItem("animationScale");
                        continue;
                    }
                    AddAnimationTargets(imported, source, timingGroup, targetIds, animation, sourceAnimations.IndexOf(source));
                }
            }

            var sequenceCounts = new Dictionary<XElement, int>();
            foreach (ImportedAnimationStep step in imported.OrderBy(item => item.Order))
            {
                XElement sequence = step.TimingGroup ?? step.Source;
                sequenceCounts.TryGetValue(sequence, out int sequenceCount);
                step.Animation.Trigger = sequenceCount == 0
                    ? ReadAnimationTrigger(step.TimingGroup)
                    : AnimationTrigger.WithPrevious;
                step.Animation.DelayMs = sequenceCount == 0
                    ? ReadAnimationDelay(step.TimingGroup)
                    : 0;
                sequenceCounts[sequence] = sequenceCount + 1;
                page.Animations.Add(step.Animation);
            }
        }

        private sealed class ImportedAnimationStep
        {
            public int Order { get; set; }
            public XElement Source { get; set; }
            public XElement TimingGroup { get; set; }
            public BoardAnimation Animation { get; set; }
        }

        private static AnimationEffect ReadAnimationEffect(string transition, string filter)
        {
            bool exit = transition == "out";
            if (filter.Contains("fade")) return exit ? AnimationEffect.FadeOut : AnimationEffect.FadeIn;
            if (filter.Contains("fly") || filter.Contains("slide")) return exit ? AnimationEffect.FlyOut : AnimationEffect.FlyIn;
            if (!string.IsNullOrWhiteSpace(filter)) return exit ? AnimationEffect.WipeOut : AnimationEffect.WipeIn;
            return exit ? AnimationEffect.Disappear : AnimationEffect.Appear;
        }

        private static void SetFlyDirection(BoardAnimation animation, string filter, bool exit)
        {
            string direction = filter.ToLowerInvariant();
            if (direction.Contains("fromleft")) animation.OffsetX = 1;
            else if (direction.Contains("fromright")) animation.OffsetX = -1;
            else if (direction.Contains("toleft")) animation.OffsetX = -1;
            else if (direction.Contains("toright")) animation.OffsetX = 1;
            else if (direction.Contains("fromtop") || direction.Contains("fromup")) animation.OffsetY = 1;
            else if (direction.Contains("frombottom") || direction.Contains("fromdown")) animation.OffsetY = -1;
            else if (direction.Contains("totop")) animation.OffsetY = -1;
            else if (direction.Contains("tobottom")) animation.OffsetY = 1;
            if (animation.OffsetY != 0) animation.OffsetX = 0;
            if (!exit && direction.Contains("to"))
            {
                animation.OffsetX = -animation.OffsetX;
                animation.OffsetY = -animation.OffsetY;
            }
        }

        private static AnimationWipeDirection ReadWipeDirection(string filter)
        {
            string value = filter.ToLowerInvariant();
            if (value.Contains("up")) return AnimationWipeDirection.BottomToTop;
            if (value.Contains("down")) return AnimationWipeDirection.TopToBottom;
            if (value.Contains("left")) return AnimationWipeDirection.RightToLeft;
            if (value.Contains("right")) return AnimationWipeDirection.LeftToRight;
            if (value.Contains("vertical")) return AnimationWipeDirection.TopToBottom;
            return AnimationWipeDirection.LeftToRight;
        }

        private static AnimationWipePattern ReadWipePattern(string filter)
        {
            string value = filter.ToLowerInvariant();
            if (value.Contains("blinds(horizontal)")) return AnimationWipePattern.BlindsHorizontal;
            if (value.Contains("blinds(vertical)")) return AnimationWipePattern.BlindsVertical;
            if (value.Contains("checkerboard(across)")) return AnimationWipePattern.CheckerboardAcross;
            if (value.Contains("checkerboard(down)")) return AnimationWipePattern.CheckerboardDown;
            if (value.Contains("barn(invertical)")) return AnimationWipePattern.BarnVertical;
            if (value.Contains("barn(inhorizontal)")) return AnimationWipePattern.BarnHorizontal;
            if (value.Contains("box(in)")) return AnimationWipePattern.BoxIn;
            if (value.Contains("box(out)")) return AnimationWipePattern.BoxOut;
            if (value.Contains("diamond(in)")) return AnimationWipePattern.DiamondIn;
            if (value.Contains("diamond(out)")) return AnimationWipePattern.DiamondOut;
            if (value.Contains("wheel")) return AnimationWipePattern.Wheel;
            return AnimationWipePattern.Edge;
        }

        private static int ReadWipeSpokes(string filter)
        {
            Match spokes = Regex.Match(filter, @"wheel\((\d+)\)", RegexOptions.IgnoreCase);
            return spokes.Success && int.TryParse(spokes.Groups[1].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out int count) ? Math.Max(1, Math.Min(8, count)) : 1;
        }

        private void ImportPropertyAnimations(XElement first, IList<XElement> sourceAnimations, BoardPage page,
            IDictionary<string, List<string>> shapeElementIds, ISet<XElement> processedPropertyAnimations,
            ICollection<ImportedAnimationStep> imported)
        {
            string shapeId = ReadAnimationTargetId(first);
            if (!TryGetAnimationTargets(shapeId, shapeElementIds, out List<string> targetIds))
            {
                SkipItem("animationTarget");
                return;
            }

            XElement timingGroup = AnimationTimingGroup(first);
            List<XElement> properties = sourceAnimations.Where(node => node.Name == P + "anim" &&
                ReferenceEquals(AnimationTimingGroup(node), timingGroup) && ReadAnimationTargetId(node) == shapeId).ToList();
            foreach (XElement property in properties) processedPropertyAnimations.Add(property);
            var nodesByAttribute = properties.SelectMany(node => (node.Element(P + "cBhvr")?.Element(P + "attrNameLst")?
                    .Elements(P + "attrName") ?? Enumerable.Empty<XElement>())
                .Select(attribute => new { Name = attribute.Value, Node = node }))
                .GroupBy(item => item.Name, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Select(item => item.Node).ToList(), StringComparer.Ordinal);

            var propertySteps = new List<Tuple<int, BoardAnimation>>();
            if (nodesByAttribute.Keys.Any(name => name == "ppt_x" || name == "ppt_y"))
            {
                double offsetX = Clamp(ReadAnimationDelta(nodesByAttribute, "ppt_x", targetIds[0], page,
                    _document.CanvasWidth, _document.CanvasHeight), -100000, 100000);
                double offsetY = Clamp(ReadAnimationDelta(nodesByAttribute, "ppt_y", targetIds[0], page,
                    _document.CanvasWidth, _document.CanvasHeight), -100000, 100000);
                if (Math.Abs(offsetX) > .001 || Math.Abs(offsetY) > .001)
                    propertySteps.Add(Tuple.Create(FirstPropertyOrder(nodesByAttribute, "ppt_x", "ppt_y", sourceAnimations),
                        new BoardAnimation { Effect = AnimationEffect.Move, OffsetX = offsetX, OffsetY = offsetY,
                            DurationMs = ReadAnimationDuration(FirstPropertyNode(nodesByAttribute, "ppt_x", "ppt_y")?.Element(P + "cBhvr")?.Element(P + "cTn")) }));
            }

            if (nodesByAttribute.Keys.Any(name => name == "ppt_w" || name == "ppt_h") &&
                TryReadAnimatedScale(nodesByAttribute, targetIds[0], page, _document.CanvasWidth, _document.CanvasHeight,
                    out double scaleFrom, out double scaleTo))
                propertySteps.Add(Tuple.Create(FirstPropertyOrder(nodesByAttribute, "ppt_w", "ppt_h", sourceAnimations),
                    new BoardAnimation { Effect = AnimationEffect.Scale, ScaleFrom = Clamp(scaleFrom, 0.001, 100),
                        Scale = Clamp(scaleTo, 0.01, 100),
                        DurationMs = ReadAnimationDuration(FirstPropertyNode(nodesByAttribute, "ppt_w", "ppt_h")?.Element(P + "cBhvr")?.Element(P + "cTn")) }));

            if (nodesByAttribute.TryGetValue("style.rotation", out List<XElement> rotationNodes) &&
                TryReadAnimationEndpoints(rotationNodes[0], targetIds[0], page, _document.CanvasWidth, _document.CanvasHeight,
                    out double rotationFrom, out double rotationTo))
                propertySteps.Add(Tuple.Create(rotationNodes.Min(sourceAnimations.IndexOf),
                    new BoardAnimation { Effect = AnimationEffect.Rotate, DegreesFrom = Clamp(rotationFrom, -3600, 3600),
                        Degrees = Clamp(rotationTo, -3600, 3600),
                        DurationMs = ReadAnimationDuration(rotationNodes[0].Element(P + "cBhvr")?.Element(P + "cTn")) }));

            foreach (string attribute in new[] { "style.color", "fillcolor" })
            {
                if (!nodesByAttribute.TryGetValue(attribute, out List<XElement> colorNodes) || colorNodes.Count == 0) continue;
                if (TryReadAnimationColors(colorNodes[0], out string colorFrom, out string colorTo, out double jumpProgress))
                    propertySteps.Add(Tuple.Create(colorNodes.Min(sourceAnimations.IndexOf),
                        new BoardAnimation { Effect = AnimationEffect.Color, ColorFrom = colorFrom, ColorTo = colorTo,
                            ColorTarget = attribute == "fillcolor" ? AnimationColorTarget.Fill : AnimationColorTarget.Text,
                            ColorJumpProgress = jumpProgress,
                            DurationMs = ReadAnimationDuration(colorNodes[0].Element(P + "cBhvr")?.Element(P + "cTn")) }));
                else SkipItem("animationProperty:" + attribute);
            }

            foreach (string attribute in nodesByAttribute.Keys)
                if (attribute != "ppt_x" && attribute != "ppt_y" && attribute != "ppt_w" &&
                    attribute != "ppt_h" && attribute != "style.rotation" && attribute != "style.color" &&
                    attribute != "fillcolor")
                    SkipItem("animationProperty:" + attribute);

            foreach (Tuple<int, BoardAnimation> step in propertySteps.OrderBy(item => item.Item1))
                AddAnimationTargets(imported, first, timingGroup, targetIds, step.Item2, step.Item1);
        }

        private static XElement FirstPropertyNode(IDictionary<string, List<XElement>> properties, params string[] names) =>
            names.Where(properties.ContainsKey).SelectMany(name => properties[name]).FirstOrDefault();

        private static int FirstPropertyOrder(IDictionary<string, List<XElement>> properties, string first,
            string second, IList<XElement> sourceAnimations) =>
            new[] { first, second }.Where(properties.ContainsKey).SelectMany(name => properties[name])
                .Min(sourceAnimations.IndexOf);

        private static double ReadAnimationDelta(IDictionary<string, List<XElement>> properties, string attribute,
            string targetId, BoardPage page, double canvasWidth, double canvasHeight)
        {
            if (!properties.TryGetValue(attribute, out List<XElement> nodes) || nodes.Count == 0 ||
                !TryReadAnimationEndpoints(nodes[0], targetId, page, canvasWidth, canvasHeight, out double from, out double to)) return 0;
            return (to - from) * (attribute == "ppt_x" ? canvasWidth : canvasHeight);
        }

        private static bool TryReadAnimatedScale(IDictionary<string, List<XElement>> properties, string targetId,
            BoardPage page, double canvasWidth, double canvasHeight, out double scaleFrom, out double scaleTo)
        {
            var fromValues = new List<double>();
            var toValues = new List<double>();
            foreach (string attribute in new[] { "ppt_w", "ppt_h" })
            {
                if (!properties.TryGetValue(attribute, out List<XElement> nodes) || nodes.Count == 0) continue;
                if (!TryReadAnimationEndpoints(nodes[0], targetId, page, canvasWidth, canvasHeight, out double from, out double to)) continue;
                BoardElement target = page.Elements.FirstOrDefault(element => element.Id == targetId);
                if (target == null) continue;
                double extent = attribute == "ppt_w" ? target.Width / canvasWidth : target.Height / canvasHeight;
                if (extent <= 0) continue;
                fromValues.Add(Math.Max(.001, Math.Min(100, from / extent)));
                toValues.Add(Math.Max(.01, Math.Min(100, to / extent)));
            }

            if (fromValues.Count == 0)
            {
                scaleFrom = scaleTo = 1;
                return false;
            }
            scaleFrom = Clamp(Math.Sqrt(fromValues.Aggregate(1.0, (product, value) => product * value)), 0.001, 100);
            scaleTo = Clamp(Math.Sqrt(toValues.Aggregate(1.0, (product, value) => product * value)), 0.01, 100);
            return Math.Abs(scaleFrom - scaleTo) > .001;
        }

        private static bool TryReadAnimationEndpoints(XElement animation, string targetId, BoardPage page,
            double canvasWidth, double canvasHeight, out double from, out double to)
        {
            from = to = 0;
            List<XElement> values = animation.Element(P + "tavLst")?.Elements(P + "tav")
                .Select(entry => entry.Element(P + "val")?.Elements().FirstOrDefault())
                .Where(value => value != null)
                .ToList();
            if (values == null || values.Count < 2) return false;
            BoardElement target = page.Elements.FirstOrDefault(element => element.Id == targetId);
            if (target == null) return false;
            string fromExpression = (string)values[0].Attribute("val") ?? values[0].Value;
            string toExpression = (string)values[values.Count - 1].Attribute("val") ?? values[values.Count - 1].Value;
            return TryEvaluateAnimationExpression(fromExpression, target, canvasWidth, canvasHeight, out from) &&
                TryEvaluateAnimationExpression(toExpression, target, canvasWidth, canvasHeight, out to);
        }

        private bool TryReadAnimationColors(XElement animation, out string from, out string to, out double jumpProgress)
        {
            from = to = null;
            jumpProgress = 1;
            List<XElement> entries = animation.Element(P + "tavLst")?.Elements(P + "tav").ToList();
            if (entries == null || entries.Count < 2) return false;
            from = ReadAnimationColor(entries[0].Element(P + "val")?.Elements().FirstOrDefault());
            to = ReadAnimationColor(entries[entries.Count - 1].Element(P + "val")?.Elements().FirstOrDefault());
            if ((string)animation.Attribute("calcmode") == "discrete")
                jumpProgress = Math.Max(0, Math.Min(1, ParseDouble((string)entries[entries.Count - 1].Attribute("tm"), 100000) / 100000.0));
            return BoardDocument.IsValidColor(from) && BoardDocument.IsValidColor(to);
        }

        private string ReadAnimationColor(XElement value)
        {
            if (value == null) return null;
            if (value.Name == A + "srgbClr" || value.Name == A + "schemeClr" || value.Name == A + "sysClr")
            {
                string resolved = ReadColorElement(value, null);
                if (string.IsNullOrWhiteSpace(resolved)) return null;
                return resolved.Length == 9 ? resolved : NormalizeColor(resolved.TrimStart('#'), "#FF");
            }
            if (value.Name == A + "scrgbClr")
            {
                double r = ParseDouble((string)value.Attribute("r"), 0) / 100000.0;
                double g = ParseDouble((string)value.Attribute("g"), 0) / 100000.0;
                double b = ParseDouble((string)value.Attribute("b"), 0) / 100000.0;
                return string.Format(CultureInfo.InvariantCulture, "#FF{0:X2}{1:X2}{2:X2}",
                    (int)Math.Round(Math.Max(0, Math.Min(1, r)) * 255),
                    (int)Math.Round(Math.Max(0, Math.Min(1, g)) * 255),
                    (int)Math.Round(Math.Max(0, Math.Min(1, b)) * 255));
            }
            if (value.Name.LocalName == "clrVal") return ReadAnimationColor(value.Elements().FirstOrDefault());
            return null;
        }

        private static string NormalizeColor(string hex, string alpha)
        {
            if (string.IsNullOrWhiteSpace(hex) || !Regex.IsMatch(hex, "^[0-9a-fA-F]{6}$")) return null;
            return alpha + hex.ToUpperInvariant();
        }

        private static bool TryEvaluateAnimationExpression(string expression, BoardElement target,
            double canvasWidth, double canvasHeight,
            out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(expression)) return false;
            string normalized = Regex.Replace(expression, @"#?ppt_[xywh]", match =>
            {
                string variable = match.Value.TrimStart('#').ToLowerInvariant();
                double variableValue = variable == "ppt_w" ? (canvasWidth > 0 ? target.Width / canvasWidth : 0)
                    : variable == "ppt_h" ? (canvasHeight > 0 ? target.Height / canvasHeight : 0)
                    : variable == "ppt_x" ? (canvasWidth > 0 ? (target.Left + target.Width * 0.5) / canvasWidth : 0)
                    : variable == "ppt_y" ? (canvasHeight > 0 ? (target.Top + target.Height * 0.5) / canvasHeight : 0)
                    : 0;
                return variableValue.ToString("R", CultureInfo.InvariantCulture);
            }, RegexOptions.IgnoreCase);
            if (!Regex.IsMatch(normalized, @"^[0-9eE+\-*/().\s]+$")) return false;
            try
            {
                using (var table = new DataTable())
                {
                    object result = table.Compute(normalized, string.Empty);
                    return double.TryParse(Convert.ToString(result, CultureInfo.InvariantCulture),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                        !double.IsNaN(value) && !double.IsInfinity(value);
                }
            }
            catch (EvaluateException) { return false; }
            catch (SyntaxErrorException) { return false; }
            catch (InvalidExpressionException) { return false; }
            catch (OverflowException) { return false; }
            catch (DivideByZeroException) { return false; }
            catch (ArithmeticException) { return false; }
        }

        private static List<MotionPoint> ReadMotionPath(string value, string origin, double canvasWidth, double canvasHeight)
        {
            if (string.IsNullOrWhiteSpace(value) || (origin != null && origin != "layout" && origin != "parent")) return null;
            string[] tokens = Regex.Matches(value,
                @"[MLCZmlcz]|[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?")
                .Cast<Match>().Select(match => match.Value).ToArray();
            if (tokens.Length < 5) return null;
            double scaleX = origin == "parent" ? 1 : canvasWidth;
            double scaleY = origin == "parent" ? 1 : canvasHeight;
            var points = new List<MotionPoint>();
            char command = '\0';
            double currentX = 0, currentY = 0;
            for (int index = 0; index < tokens.Length;)
            {
                if (char.IsLetter(tokens[index][0]))
                {
                    command = tokens[index++][0];
                    if (command != 'M' && command != 'm' && command != 'L' && command != 'l' &&
                        command != 'C' && command != 'c' && command != 'Z' && command != 'z') return null;
                }
                if (command == '\0') return null;
                if (command == 'Z' || command == 'z')
                {
                    if (points.Count == 0) return null;
                    command = '\0';
                    continue;
                }

                if (command == 'C' || command == 'c')
                {
                    if (index + 5 >= tokens.Length ||
                        !ReadMotionNumber(tokens, ref index, out double control1X) ||
                        !ReadMotionNumber(tokens, ref index, out double control1Y) ||
                        !ReadMotionNumber(tokens, ref index, out double control2X) ||
                        !ReadMotionNumber(tokens, ref index, out double control2Y) ||
                        !ReadMotionNumber(tokens, ref index, out double endX) ||
                        !ReadMotionNumber(tokens, ref index, out double endY)) return null;
                    if (char.IsLower(command))
                    {
                        control1X += currentX; control1Y += currentY;
                        control2X += currentX; control2Y += currentY;
                        endX += currentX; endY += currentY;
                    }
                    double startX = currentX, startY = currentY;
                    for (int sample = 1; sample <= 10; sample++)
                    {
                        double t = sample / 10.0, inverse = 1 - t;
                        double x = inverse * inverse * inverse * startX + 3 * inverse * inverse * t * control1X +
                            3 * inverse * t * t * control2X + t * t * t * endX;
                        double y = inverse * inverse * inverse * startY + 3 * inverse * inverse * t * control1Y +
                            3 * inverse * t * t * control2Y + t * t * t * endY;
                        double scaledX = x * scaleX;
                        double scaledY = y * scaleY;
                        if (!IsFinite(scaledX) || !IsFinite(scaledY)) return null;
                        points.Add(new MotionPoint { X = Clamp(scaledX, -100000, 100000), Y = Clamp(scaledY, -100000, 100000) });
                    }
                    if (points.Count > 2048) return null;
                    currentX = endX; currentY = endY;
                    continue;
                }

                if (index + 1 >= tokens.Length || !ReadMotionNumber(tokens, ref index, out double pointX) ||
                    !ReadMotionNumber(tokens, ref index, out double pointY)) return null;
                if (char.IsLower(command)) { pointX += currentX; pointY += currentY; }
                currentX = pointX; currentY = pointY;
                double nextX = pointX * scaleX;
                double nextY = pointY * scaleY;
                if (!IsFinite(nextX) || !IsFinite(nextY)) return null;
                points.Add(new MotionPoint { X = Clamp(nextX, -100000, 100000), Y = Clamp(nextY, -100000, 100000) });
                if (command == 'M') command = 'L';
                if (command == 'm') command = 'l';
                if (points.Count > 2048) return null;
            }
            return points;
        }

        private static bool ReadMotionNumber(IList<string> tokens, ref int index, out double value)
        {
            value = 0;
            return index < tokens.Count && !char.IsLetter(tokens[index][0]) &&
                double.TryParse(tokens[index++], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static BoardAnimation ReadAnimationScale(XElement animation, int duration)
        {
            XElement from = animation.Element(P + "from");
            XElement to = animation.Element(P + "to");
            XElement by = animation.Element(P + "by");
            if (from == null && to == null && by == null) return null;
            double fromX = ReadAnimationScaleComponent(from, "x", 1);
            double fromY = ReadAnimationScaleComponent(from, "y", 1);
            double toX = to == null ? fromX * ReadAnimationScaleComponent(by, "x", 1) : ReadAnimationScaleComponent(to, "x", fromX);
            double toY = to == null ? fromY * ReadAnimationScaleComponent(by, "y", 1) : ReadAnimationScaleComponent(to, "y", fromY);
            double startScale = Math.Sqrt(fromX * fromY);
            double endScale = Math.Sqrt(toX * toY);
            return startScale >= .001 && startScale <= 100 && endScale >= .01 && endScale <= 100
                ? new BoardAnimation { Effect = AnimationEffect.Scale, ScaleFrom = from == null ? (double?)null : startScale,
                    Scale = endScale, DurationMs = duration }
                : null;
        }

        private static double ReadAnimationScaleComponent(XElement element, string axis, double fallback) =>
            ParseDouble((string)element?.Attribute(axis), double.NaN) is double value && !double.IsNaN(value)
                ? value / 100000.0 : fallback;

        private static string ReadAnimationTargetId(XElement animation) =>
            (string)(animation.Element(P + "cBhvr")?.Element(P + "tgtEl") ?? animation.Element(P + "targetEl"))?
                .Element(P + "spTgt")?.Attribute("spid");

        private bool TryGetAnimationTargets(string shapeId, IDictionary<string, List<string>> shapeElementIds,
            out List<string> targetIds)
        {
            if (!string.IsNullOrWhiteSpace(shapeId) && shapeElementIds.TryGetValue(shapeId, out targetIds) && targetIds.Count > 0)
                return true;
            targetIds = null;
            return false;
        }

        private static XElement AnimationTimingGroup(XElement animation) =>
            animation.Ancestors(P + "cTn").FirstOrDefault(node => node.Element(P + "childTnLst") != null) ??
            animation.Ancestors(P + "cTn").FirstOrDefault();

        private static int ReadAnimationDuration(XElement behaviorTiming) =>
            ParseAnimationTime((string)behaviorTiming?.Attribute("dur"), 500);

        private static int ReadAnimationDelay(XElement timingGroup) =>
            ParseAnimationTime((string)timingGroup?.Element(P + "stCondLst")?.Element(P + "cond")?.Attribute("delay"), 0);

        private static void AddAnimationTargets(ICollection<ImportedAnimationStep> imported, XElement source,
            XElement timingGroup, IEnumerable<string> targetIds, BoardAnimation prototype, int? order = null)
        {
            int itemOrder = order ?? 0;
            foreach (string targetId in targetIds)
            {
                BoardAnimation animation = prototype.Clone();
                animation.TargetId = targetId;
                imported.Add(new ImportedAnimationStep
                {
                    Order = itemOrder,
                    Source = source,
                    TimingGroup = timingGroup,
                    Animation = animation
                });
            }
        }

        private static AnimationTrigger ReadAnimationTrigger(XElement timingNode)
        {
            string eventName = (string)timingNode?.Element(P + "stCondLst")?.Element(P + "cond")?.Attribute("evt");
            return eventName == "afterEffect" ? AnimationTrigger.AfterPrevious
                : eventName == "withEffect" ? AnimationTrigger.WithPrevious : AnimationTrigger.OnClick;
        }

        private static int ParseAnimationTime(string value, int fallback)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "indefinite") return fallback;
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int milliseconds))
                return Math.Max(0, Math.Min(60000, milliseconds));
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                return Math.Max(0, Math.Min(60000, (int)Math.Round(seconds * 1000)));
            return fallback;
        }

        private static XElement Placeholder(XElement shape) =>
            shape.Element(P + "nvSpPr")?.Element(P + "nvPr")?.Element(P + "ph");

        private static string MasterKey(XElement placeholder)
        {
            string type = (string)placeholder.Attribute("type") ?? "obj";
            switch (type)
            {
                case "ctrTitle": return "title";
                case "obj": case "subTitle": case "chart": case "tbl": case "pic":
                case "dgm": case "media": case "clipArt": return "body";
                default: return type;
            }
        }

        // A slide references its layout by placeholder index, a layout references its master by role.
        // Cache only geometry, never the prompts or sample text from either template.
        private PlaceholderMap ReadPlaceholders(string part, bool isLayout)
        {
            if (part == null || !_entries.ContainsKey(part)) return null;
            var cache = isLayout ? _layouts : _masters;
            if (cache.TryGetValue(part, out var map)) return map;
            map = new PlaceholderMap();
            PlaceholderMap master = null;
            if (isLayout)
            {
                ReadRelationships(part, "slideMaster", out string masterPart);
                master = ReadPlaceholders(masterPart, false);
            }
            var tree = ReadXml(part).Root?.Element(P + "cSld")?.Element(P + "spTree");
            foreach (var shape in tree?.Elements(P + "sp") ?? Enumerable.Empty<XElement>())
            {
                XElement ph = Placeholder(shape);
                if (ph == null) continue;
                string key = isLayout ? (string)ph.Attribute("idx") ?? "0" : MasterKey(ph);
                var transform = InheritTransform(shape.Element(P + "spPr")?.Element(A + "xfrm"), master, MasterKey(ph));
                if (transform != null && !map.ContainsKey(key)) map.Add(key, new XElement(transform));
                XElement textDefaults = ReadDefaultRunProperties(shape);
                if (textDefaults == null && master != null)
                    master.TryGetTextDefaults(MasterKey(ph), out textDefaults);
                if (textDefaults != null && !map.TextDefaults.ContainsKey(key))
                    map.TextDefaults.Add(key, new XElement(textDefaults));
            }
            cache.Add(part, map);
            return map;
        }

        private static XElement ReadDefaultRunProperties(XElement shape)
        {
            XElement textBody = shape.Element(P + "txBody");
            XElement paragraphDefaults = textBody?.Elements(A + "p")
                .Select(paragraph => paragraph.Element(A + "pPr")?.Element(A + "defRPr"))
                .FirstOrDefault(properties => properties != null);
            return paragraphDefaults ?? textBody?.Element(A + "lstStyle")?.Descendants(A + "defRPr").FirstOrDefault();
        }

        private static XElement InheritTransform(XElement local, PlaceholderMap parents, string key)
        {
            if (parents == null || !parents.TryGetValue(key, out XElement parent)) return local;
            if (local == null) return parent;
            var combined = new XElement(local);
            if (local.Attribute("rot") == null) combined.Add(parent.Attribute("rot"));
            if (local.Element(A + "off") == null) combined.Add(parent.Element(A + "off"));
            if (local.Element(A + "ext") == null) combined.Add(parent.Element(A + "ext"));
            return combined;
        }

        private void ImportShape(XElement shape, BoardPage page, PlaceholderMap layout, List<BoardElement> unplacedText)
        {
            XElement shapeProperties = shape.Element(P + "spPr");
            XElement transform = shapeProperties?.Element(A + "xfrm");
            XElement ph = Placeholder(shape);
            XElement textBody = shape.Element(P + "txBody");
            XElement math = textBody?.Descendants(M + "oMath").FirstOrDefault() ??
                textBody?.Descendants(M + "oMathPara").FirstOrDefault();
            if (math != null)
            {
                if (!TryGetBounds(transform, out double mathLeft, out double mathTop, out double mathWidth, out double mathHeight))
                {
                    SkipItem("mathBounds");
                    return;
                }
                try
                {
                    string markup = ConvertMathToMarkup(math);
                    BoardElement formula = BoardElement.CreateFormula(markup, mathLeft, mathTop, 28);
                    formula.Width = mathWidth;
                    formula.Height = mathHeight;
                    formula.Rotation = ReadRotation(transform);
                    formula.TextColor = ReadColor(shapeProperties?.Element(A + "solidFill"), "#FF202733");
                    page.Elements.Add(formula);
                }
                catch (FormatException)
                {
                    SkipItem("mathStructure");
                }
                return;
            }
            XElement inheritedTextDefaults = null;
            if (ph != null)
            {
                if (!HasAnyText(textBody)) return;
                string key = (string)ph.Attribute("idx") ?? "0";
                transform = InheritTransform(transform, layout, key);
                layout?.TryGetTextDefaults(key, out inheritedTextDefaults);
            }
            if (!TryGetBounds(transform, out double left, out double top, out double width, out double height))
            {
                if (ph == null) { SkipItem("shapeBounds"); return; }
                BoardElement fallback = CreateTextElement(textBody, _document.CanvasWidth * 0.05, 0,
                    _document.CanvasWidth * 0.9, _document.CanvasHeight, inheritedTextDefaults);
                fallback.Rotation = ReadRotation(transform);
                page.Elements.Add(fallback);
                unplacedText.Add(fallback);
                return;
            }

            XElement geometry = shapeProperties?.Element(A + "prstGeom");
            string preset = (string)geometry?.Attribute("prst");
            VectorShape vector = ReadPresetVector(preset);
            if (vector == null && shapeProperties?.Element(A + "custGeom") != null)
                vector = ReadCustomVector(shapeProperties.Element(A + "custGeom"));
            bool connector = shape.Name == P + "cxnSp";
            bool textBox = shape.Name == P + "sp" &&
                (string)shape.Element(P + "nvSpPr")?.Element(P + "cNvSpPr")?.Attribute("txBox") == "1";
            BoardElementType? type = connector || preset == "line" || preset == "lineInv" || preset == "straightConnector1"
                ? (HasArrowHead(shapeProperties) ? BoardElementType.Arrow : BoardElementType.Line)
                : preset == "ellipse" || preset == "arc" ? BoardElementType.Ellipse
                : preset == "rect" || preset == "roundRect" || preset == "round1Rect" ? BoardElementType.Rectangle
                : (BoardElementType?)null;

            if (type.HasValue && !textBox)
            {
                BoardElement visual = BoardElement.CreateShape(type.Value, left, top);
                visual.Width = width;
                visual.Height = height;
                visual.Rotation = ReadRotation(transform);
                if (type == BoardElementType.Line || type == BoardElementType.Arrow)
                    visual.FillColor = ReadColor(shapeProperties?.Element(A + "ln")?.Element(A + "solidFill"), "#FF202733");
                else
                    ApplyShapeFill(visual, shapeProperties);
                visual.StrokeThickness = ReadLineWidth(shapeProperties?.Element(A + "ln"));
                if (visual.Type == BoardElementType.Line || visual.Type == BoardElementType.Arrow)
                {
                    ApplyLineStyles(visual, shapeProperties);
                    ApplyLineDirection(visual, shapeProperties, transform, preset == "lineInv");
                }
                page.Elements.Add(visual);
            }
            else if (!textBox && !type.HasValue && vector != null)
            {
                BoardElement visual = BoardElement.CreateVector(vector, left, top);
                visual.Width = width;
                visual.Height = height;
                visual.Rotation = ReadRotation(transform) + PresetRotation(preset);
                ApplyShapeFill(visual, shapeProperties);
                visual.StrokeThickness = ReadLineWidth(shapeProperties?.Element(A + "ln"));
                page.Elements.Add(visual);
            }
            else if (!textBox && !type.HasValue &&
                (geometry != null || shapeProperties?.Element(A + "custGeom") != null))
            {
                SkipItem(shape.Name.LocalName + ":" + (preset ?? "customGeom"));
            }

            if (!HasAnyText(textBody)) return;

            BoardElement text = CreateTextElement(textBody, left, top, width, height, inheritedTextDefaults);
            text.Rotation = ReadRotation(transform);
            text.FillColor = ReadColor(shapeProperties?.Element(A + "solidFill"), "#00FFFFFF");
            page.Elements.Add(text);
        }

        private void ApplyShapeFill(BoardElement visual, XElement shapeProperties)
        {
            if (visual.IsClosedShape)
            {
                XElement gradient = shapeProperties?.Element(A + "gradFill");
                List<ShapeGradientStop> stops = ReadGradientStops(gradient);
                if (stops != null)
                {
                    XElement line = shapeProperties.Element(A + "ln");
                    XElement linear = gradient.Element(A + "lin");
                    double angle = NormalizeGradientAngle(ParseDouble((string)linear?.Attribute("ang"), 0) / 60000.0);
                    var appearance = new ShapeAppearance
                    {
                        Outline = ReadColor(line?.Element(A + "solidFill"), "#FF708090"),
                        Thickness = Clamp(line == null && visual.Type == BoardElementType.Vector ? 1.5 : ReadLineWidth(line), 0, 24),
                        GradientEnd = stops[stops.Count - 1].Color,
                        Horizontal = Math.Abs(angle) < .001 || Math.Abs(angle - 180) < .001,
                        GradientStops = stops,
                        GradientKind = gradient.Element(A + "path") == null
                            ? ShapeGradientKind.Linear : ShapeGradientKind.Radial,
                        GradientAngle = linear == null ? (double?)null : angle
                    };
                    XElement fillToRect = gradient.Element(A + "path")?.Element(A + "fillToRect");
                    if (fillToRect != null)
                    {
                        // fillToRect is expressed in 1/100000 of the shape bounds. The
                        // midpoint of the end rectangle is the radial focus and the
                        // rectangle's half extents define the origin bias.
                        double left = ParseDouble((string)fillToRect.Attribute("l"), 0) / 100000.0;
                        double top = ParseDouble((string)fillToRect.Attribute("t"), 0) / 100000.0;
                        double right = 1 - ParseDouble((string)fillToRect.Attribute("r"), 100000) / 100000.0;
                        double bottom = 1 - ParseDouble((string)fillToRect.Attribute("b"), 100000) / 100000.0;
                        appearance.RadialCenterX = Math.Max(0, Math.Min(1, (left + right) / 2));
                        appearance.RadialCenterY = Math.Max(0, Math.Min(1, (top + bottom) / 2));
                        appearance.RadialOriginX = appearance.RadialCenterX;
                        appearance.RadialOriginY = appearance.RadialCenterY;
                        appearance.RadialRadiusX = Math.Max(.001, Math.Min(1, (right - left) / 2));
                        appearance.RadialRadiusY = Math.Max(.001, Math.Min(1, (bottom - top) / 2));
                    }
                    visual.FillColor = stops[0].Color;
                    visual.Appearance = appearance;
                    return;
                }
            }

            visual.FillColor = ReadColor(shapeProperties?.Element(A + "solidFill"), "#00FFFFFF");
        }

        private List<ShapeGradientStop> ReadGradientStops(XElement gradient)
        {
            List<ShapeGradientStop> stops = gradient?.Element(A + "gsLst")?.Elements(A + "gs")
                .Select(stop =>
                {
                    XElement color = stop.Elements().FirstOrDefault();
                    double offset = ParseDouble((string)stop.Attribute("pos"), double.NaN) / 100000.0;
                    string value = ReadColorElement(color, null);
                    if (double.IsNaN(offset) || double.IsInfinity(offset) || string.IsNullOrWhiteSpace(value)) return null;
                    return new ShapeGradientStop { Offset = Clamp(offset, 0, 1), Color = value };
                })
                .Where(stop => stop != null)
                .OrderBy(stop => stop.Offset)
                .Take(32)
                .ToList();
            return stops?.Count >= 2 ? stops : null;
        }

        private static double NormalizeGradientAngle(double angle)
        {
            double normalized = angle % 360;
            if (normalized < 0) normalized += 360;
            return normalized;
        }

        private static VectorShape ReadPresetVector(string preset)
        {
            if (preset == "hexagon") return new VectorShape { Kind = VectorKind.RegularPolygon, Sides = 6 };
            if (preset == "rightArrow") return new VectorShape { Kind = VectorKind.BlockArrow };
            if (preset == "downArrow") return new VectorShape { Kind = VectorKind.BlockArrow };
            if (preset == "cloud") return ReadCloudVector(false);
            if (preset == "cloudCallout") return ReadCloudVector(true);
            if (preset == "irregularSeal1") return ReadBurstVector();
            if (preset == "flowChartPunchedTape") return CreatePresetPath(VectorKind.Polygon,
                0, .15, .12, .07, .25, .02, .38, .07, .5, .15, .62, .23, .75, .2, .88, .12, 1, .08,
                1, .82, .88, .88, .75, .96, .62, .93, .5, .85, .38, .77, .25, .8, .12, .88, 0, .92);
            if (preset == "leftBrace" || preset == "rightBrace") return ReadBraceVector(preset == "leftBrace");
            if (preset == "borderCallout2") return CreatePresetPath(VectorKind.Polygon,
                .08, 0, 1, 0, 1, .84, .48, .84, .15, 1, .24, .84, .08, .84);
            if (preset == "upDownArrow") return new VectorShape
            {
                Kind = VectorKind.Polygon,
                Points = new List<MotionPoint>
                {
                    new MotionPoint { X = .36, Y = .28 }, new MotionPoint { X = .16, Y = .28 },
                    new MotionPoint { X = .5, Y = 0 }, new MotionPoint { X = .84, Y = .28 },
                    new MotionPoint { X = .64, Y = .28 }, new MotionPoint { X = .64, Y = .72 },
                    new MotionPoint { X = .84, Y = .72 }, new MotionPoint { X = .5, Y = 1 },
                    new MotionPoint { X = .16, Y = .72 }, new MotionPoint { X = .36, Y = .72 }
                }
            };
            return null;
        }

        private static VectorShape ReadCloudVector(bool callout)
        {
            return callout
                ? CreatePresetPath(VectorKind.Polygon,
                    .25, .22, .32, .08, .45, .12, .53, .20, .62, .11, .76, .15, .84, .27, .96, .29,
                    .98, .42, .92, .52, .97, .64, .93, .77, .82, .82, .72, .79, .67, .91, .54, .95,
                    .45, .88, .34, .96, .22, .91, .19, .80, .09, .78, .03, .68, .05, .57, .16, .50,
                    .09, .47, .02, .43, .11, .40, .17, .34)
                : CreatePresetPath(VectorKind.Polygon,
                    .16, .40, .07, .36, .04, .27, .08, .18, .17, .14, .26, .16, .30, .07, .41, .04,
                    .51, .08, .55, .18, .66, .11, .79, .15, .83, .25, .93, .27, .98, .38, .95, .50,
                    .86, .57, .95, .66, .93, .77, .84, .83, .73, .81, .68, .91, .55, .95, .46, .89,
                    .34, .96, .22, .91, .18, .81, .08, .80, .02, .71, .03, .59, .13, .53, .05, .47,
                    .07, .41);
        }

        private static VectorShape ReadBurstVector()
        {
            const int pointCount = 24;
            var coordinates = new double[pointCount * 2];
            for (int index = 0; index < pointCount; index++)
            {
                double angle = index * Math.PI * 2 / pointCount - Math.PI / 2;
                double radius = index % 2 == 0
                    ? .46 + .04 * Math.Sin(index * Math.PI / 6)
                    : .35 + .035 * Math.Cos(index * Math.PI / 4);
                coordinates[index * 2] = .5 + radius * Math.Cos(angle);
                coordinates[index * 2 + 1] = .5 + radius * Math.Sin(angle);
            }
            return CreatePresetPath(VectorKind.Polygon, coordinates);
        }

        private static VectorShape ReadBraceVector(bool left)
        {
            var points = CreatePresetPath(VectorKind.Polyline,
                .9, 0, .7, 0, .57, .06, .52, .18, .52, .37, .46, .46, .2, .5,
                .46, .54, .52, .63, .52, .82, .57, .94, .7, 1, .9, 1);
            if (!left)
                foreach (MotionPoint point in points.Points)
                    point.X = 1 - point.X;
            return points;
        }

        private static VectorShape CreatePresetPath(VectorKind kind, params double[] coordinates)
        {
            if (coordinates.Length % 2 != 0)
                throw new InvalidOperationException("Office 预设图形路径必须由坐标对组成。");
            var points = new List<MotionPoint>(coordinates.Length / 2);
            for (int index = 0; index < coordinates.Length; index += 2)
                points.Add(new MotionPoint { X = coordinates[index], Y = coordinates[index + 1] });
            return new VectorShape { Kind = kind, Points = points };
        }

        private static double PresetRotation(string preset) => preset == "downArrow" ? 90 : 0;

        private static VectorShape ReadCustomVector(XElement customGeometry)
        {
            List<XElement> paths = customGeometry.Element(A + "pathLst")?.Elements(A + "path").ToList();
            if (paths == null || paths.Count != 1) return null;
            XElement path = paths[0];
            double pathWidth = ParseDouble((string)path.Attribute("w"), 0);
            double pathHeight = ParseDouble((string)path.Attribute("h"), 0);
            if (pathWidth <= 0 || pathHeight <= 0) return null;

            var points = new List<MotionPoint>();
            double currentX = 0, currentY = 0;
            bool hasCurrent = false;
            bool closed = false;
            foreach (XElement command in path.Elements())
            {
                if (command.Name == A + "close")
                {
                    closed = true;
                    continue;
                }
                if (command.Name == A + "moveTo" || command.Name == A + "lnTo")
                {
                    XElement point = command.Element(A + "pt");
                    if (point == null || !TryReadPathPoint(point, pathWidth, pathHeight, out currentX, out currentY)) return null;
                    if (command.Name == A + "moveTo" && points.Count > 0) return null;
                    points.Add(new MotionPoint { X = currentX, Y = currentY });
                    if (points.Count > 2048) return null;
                    hasCurrent = true;
                    continue;
                }
                if (command.Name == A + "cubicBezTo" && hasCurrent)
                {
                    List<XElement> controls = command.Elements(A + "pt").ToList();
                    if (controls.Count != 3 || controls.Any(control =>
                        !TryReadPathPoint(control, pathWidth, pathHeight, out _, out _))) return null;
                    TryReadPathPoint(controls[0], pathWidth, pathHeight, out double firstX, out double firstY);
                    TryReadPathPoint(controls[1], pathWidth, pathHeight, out double secondX, out double secondY);
                    TryReadPathPoint(controls[2], pathWidth, pathHeight, out double endX, out double endY);
                    double startX = currentX, startY = currentY;
                    for (int step = 1; step <= 8; step++)
                    {
                        double t = step / 8.0, inverse = 1 - t;
                        points.Add(new MotionPoint
                        {
                            X = inverse * inverse * inverse * startX + 3 * inverse * inverse * t * firstX +
                                3 * inverse * t * t * secondX + t * t * t * endX,
                            Y = inverse * inverse * inverse * startY + 3 * inverse * inverse * t * firstY +
                                3 * inverse * t * t * secondY + t * t * t * endY
                        });
                    }
                    if (points.Count > 2048) return null;
                    currentX = endX;
                    currentY = endY;
                    continue;
                }
                return null;
            }

            if (points.Count < (closed ? 3 : 2) || points.Count > 2048) return null;
            return new VectorShape
            {
                Kind = closed ? VectorKind.Polygon : VectorKind.Polyline,
                Points = points
            };
        }

        private static bool TryReadPathPoint(XElement point, double width, double height, out double x, out double y)
        {
            x = ParseDouble((string)point.Attribute("x"), double.NaN) / width;
            y = ParseDouble((string)point.Attribute("y"), double.NaN) / height;
            return !double.IsNaN(x) && !double.IsNaN(y) && !double.IsInfinity(x) && !double.IsInfinity(y) &&
                x >= 0 && x <= 1 && y >= 0 && y <= 1;
        }

        private string ConvertMathToMarkup(XElement node, int depth = 0)
        {
            if (node == null || depth >= MaximumRecursionDepth) return string.Empty;
            if (node.Name == M + "oMathPara" || node.Name == M + "oMath" || node.Name == M + "e")
                return string.Concat(node.Elements().Select(child => ConvertMathToMarkup(child, depth + 1)));
            if (node.Name == M + "r")
                return EscapeMathText(string.Concat(node.Descendants(M + "t").Select(text => text.Value)));
            if (node.Name == M + "f")
                return "\\frac{" + ConvertMathChild(node, "num", depth + 1) + "}{" + ConvertMathChild(node, "den", depth + 1) + "}";
            if (node.Name == M + "rad")
                return "\\sqrt{" + ConvertMathChild(node, "e", depth + 1) + "}";
            if (node.Name == M + "m")
            {
                string[] rows = node.Elements(M + "mr").Select(row =>
                    string.Join("&", row.Elements(M + "e").Select(cell => ConvertMathToMarkup(cell, depth + 1)))).ToArray();
                return rows.Length == 0 ? string.Empty : "\\matrix{" + string.Join(@"\\", rows) + "}";
            }
            if (node.Name == M + "sSub")
                return ConvertMathChild(node, "e", depth + 1) + "_{" + ConvertMathChild(node, "sub", depth + 1) + "}";
            if (node.Name == M + "sSup")
                return ConvertMathChild(node, "e", depth + 1) + "^{" + ConvertMathChild(node, "sup", depth + 1) + "}";
            if (node.Name == M + "sSubSup")
                return ConvertMathChild(node, "e", depth + 1) + "_{" + ConvertMathChild(node, "sub", depth + 1) + "}^{" + ConvertMathChild(node, "sup", depth + 1) + "}";
            if (node.Name == M + "t") return EscapeMathText(node.Value);
            return string.Concat(node.Elements().Select(child => ConvertMathToMarkup(child, depth + 1)));
        }

        private string ConvertMathChild(XElement parent, string name, int depth)
        {
            XElement child = parent.Elements(M + name).FirstOrDefault();
            return child == null ? string.Empty : ConvertMathToMarkup(child, depth);
        }

        private static string EscapeMathText(string value)
        {
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("{", "\\{")
                .Replace("}", "\\}").Replace("^", "\\^").Replace("_", "\\_");
        }

        private bool TryImportMedia(XElement item, BoardPage page, IDictionary<string, string> relationships)
        {
            XElement mediaReference = item.Descendants().FirstOrDefault(element =>
                element.Name.LocalName == "videoFile" || element.Name.LocalName == "audioFile");
            if (mediaReference == null) return false;

            string relationshipId = (string)mediaReference.Attribute(R + "link") ??
                (string)mediaReference.Attribute(R + "embed");
            if (string.IsNullOrWhiteSpace(relationshipId) || !relationships.TryGetValue(relationshipId, out string mediaPart))
            {
                SkipItem("mediaRelationship");
                return true;
            }

            if (Uri.TryCreate(mediaPart, UriKind.Absolute, out Uri externalUri))
            {
                if (!IsSupportedExternalMediaUri(externalUri))
                {
                    SkipItem("externalMediaUrl");
                    return true;
                }

                ReadElementBounds(item, BoardElementType.WebLink, out double externalLeft, out double externalTop,
                    out double externalWidth, out double externalHeight);
                page.Elements.Add(new BoardElement
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Type = BoardElementType.WebLink,
                    Left = externalLeft,
                    Top = externalTop,
                    Width = externalWidth,
                    Height = externalHeight,
                    Content = externalUri.AbsoluteUri
                });
                return true;
            }

            if (!_entries.TryGetValue(mediaPart, out ZipArchiveEntry mediaEntry) || mediaEntry.Length <= 0 ||
                mediaEntry.Length > DocumentCapacity.MaximumMediaFileBytes)
            {
                SkipItem("mediaPayload");
                return true;
            }

            string extension = Path.GetExtension(mediaPart).ToLowerInvariant();
            BoardElementType type = extension == ".mp4" || extension == ".wmv" ? BoardElementType.Video
                : extension == ".mp3" || extension == ".wav" ? BoardElementType.Audio : (BoardElementType)(-1);
            if (type == (BoardElementType)(-1))
            {
                SkipItem("mediaType");
                return true;
            }

            try
            {
                if (!_mediaIdsByPart.TryGetValue(mediaPart, out string mediaId))
                {
                    using (Stream input = mediaEntry.Open())
                    {
                        BoardMedia media = _document.Media.Import(Path.GetFileName(mediaPart), input, mediaEntry.Length);
                        mediaId = media.Id;
                    }
                    _mediaIdsByPart.Add(mediaPart, mediaId);
                }

                ReadElementBounds(item, type, out double left, out double top, out double width, out double height);
                string coverAssetId = null;
                if (type == BoardElementType.Video)
                {
                    XElement poster = item.Descendants(A + "blip").FirstOrDefault();
                    string posterRelationshipId = (string)poster?.Attribute(R + "embed");
                    if (!string.IsNullOrWhiteSpace(posterRelationshipId))
                        TryImportImageAsset(posterRelationshipId, relationships, out coverAssetId);
                }
                page.Elements.Add(new BoardElement
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Type = type,
                    Left = left,
                    Top = top,
                    Width = width,
                    Height = height,
                    AssetId = mediaId,
                    Content = Path.GetFileName(mediaPart),
                    FillColor = type == BoardElementType.Video ? "#FFE7F4FF" : "#FFEAF7EE",
                    TextColor = type == BoardElementType.Video ? "#FF18569A" : "#FF287044",
                    MediaSettings = new MediaSettings { CoverAssetId = coverAssetId }
                });
            }
            catch (InvalidDataException)
            {
                SkipItem("mediaImport");
            }
            return true;
        }

        private void ReadElementBounds(XElement item, BoardElementType type, out double left, out double top,
            out double width, out double height)
        {
            XElement transform = item.Element(P + "spPr")?.Element(A + "xfrm");
            if (TryGetBounds(transform, out left, out top, out width, out height)) return;

            width = type == BoardElementType.Video ? 480 : 236;
            height = type == BoardElementType.Video ? 270 : 58;
            left = Math.Max(0, (_document.CanvasWidth - width) / 2);
            top = Math.Max(0, (_document.CanvasHeight - height) / 2);
        }

        private static bool IsSupportedExternalMediaUri(Uri uri) => uri != null && uri.IsAbsoluteUri &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
            !string.IsNullOrEmpty(uri.Host) && string.IsNullOrEmpty(uri.UserInfo) && uri.AbsoluteUri.Length <= 2048;

        private void ImportPicture(XElement picture, BoardPage page, IDictionary<string, string> relationships)
        {
            XElement transform = picture.Element(P + "spPr")?.Element(A + "xfrm");
            if (!TryGetBounds(transform, out double left, out double top, out double width, out double height))
            {
                SkipItem("pictureBounds");
                return;
            }

            string relationshipId = (string)picture.Descendants(A + "blip").FirstOrDefault()?.Attribute(R + "embed");
            if (!TryImportImageAsset(relationshipId, relationships, out string assetId))
            {
                return;
            }

            BoardElement element = BoardElement.CreateImage(assetId, left, top, width, height);
            element.Rotation = ReadRotation(transform);
            page.Elements.Add(element);
        }

        private bool TryImportImageAsset(string relationshipId, IDictionary<string, string> relationships, out string assetId)
        {
            assetId = null;
            if (string.IsNullOrWhiteSpace(relationshipId) || !relationships.TryGetValue(relationshipId, out string imagePart))
            {
                SkipItem("pictureRelationship");
                return false;
            }

            if (!_assetIdsByPart.TryGetValue(imagePart, out assetId))
            {
                if (!_entries.TryGetValue(imagePart, out ZipArchiveEntry imageEntry) || imageEntry.Length <= 0 ||
                    imageEntry.Length > MaximumImageLength || _assets.Count >= DocumentCapacity.MaximumAssets ||
                    _assets.Sum(asset => (long)asset.Data.Length) + imageEntry.Length > DocumentCapacity.MaximumAssetBytes)
                {
                    SkipItem("picturePayload");
                    return false;
                }

                string contentType = GetContentType(imagePart);
                if (contentType != "image/png" && contentType != "image/jpeg" &&
                    contentType != "image/bmp" && contentType != "image/gif")
                {
                    SkipItem("pictureType");
                    return false;
                }

                byte[] bytes = ReadEntryBytes(imageEntry, MaximumImageLength);
                assetId = Guid.NewGuid().ToString("N");
                _assets.Add(new BoardAsset
                {
                    Id = assetId,
                    FileName = Path.GetFileName(imagePart),
                    ContentType = contentType,
                    Data = bytes
                });
                _assetIdsByPart.Add(imagePart, assetId);
            }
            return true;
        }

        private void ImportTable(XElement graphicFrame, BoardPage page)
        {
            XElement table = graphicFrame.Descendants(A + "tbl").FirstOrDefault();
            XElement transform = graphicFrame.Element(P + "xfrm");
            if (table == null || !TryGetBounds(transform, out double left, out double top, out double width, out double height))
            {
                SkipItem("tableBounds");
                return;
            }

            List<XElement> sourceRows = table.Elements(A + "tr").ToList();
            List<XElement> gridColumns = table.Element(A + "tblGrid")?.Elements(A + "gridCol").ToList() ?? new List<XElement>();
            int columnCount = gridColumns.Count > 0
                ? gridColumns.Count
                : sourceRows.Select(row => row.Elements(A + "tc").Count()).DefaultIfEmpty(0).Max();
            if (sourceRows.Count == 0 || sourceRows.Count > 50 || columnCount == 0 || columnCount > 50 ||
                sourceRows.Any(row => row.Elements(A + "tc").Count() > columnCount))
            {
                SkipItem("tableStructure");
                return;
            }

            var importedTable = new BoardTable
            {
                Widths = ReadTableWeights(gridColumns.Select(column => (string)column.Attribute("w")), columnCount),
                Heights = ReadTableWeights(sourceRows.Select(row => (string)row.Attribute("h")), sourceRows.Count),
                Cells = new List<BoardCell>(sourceRows.Count * columnCount)
            };
            var rows = new List<string[]>(sourceRows.Count);
            bool invalidSpan = false;
            for (int rowIndex = 0; rowIndex < sourceRows.Count; rowIndex++)
            {
                XElement sourceRow = sourceRows[rowIndex];
                List<XElement> sourceCells = sourceRow.Elements(A + "tc").ToList();
                var row = new string[columnCount];
                for (int column = 0; column < columnCount; column++)
                {
                    XElement sourceCell = column < sourceCells.Count ? sourceCells[column] : null;
                    string cellText = sourceCell == null ? string.Empty : string.Concat(
                        sourceCell.Descendants(A + "t").Select(text => text.Value));
                    cellText = cellText.Replace("|", "｜").Replace("\r", " ").Replace("\n", " ");
                    row[column] = cellText;

                    XElement properties = sourceCell?.Element(A + "tcPr");
                    XElement borderFill = properties?.Elements().Where(element =>
                        element.Name == A + "lnL" || element.Name == A + "lnR" ||
                        element.Name == A + "lnT" || element.Name == A + "lnB")
                        .Select(line => line.Element(A + "solidFill")).FirstOrDefault(fill => fill != null);
                    string paragraphAlignment = (string)sourceCell?.Descendants(A + "p")
                        .Select(paragraph => paragraph.Element(A + "pPr"))
                        .FirstOrDefault(paragraph => paragraph != null)?.Attribute("algn");
                    int rowSpan = ReadTableSpan((string)properties?.Attribute("rowSpan"));
                    int columnSpan = ReadTableSpan((string)properties?.Attribute("gridSpan"));
                    if (rowSpan == 0 || columnSpan == 0 || rowSpan > sourceRows.Count - rowIndex ||
                        columnSpan > columnCount - column)
                        invalidSpan = true;
                    importedTable.Cells.Add(new BoardCell
                    {
                        Text = cellText,
                        Fill = ReadColor(properties?.Element(A + "solidFill"), null),
                        Border = ReadColor(borderFill, null),
                        Alignment = paragraphAlignment == "ctr" ? 1 : paragraphAlignment == "r" ? 2 : 0,
                        Rows = rowSpan == 0 ? 1 : rowSpan,
                        Columns = columnSpan == 0 ? 1 : columnSpan
                    });
                }
                rows.Add(row);
            }

            try
            {
                if (invalidSpan) throw new InvalidOperationException();
                importedTable.Validate();
            }
            catch (InvalidOperationException)
            {
                SkipItem("tableSpan");
                return;
            }
            var element = new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.Table,
                Left = left,
                Top = top,
                Width = width,
                Height = height,
                Content = string.Join("\n", rows.Select(row => string.Join("|", row))),
                FillColor = "#FFFFFFFF",
                TextColor = "#FF202733",
                FontSize = 14,
                Table = importedTable
            };
            page.Elements.Add(element);
        }

        private static int ReadTableSpan(string value)
        {
            long span = ParsePositiveLong(value);
            return span == 0 ? 1 : span <= 50 ? (int)span : 0;
        }

        private static List<double> ReadTableWeights(IEnumerable<string> dimensions, int count)
        {
            long[] values = dimensions.Select(ParsePositiveLong).ToArray();
            if (values.Length != count || values.Any(value => value == 0))
                return Enumerable.Repeat(1.0, count).ToList();

            long maximum = values.Max();
            return values.Select(value => Math.Max(0.000001, value * 1000.0 / maximum)).ToList();
        }

        private BoardElement CreateTextElement(XElement textBody, double left, double top, double width, double height,
            XElement inheritedTextDefaults = null)
        {
            var richText = new BoardRichText();
            XElement bodyProperties = textBody.Element(A + "bodyPr");
            foreach (XElement paragraphElement in textBody.Elements(A + "p"))
            {
                XElement paragraphProperties = paragraphElement.Element(A + "pPr");
                XElement defaultRunProperties = MergeRunProperties(
                    paragraphProperties?.Element(A + "defRPr"), inheritedTextDefaults);
                var paragraph = new BoardTextParagraph
                {
                    Alignment = ReadParagraphAlignment((string)paragraphProperties?.Attribute("algn")),
                    LineSpacing = ReadLineSpacing(paragraphProperties),
                    LeftIndent = Clamp(ScalePptValue(ParseLong((string)paragraphProperties?.Attribute("marL"))), 0, 2000),
                    FirstLineIndent = Clamp(ScalePptValue(ParseLong((string)paragraphProperties?.Attribute("indent"))), -2000, 2000)
                };

                XElement bullet = paragraphProperties?.Elements().FirstOrDefault(element =>
                    element.Name == A + "buChar" || element.Name == A + "buAutoNum");
                paragraph.Marker = ReadParagraphMarker(bullet);

                foreach (XNode node in paragraphElement.Nodes())
                {
                    XElement run = node as XElement;
                    if (run == null) continue;
                    if (run.Name == A + "r" || run.Name == A + "fld")
                    {
                        string value = string.Concat(run.Descendants(A + "t").Select(text => text.Value));
                        if (value.Length > 0)
                            paragraph.Runs.Add(ReadTextRun(value, run.Element(A + "rPr"), defaultRunProperties));
                    }
                    else if (run.Name == A + "br")
                    {
                            paragraph.Runs.Add(ReadTextRun("\n", run.Element(A + "rPr"), defaultRunProperties));
                    }
                }

                if (paragraph.Runs.Count == 0)
                    paragraph.Runs.Add(ReadTextRun(string.Empty, null, defaultRunProperties));
                richText.Paragraphs.Add(paragraph);
            }

            if (richText.Paragraphs.Count == 0)
                richText.Paragraphs.Add(new BoardTextParagraph
                {
                    Runs = new List<BoardTextRun> { ReadTextRun(string.Empty, null, inheritedTextDefaults) }
                });

            string plainText = richText.PlainText;
            BoardTextRun firstRun = richText.Paragraphs.SelectMany(paragraph => paragraph.Runs).First();
            var element = BoardElement.CreateText(left, top);
            element.Width = width;
            element.Height = height;
            element.Content = plainText;
            element.RichText = richText;
            element.FontFamily = firstRun.FontFamily;
            element.FontSize = firstRun.FontSize;
            element.TextColor = firstRun.Color;
            element.IsBold = firstRun.Bold;
            element.IsItalic = firstRun.Italic;
            string anchor = (string)bodyProperties?.Attribute("anchor");
            element.TextVerticalAlignment = anchor == "ctr" ? BoardTextVerticalAlignment.Center
                : anchor == "b" ? BoardTextVerticalAlignment.Bottom : BoardTextVerticalAlignment.Top;
            return element;
        }

        private BoardTextRun ReadTextRun(string value, XElement properties, XElement inheritedProperties = null)
        {
            properties = MergeRunProperties(properties, inheritedProperties);
            string typeface = (string)properties?.Element(A + "latin")?.Attribute("typeface") ??
                (string)properties?.Element(A + "ea")?.Attribute("typeface");
            typeface = ResolveTypeface(typeface);
            double fontSize = ParseDouble((string)properties?.Attribute("sz"), 1800) / 100.0;
            fontSize = Math.Max(1, Math.Min(1000, fontSize));
            return new BoardTextRun
            {
                Text = value,
                FontFamily = typeface,
                FontSize = fontSize,
                Color = ReadColor(properties?.Element(A + "solidFill"), "#FF202733"),
                Bold = ReadBoolean((string)properties?.Attribute("b")),
                Italic = ReadBoolean((string)properties?.Attribute("i")),
                Underline = HasTextDecoration((string)properties?.Attribute("u")),
                Strikethrough = HasTextDecoration((string)properties?.Attribute("strike")),
                Script = ReadScript(properties)
            };
        }

        private static XElement MergeRunProperties(XElement local, XElement inherited)
        {
            if (local == null) return inherited;
            if (inherited == null) return local;
            var merged = new XElement(inherited);
            foreach (XAttribute attribute in local.Attributes())
            {
                merged.SetAttributeValue(attribute.Name, attribute.Value);
            }
            foreach (XElement child in local.Elements())
            {
                merged.Element(child.Name)?.Remove();
                merged.Add(new XElement(child));
            }
            return merged;
        }

        private string ResolveTypeface(string typeface)
        {
            if (_themeFonts.TryGetValue(typeface ?? string.Empty, out string themeTypeface) &&
                BoardElement.IsValidFontFamily(themeTypeface))
                return themeTypeface;
            if (!BoardElement.IsValidFontFamily(typeface) || typeface.StartsWith("+mj-", StringComparison.Ordinal) ||
                typeface.StartsWith("+mn-", StringComparison.Ordinal))
                return BoardElement.DefaultFontFamily;
            return typeface;
        }

        private string ReadSlideBackground(XElement slideRoot)
        {
            XElement backgroundProperties = slideRoot?.Element(P + "cSld")?.Element(P + "bg")?.Element(P + "bgPr");
            return ReadColor(backgroundProperties?.Element(A + "solidFill"), "#FFFFFFFF");
        }

        private string ReadColor(XElement fill, string fallback)
        {
            if (fill == null) return fallback;
            XElement color = fill.Elements().FirstOrDefault(element =>
                element.Name == A + "srgbClr" || element.Name == A + "sysClr" || element.Name == A + "schemeClr");
            return ReadColorElement(color, fallback);
        }

        private string ReadColorElement(XElement color, string fallback)
        {
            if (color == null) return fallback;

            string rgb = color.Name == A + "srgbClr" ? (string)color.Attribute("val")
                : color.Name == A + "sysClr" ? (string)color.Attribute("lastClr")
                : _themeColors.TryGetValue((string)color.Attribute("val") ?? string.Empty, out string themeColor)
                    ? themeColor : null;
            if (string.IsNullOrWhiteSpace(rgb) || rgb.Length != 6 || !rgb.All(Uri.IsHexDigit)) return fallback;

            int red = int.Parse(rgb.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int green = int.Parse(rgb.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int blue = int.Parse(rgb.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            double alpha = 1;
            foreach (XElement transform in color.Elements())
            {
                double value = ParseDouble((string)transform.Attribute("val"), 100000) / 100000.0;
                if (transform.Name == A + "alpha") alpha = value;
                else if (transform.Name == A + "alphaMod") alpha *= value;
                else if (transform.Name == A + "alphaOff") alpha += value;
                else if (transform.Name == A + "lumMod")
                    AdjustLuminosity(ref red, ref green, ref blue, value, 0);
                else if (transform.Name == A + "lumOff")
                    AdjustLuminosity(ref red, ref green, ref blue, 1, value);
                else if (transform.Name == A + "tint")
                {
                    red = (int)Math.Round(red + (255 - red) * value);
                    green = (int)Math.Round(green + (255 - green) * value);
                    blue = (int)Math.Round(blue + (255 - blue) * value);
                }
                else if (transform.Name == A + "shade")
                {
                    red = (int)Math.Round(red * value);
                    green = (int)Math.Round(green * value);
                    blue = (int)Math.Round(blue * value);
                }
            }

            red = Math.Max(0, Math.Min(255, red));
            green = Math.Max(0, Math.Min(255, green));
            blue = Math.Max(0, Math.Min(255, blue));
            int alphaByte = Math.Max(0, Math.Min(255, (int)Math.Round(alpha * 255)));
            return "#" + alphaByte.ToString("X2", CultureInfo.InvariantCulture) + red.ToString("X2", CultureInfo.InvariantCulture) +
                green.ToString("X2", CultureInfo.InvariantCulture) + blue.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static void AdjustLuminosity(ref int red, ref int green, ref int blue, double multiplier, double offset)
        {
            double r = red / 255.0, g = green / 255.0, b = blue / 255.0;
            double maximum = Math.Max(r, Math.Max(g, b));
            double minimum = Math.Min(r, Math.Min(g, b));
            double lightness = (maximum + minimum) / 2;
            double hue = 0, saturation = 0;
            double difference = maximum - minimum;
            if (difference > 0)
            {
                saturation = lightness > .5 ? difference / (2 - maximum - minimum) : difference / (maximum + minimum);
                if (maximum == r) hue = (g - b) / difference + (g < b ? 6 : 0);
                else if (maximum == g) hue = (b - r) / difference + 2;
                else hue = (r - g) / difference + 4;
                hue /= 6;
            }

            lightness = Math.Max(0, Math.Min(1, lightness * multiplier + offset));
            if (saturation == 0)
            {
                red = green = blue = (int)Math.Round(lightness * 255);
                return;
            }

            double q = lightness < .5 ? lightness * (1 + saturation) : lightness + saturation - lightness * saturation;
            double p = 2 * lightness - q;
            red = (int)Math.Round(HueToRgb(p, q, hue + 1.0 / 3) * 255);
            green = (int)Math.Round(HueToRgb(p, q, hue) * 255);
            blue = (int)Math.Round(HueToRgb(p, q, hue - 1.0 / 3) * 255);
        }

        private static double HueToRgb(double p, double q, double hue)
        {
            if (hue < 0) hue += 1;
            if (hue > 1) hue -= 1;
            if (hue < 1.0 / 6) return p + (q - p) * 6 * hue;
            if (hue < 1.0 / 2) return q;
            if (hue < 2.0 / 3) return p + (q - p) * (2.0 / 3 - hue) * 6;
            return p;
        }

        private static bool HasTextDecoration(string value) => !string.IsNullOrWhiteSpace(value) &&
            value != "none" && value != "noStrike" && value != "0" && !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);

        private Dictionary<string, string> ReadRelationships(string sourcePart, string parentType, out string parentPart)
        {
            parentPart = null;
            string relationshipsPart = RelationshipPartPath(sourcePart);
            var relationships = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!_entries.ContainsKey(relationshipsPart)) return relationships;
            XDocument document = ReadXml(relationshipsPart);
            foreach (XElement relationship in document.Root?.Elements(Rel + "Relationship") ?? Enumerable.Empty<XElement>())
            {
                string id = (string)relationship.Attribute("Id");
                string target = (string)relationship.Attribute("Target");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target))
                    continue;
                bool external = string.Equals((string)relationship.Attribute("TargetMode"), "External",
                    StringComparison.OrdinalIgnoreCase);
                string type = (string)relationship.Attribute("Type") ?? string.Empty;
                if (external)
                {
                    if (type.EndsWith("/video", StringComparison.Ordinal) || type.EndsWith("/audio", StringComparison.Ordinal))
                        relationships[id] = target;
                    continue;
                }

                relationships[id] = ResolvePartTarget(sourcePart, target);
                if (parentType != null && (string)relationship.Attribute("Type") == RelationshipNamespace + "/" + parentType)
                    parentPart = relationships[id];
            }
            return relationships;
        }

        private static string ResolvePartTarget(string sourcePart, string target)
        {
            string decodedTarget = Uri.UnescapeDataString(target.Replace('\\', '/'));
            var segments = new List<string>();
            if (!decodedTarget.StartsWith("/", StringComparison.Ordinal))
            {
                int separator = sourcePart.LastIndexOf('/');
                if (separator >= 0)
                    segments.AddRange(sourcePart.Substring(0, separator).Split('/').Where(segment => segment.Length > 0));
            }

            foreach (string segment in decodedTarget.TrimStart('/').Split('/'))
            {
                if (segment.Length == 0 || segment == ".") continue;
                if (segment == "..")
                {
                    if (segments.Count == 0) throw new InvalidDataException("PowerPoint 关系路径越出包目录。");
                    segments.RemoveAt(segments.Count - 1);
                }
                else
                {
                    segments.Add(segment);
                }
            }
            return string.Join("/", segments);
        }

        private void ParseContentTypes(out Dictionary<string, string> defaults,
            out Dictionary<string, string> overrides)
        {
            defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            overrides = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!_entries.ContainsKey("[Content_Types].xml")) return;
            XDocument contentTypes = ReadXml("[Content_Types].xml");
            foreach (XElement entry in contentTypes.Root?.Elements(Ct + "Default") ?? Enumerable.Empty<XElement>())
            {
                string extension = (string)entry.Attribute("Extension");
                string contentType = (string)entry.Attribute("ContentType");
                if (!string.IsNullOrWhiteSpace(extension) && !string.IsNullOrWhiteSpace(contentType))
                    defaults[extension] = contentType;
            }
            foreach (XElement entry in contentTypes.Root?.Elements(Ct + "Override") ?? Enumerable.Empty<XElement>())
            {
                string partName = ((string)entry.Attribute("PartName") ?? string.Empty).TrimStart('/');
                string contentType = (string)entry.Attribute("ContentType");
                if (partName.Length > 0 && !string.IsNullOrWhiteSpace(contentType))
                    overrides[partName] = contentType;
            }
        }

        private string ThemePartForLayout(string layoutPart)
        {
            if (layoutPart == null) return null;

            ReadRelationships(layoutPart, "slideMaster", out string masterPart);
            if (masterPart == null) return null;
            ReadRelationships(masterPart, "theme", out string themePart);
            return themePart;
        }

        private static string NormalizePartPath(string path) =>
            (path ?? string.Empty).Replace('\\', '/').TrimStart('/');

        private Dictionary<string, string> LoadThemeColors(string themePart)
        {
            string resolvedPart = themePart != null ? NormalizePartPath(themePart) : null;
            if (resolvedPart == null || !_entries.ContainsKey(resolvedPart))
                resolvedPart = _entries.Keys.FirstOrDefault(key =>
                    key.StartsWith("ppt/theme/", StringComparison.OrdinalIgnoreCase) &&
                    key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
            if (resolvedPart == null) return new Dictionary<string, string>(StringComparer.Ordinal);
            if (_themeColorsByPart.TryGetValue(resolvedPart, out Dictionary<string, string> cached))
                return cached;

            XDocument theme = ReadXml(resolvedPart);
            var colors = new Dictionary<string, string>(StringComparer.Ordinal);
            XElement scheme = theme.Descendants(A + "clrScheme").FirstOrDefault();
            foreach (XElement entry in scheme?.Elements() ?? Enumerable.Empty<XElement>())
            {
                XElement color = entry.Elements().FirstOrDefault();
                string value = color?.Name == A + "sysClr"
                    ? (string)color.Attribute("lastClr")
                    : (string)color?.Attribute("val");
                if (!string.IsNullOrWhiteSpace(value) && value.Length == 6 && value.All(Uri.IsHexDigit))
                    colors[entry.Name.LocalName] = value.ToUpperInvariant();
            }
            if (colors.TryGetValue("lt1", out string light1)) colors["bg1"] = light1;
            if (colors.TryGetValue("dk1", out string dark1)) colors["tx1"] = dark1;
            if (colors.TryGetValue("lt2", out string light2)) colors["bg2"] = light2;
            if (colors.TryGetValue("dk2", out string dark2)) colors["tx2"] = dark2;
            _themeColorsByPart.Add(resolvedPart, colors);
            return colors;
        }

        private Dictionary<string, string> LoadThemeFonts(string themePart)
        {
            string resolvedPart = themePart != null ? NormalizePartPath(themePart) : null;
            if (resolvedPart == null || !_entries.ContainsKey(resolvedPart))
                resolvedPart = _entries.Keys.FirstOrDefault(key =>
                    key.StartsWith("ppt/theme/", StringComparison.OrdinalIgnoreCase) &&
                    key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
            if (resolvedPart == null) return new Dictionary<string, string>(StringComparer.Ordinal);
            if (_themeFontsByPart.TryGetValue(resolvedPart, out Dictionary<string, string> cached))
                return cached;

            XDocument theme = ReadXml(resolvedPart);
            XElement fontScheme = theme.Descendants(A + "fontScheme").FirstOrDefault();
            XElement majorFont = fontScheme?.Element(A + "majorFont");
            XElement minorFont = fontScheme?.Element(A + "minorFont");
            var fonts = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["+mj-lt"] = (string)majorFont?.Element(A + "latin")?.Attribute("typeface"),
                ["+mj-ea"] = (string)majorFont?.Element(A + "ea")?.Attribute("typeface"),
                ["+mn-lt"] = (string)minorFont?.Element(A + "latin")?.Attribute("typeface"),
                ["+mn-ea"] = (string)minorFont?.Element(A + "ea")?.Attribute("typeface")
            };
            _themeFontsByPart.Add(resolvedPart, fonts);
            return fonts;
        }

        private string GetContentType(string partName)
        {
            if (_overrideContentTypes.TryGetValue(partName, out string contentType)) return contentType;
            int dot = partName.LastIndexOf('.');
            if (dot >= 0 && _defaultContentTypes.TryGetValue(partName.Substring(dot + 1), out contentType))
                return contentType;
            return string.Empty;
        }

        private XDocument ReadXml(string partName)
        {
            if (!_entries.TryGetValue(partName, out ZipArchiveEntry entry))
                throw new InvalidDataException("PowerPoint 文件缺少必要部件：" + partName);
            if (entry.Length < 0 || entry.Length > MaximumXmlPartLength)
                throw new InvalidDataException("PowerPoint XML 部件超过安全读取上限。");
            using (Stream stream = entry.Open())
            using (XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumXmlPartLength
            }))
                return XDocument.Load(reader, LoadOptions.None);
        }

        private static byte[] ReadEntryBytes(ZipArchiveEntry entry, long maximumLength)
        {
            using (Stream input = entry.Open())
            using (var output = new MemoryStream((int)Math.Min(entry.Length, maximumLength)))
            {
                byte[] buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > maximumLength)
                        throw new InvalidDataException("PowerPoint 图片解压后超过大小限制。");
                    output.Write(buffer, 0, read);
                }
                return output.ToArray();
            }
        }

        private bool TryGetBounds(XElement transform, out double left, out double top,
            out double width, out double height)
        {
            XElement offset = transform?.Element(A + "off");
            XElement extent = transform?.Element(A + "ext");
            long x = ParseLong((string)offset?.Attribute("x"));
            long y = ParseLong((string)offset?.Attribute("y"));
            long cx = ParseLong((string)extent?.Attribute("cx"));
            long cy = ParseLong((string)extent?.Attribute("cy"));
            left = x * _scale;
            top = y * _scale;
            width = Math.Max(1, cx * _scale);
            height = Math.Max(1, cy * _scale);
            return extent != null && cx >= 0 && cy >= 0 && (cx > 0 || cy > 0) && IsFinite(left) && IsFinite(top) &&
                IsFinite(width) && IsFinite(height);
        }

        private double ScalePptValue(long emu) => emu * _scale;

        private static string RelationshipPartPath(string partName)
        {
            int separator = partName.LastIndexOf('/');
            string directory = separator < 0 ? string.Empty : partName.Substring(0, separator + 1);
            string fileName = separator < 0 ? partName : partName.Substring(separator + 1);
            return directory + "_rels/" + fileName + ".rels";
        }

        private static bool HasAnyText(XElement textBody) => textBody?.Descendants(A + "t").Any(text => text.Value.Length > 0) == true;

        private static bool HasArrowHead(XElement shapeProperties) =>
            HasArrowEnd(shapeProperties?.Element(A + "ln")?.Element(A + "headEnd")) ||
            HasArrowEnd(shapeProperties?.Element(A + "ln")?.Element(A + "tailEnd"));

        private static bool HasArrowEnd(XElement end)
        {
            string type = (string)end?.Attribute("type");
            return !string.IsNullOrWhiteSpace(type) && !string.Equals(type, "none", StringComparison.OrdinalIgnoreCase);
        }

        private static void ApplyLineStyles(BoardElement element, XElement shapeProperties)
        {
            XElement line = shapeProperties?.Element(A + "ln");
            string dash = (string)line?.Element(A + "prstDash")?.Attribute("val");
            if (!string.IsNullOrWhiteSpace(dash))
            {
                string normalized = dash.ToLowerInvariant();
                switch (normalized)
                {
                    case "solid":
                        element.LineDashStyle = BoardLineDashStyle.Solid;
                        break;
                    case "dot":
                    case "sysdot":
                        element.LineDashStyle = BoardLineDashStyle.Dotted;
                        break;
                    case "dashdot":
                    case "sysdashdot":
                        element.LineDashStyle = BoardLineDashStyle.DashDot;
                        break;
                    case "dashdotdot":
                    case "sysdashdotdot":
                        element.LineDashStyle = BoardLineDashStyle.DashDotDot;
                        break;
                    case "lgdash":
                        element.LineDashStyle = BoardLineDashStyle.LongDash;
                        break;
                    case "lgdashdot":
                        element.LineDashStyle = BoardLineDashStyle.LongDashDot;
                        break;
                    case "lgdashdotdot":
                        element.LineDashStyle = BoardLineDashStyle.LongDashDotDot;
                        break;
                    default:
                        element.LineDashStyle = BoardLineDashStyle.Dashed;
                        break;
                }
            }

            element.LineStartHead = ReadLineHead(line?.Element(A + "headEnd"));
            element.LineEndHead = ReadLineHead(line?.Element(A + "tailEnd"));
        }

        private static BoardLineHeadStyle ReadLineHead(XElement end)
        {
            string type = (string)end?.Attribute("type");
            if (string.IsNullOrWhiteSpace(type) || string.Equals(type, "none", StringComparison.OrdinalIgnoreCase))
                return BoardLineHeadStyle.None;
            if (string.Equals(type, "arrow", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "open", StringComparison.OrdinalIgnoreCase))
                return BoardLineHeadStyle.Open;
            if (string.Equals(type, "diamond", StringComparison.OrdinalIgnoreCase))
                return BoardLineHeadStyle.Diamond;
            if (string.Equals(type, "oval", StringComparison.OrdinalIgnoreCase))
                return BoardLineHeadStyle.Oval;
            if (string.Equals(type, "stealth", StringComparison.OrdinalIgnoreCase))
                return BoardLineHeadStyle.Stealth;
            return BoardLineHeadStyle.Triangle;
        }

        private static void ApplyLineDirection(BoardElement element, XElement shapeProperties,
            XElement transform, bool reverse)
        {
            XElement extent = transform?.Element(A + "ext");
            bool horizontal = ParseLong((string)extent?.Attribute("cy")) == 0;
            bool vertical = ParseLong((string)extent?.Attribute("cx")) == 0;
            if (horizontal)
            {
                element.LineStartY = 0.5;
                element.LineEndY = 0.5;
            }
            if (vertical)
            {
                element.LineStartX = 0.5;
                element.LineEndX = 0.5;
            }

            XElement line = shapeProperties?.Element(A + "ln");
            bool hasHead = HasArrowEnd(line?.Element(A + "headEnd"));
            bool hasTail = HasArrowEnd(line?.Element(A + "tailEnd"));
            if (reverse || (hasHead && !hasTail))
            {
                SwapLineEndpoints(element);
                BoardLineHeadStyle startHead = element.LineStartHead;
                element.LineStartHead = element.LineEndHead;
                element.LineEndHead = startHead;
            }

            if (ReadBoolean((string)transform?.Attribute("flipH")))
            {
                element.LineStartX = 1 - element.LineStartX;
                element.LineEndX = 1 - element.LineEndX;
            }
            if (ReadBoolean((string)transform?.Attribute("flipV")))
            {
                element.LineStartY = 1 - element.LineStartY;
                element.LineEndY = 1 - element.LineEndY;
            }
        }

        private static void SwapLineEndpoints(BoardElement element)
        {
            double startX = element.LineStartX;
            double startY = element.LineStartY;
            element.LineStartX = element.LineEndX;
            element.LineStartY = element.LineEndY;
            element.LineEndX = startX;
            element.LineEndY = startY;
        }

        private static double ReadRotation(XElement transform)
        {
            return ParseDouble((string)transform?.Attribute("rot"), 0) / 60000.0;
        }

        private double ReadLineWidth(XElement line)
        {
            long width = ParseLong((string)line?.Attribute("w"));
            return width <= 0 ? 1 : Math.Max(0.5, Math.Min(100, width * _scale));
        }

        private static BoardTextAlignment ReadParagraphAlignment(string value)
        {
            switch (value)
            {
                case "ctr": return BoardTextAlignment.Center;
                case "r": return BoardTextAlignment.Right;
                case "just":
                case "dist": return BoardTextAlignment.Justify;
                default: return BoardTextAlignment.Left;
            }
        }

        private static double ReadLineSpacing(XElement paragraphProperties)
        {
            XElement percent = paragraphProperties?.Element(A + "lnSpc")?.Element(A + "spcPct");
            double value = ParseDouble((string)percent?.Attribute("val"), 100000) / 100000.0;
            return Math.Max(0.5, Math.Min(4, value));
        }

        private static BoardTextMarker ReadParagraphMarker(XElement bullet)
        {
            if (bullet == null) return BoardTextMarker.None;
            if (bullet.Name == A + "buChar")
            {
                string character = (string)bullet.Attribute("char");
                return character == "■" ? BoardTextMarker.Square
                    : character == "▲" ? BoardTextMarker.Triangle
                    : character == "★" ? BoardTextMarker.Star : BoardTextMarker.Disc;
            }

            switch ((string)bullet.Attribute("type"))
            {
                case "alphaLcPeriod": return BoardTextMarker.LowerLatin;
                case "alphaUcPeriod": return BoardTextMarker.UpperLatin;
                case "arabicParenR": return BoardTextMarker.Parenthesis;
                case "arabicPeriod": return BoardTextMarker.Decimal;
                default: return BoardTextMarker.Decimal;
            }
        }

        private static BoardTextScript ReadScript(XElement properties)
        {
            int baseline = (int)ParseLong((string)properties?.Attribute("baseline"));
            return baseline > 0 ? BoardTextScript.Superscript
                : baseline < 0 ? BoardTextScript.Subscript : BoardTextScript.Normal;
        }

        private static bool ReadBoolean(string value) => value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

        private static long ParsePositiveLong(string value)
        {
            long parsed = ParseLong(value);
            return parsed > 0 ? parsed : 0;
        }

        private static long ParseLong(string value)
        {
            return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) ? parsed : 0;
        }

        private static double ParseDouble(string value, double fallback)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                IsFinite(parsed) ? parsed : fallback;
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static double Clamp(double value, double minimum, double maximum)
        {
            if (!IsFinite(value)) return minimum;
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }
}

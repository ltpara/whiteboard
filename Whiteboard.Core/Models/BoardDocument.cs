using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class BoardDocument : IDisposable
    {
        public const int CurrentSchemaVersion = 26;
        private const long MaximumTotalAssetLength = DocumentCapacity.MaximumAssetBytes;

        // Validate upgrades the in-memory model. Keep the file version out of the serialized data.
        public int SourceSchemaVersion { get; internal set; } = CurrentSchemaVersion;

        [DataMember(Order = 0)]
        public int SchemaVersion { get; set; }

        [DataMember(Order = 1)]
        public string Id { get; set; }

        [DataMember(Order = 2)]
        public string Title { get; set; }

        [DataMember(Order = 3)]
        public double CanvasWidth { get; set; }

        [DataMember(Order = 4)]
        public double CanvasHeight { get; set; }

        [DataMember(Order = 5)]
        public List<BoardPage> Pages { get; set; }

        [DataMember(Order = 6)]
        public List<BoardAsset> Assets { get; set; }

        public MediaLibrary Media { get; set; } = new MediaLibrary();

        public void Dispose() => Media.Dispose();

        public static BoardDocument CreateNew(string title = "未命名课件")
        {
            var document = new BoardDocument
            {
                SchemaVersion = CurrentSchemaVersion,
                Id = Guid.NewGuid().ToString("N"),
                Title = title,
                CanvasWidth = 960,
                CanvasHeight = 540,
                Pages = new List<BoardPage> { BoardPage.Create("页面 1") },
                Assets = new List<BoardAsset>()
            };

            return document;
        }

        public void Validate()
        {
            int sourceSchemaVersion = SchemaVersion;
            if (sourceSchemaVersion >= 1 && sourceSchemaVersion < CurrentSchemaVersion)
            {
                if (sourceSchemaVersion < 7)
                    MigrateLegacyStrokePressure();
                if (sourceSchemaVersion < 8)
                    MigrateLegacyLineDirection();
                if (sourceSchemaVersion < 10)
                    MigrateLegacyLineStyles();
                if (sourceSchemaVersion < 11)
                    MigrateLegacyElementOpacity();
                if (sourceSchemaVersion < 20)
                    MigrateLegacyFunctionGraphParameters();
                if (sourceSchemaVersion < 26)
                    MigrateLegacySolidGeometry();
                SchemaVersion = CurrentSchemaVersion;
            }
            if (SchemaVersion != CurrentSchemaVersion)
                throw new InvalidOperationException("课件版本不受支持。");
            if (string.IsNullOrWhiteSpace(Id))
                throw new InvalidOperationException("课件标识无效。");
            if (string.IsNullOrWhiteSpace(Title))
                Title = "未命名课件";
            if (!IsFinite(CanvasWidth) || !IsFinite(CanvasHeight) || CanvasWidth <= 0 || CanvasHeight <= 0)
                throw new InvalidOperationException("页面尺寸无效。");
            if (Pages == null || Pages.Count == 0 || Pages.Count > DocumentCapacity.MaximumPages)
                throw new InvalidOperationException("课件必须包含 1 到 500 个页面。");
            if (Assets == null)
                Assets = new List<BoardAsset>();
            if (Assets.Count > DocumentCapacity.MaximumAssets)
                throw new InvalidOperationException("课件资源数量超出限制。");

            var pageIds = new HashSet<string>(StringComparer.Ordinal);
            var elementIds = new HashSet<string>(StringComparer.Ordinal);
            var assetIds = new HashSet<string>(StringComparer.Ordinal);
            long totalAssetLength = 0;
            foreach (var asset in Assets)
            {
                if (asset == null || string.IsNullOrWhiteSpace(asset.Id) ||
                    string.IsNullOrWhiteSpace(asset.FileName) || asset.FileName.Length > 255 ||
                    asset.Data == null || asset.Data.Length == 0 ||
                    asset.Data.Length > BoardAsset.MaximumContentLength)
                    throw new InvalidOperationException("课件资源数据无效。");
                if (!assetIds.Add(asset.Id))
                    throw new InvalidOperationException("课件包含重复的资源标识。");
                totalAssetLength += asset.Data.Length;
                if (totalAssetLength > MaximumTotalAssetLength)
                    throw new InvalidOperationException("课件资源总大小超出限制。");
                if (asset.ContentType != "image/png" && asset.ContentType != "image/jpeg" &&
                    asset.ContentType != "image/bmp" && asset.ContentType != "image/gif")
                    throw new InvalidOperationException("课件包含不支持的资源格式。");
            }

            foreach (var page in Pages)
            {
                if (page == null || string.IsNullOrWhiteSpace(page.Id))
                    throw new InvalidOperationException("页面数据无效。");
                if (!pageIds.Add(page.Id))
                    throw new InvalidOperationException("课件包含重复的页面标识。");
                if (page.Elements == null || page.Elements.Count > DocumentCapacity.MaximumElementsPerPage)
                    throw new InvalidOperationException("页面对象数量无效。");
                if (page.Strokes == null)
                    page.Strokes = new List<BoardStroke>();
                if (page.Strokes.Count > DocumentCapacity.MaximumStrokesPerPage)
                    throw new InvalidOperationException("页面笔迹数量超出限制。");
                if (!Enum.IsDefined(typeof(BoardTransition), page.Transition))
                    throw new InvalidOperationException("页面过渡效果无效。");
                if (page.Animations == null) page.Animations = new List<BoardAnimation>();
                if (page.Animations.Count > DocumentCapacity.MaximumAnimationsPerPage)
                    throw new InvalidOperationException("页面动画数量超出限制。");
                foreach (var animation in page.Animations)
                {
                    if (animation == null) throw new InvalidOperationException("页面包含空动画。");
                    animation.Validate();
                }
                BoardExercise.ValidatePage(page.Exercises);
                page.PoemPractice?.Validate();
                page.EnglishPractice?.Validate();
                if (page.MatchActivity != null)
                    ValidateMatchActivity(page.MatchActivity);
                if (page.ChoiceActivity != null)
                    ValidateChoiceActivity(page.ChoiceActivity);
                if (!string.IsNullOrWhiteSpace(page.BackgroundAssetId) && !assetIds.Contains(page.BackgroundAssetId))
                    throw new InvalidOperationException("页面背景引用的图片资源不存在。");

                foreach (var element in page.Elements)
                {
                    if (element == null || string.IsNullOrWhiteSpace(element.Id))
                        throw new InvalidOperationException("页面对象数据无效。");
                    if (!elementIds.Add(element.Id))
                        throw new InvalidOperationException("课件包含重复的对象标识。");
                    if (!Enum.IsDefined(typeof(BoardElementType), element.Type))
                        throw new InvalidOperationException("页面包含不支持的对象类型。");
                    if (!IsFinite(element.Left) || !IsFinite(element.Top) ||
                        !IsFinite(element.Width) || !IsFinite(element.Height) ||
                        !IsFinite(element.Rotation) || !IsFinite(element.FontSize) ||
                        !IsFinite(element.Opacity) || element.Opacity < 0 || element.Opacity > 1 ||
                        !IsFinite(element.StrokeThickness) || element.StrokeThickness < 0 || element.StrokeThickness > 100 ||
                        element.Width < 0 || element.Height < 0 || element.FontSize < 0)
                        throw new InvalidOperationException("页面对象的位置或尺寸无效。");
                    if (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow)
                    {
                        if (element.StrokeThickness == 0) element.StrokeThickness = 3;
                        if (!IsFinite(element.LineStartX) || !IsFinite(element.LineStartY) ||
                            !IsFinite(element.LineEndX) || !IsFinite(element.LineEndY) ||
                            element.LineStartX < 0 || element.LineStartX > 1 || element.LineStartY < 0 || element.LineStartY > 1 ||
                            element.LineEndX < 0 || element.LineEndX > 1 || element.LineEndY < 0 || element.LineEndY > 1 ||
                            (element.LineStartX == element.LineEndX && element.LineStartY == element.LineEndY))
                            throw new InvalidOperationException("页面线条端点无效。");
                        if (!Enum.IsDefined(typeof(BoardLineDashStyle), element.LineDashStyle) ||
                            !Enum.IsDefined(typeof(BoardLineHeadStyle), element.LineStartHead) ||
                            !Enum.IsDefined(typeof(BoardLineHeadStyle), element.LineEndHead))
                            throw new InvalidOperationException("页面线条样式无效。");
                    }
                    if (element.GroupId != null &&
                        (string.IsNullOrWhiteSpace(element.GroupId) || element.GroupId.Length > 128))
                        throw new InvalidOperationException("页面对象的组合标识无效。");
                    if (element.FontFamily != null && !BoardElement.IsValidFontFamily(element.FontFamily))
                        throw new InvalidOperationException("文字字体名称无效。");
                    if (element.RichText != null)
                    {
                        if (element.Type != BoardElementType.Text)
                            throw new InvalidOperationException("富文本只能用于文字对象。");
                        element.RichText.Validate();
                        if (element.Content != element.RichText.PlainText)
                            throw new InvalidOperationException("文字内容与字符格式不一致。");
                    }
                    if ((element.Type == BoardElementType.FunctionGraph) != (element.FunctionGraph != null))
                        throw new InvalidOperationException("函数图像与配置数据不匹配。");
                    if (element.Type == BoardElementType.FunctionGraph && (element.Width < 180 || element.Height < 120))
                        throw new InvalidOperationException("函数图像尺寸不能小于 180 × 120。");
                    element.FunctionGraph?.Validate();
                    if ((element.Type == BoardElementType.DynamicGeometry) != (element.DynamicGeometry != null))
                        throw new InvalidOperationException("动态几何对象与配置数据不匹配。");
                    if (element.Type == BoardElementType.DynamicGeometry &&
                        (element.Width != 420 || element.Height != BoardDynamicGeometry.DefaultElementHeight))
                        throw new InvalidOperationException("动态几何对象尺寸无效。");
                    element.DynamicGeometry?.Validate();
                    if ((element.Type == BoardElementType.SolidGeometry) != (element.SolidGeometry != null))
                        throw new InvalidOperationException("立体几何对象与配置数据不匹配。");
                    if (element.Type == BoardElementType.SolidGeometry &&
                        (element.Width < BoardSolidGeometry.MinimumWidth || element.Height < BoardSolidGeometry.MinimumHeight))
                        throw new InvalidOperationException("立体几何对象尺寸不能小于 280 × 240。");
                    element.SolidGeometry?.Validate();
                    if ((element.Type == BoardElementType.Chart) != (element.Chart != null))
                        throw new InvalidOperationException("统计图表与配置数据不匹配。");
                    if (element.Type == BoardElementType.Chart && (element.Width < 320 || element.Height < 220))
                        throw new InvalidOperationException("统计图表尺寸不能小于 320 × 220。");
                    element.Chart?.Validate();
                    if (element.Type == BoardElementType.Formula)
                    {
                        if (string.IsNullOrWhiteSpace(element.Content))
                            throw new InvalidOperationException("公式内容不能为空。");
                        if (!IsValidColor(element.TextColor) || element.FontSize < 1 || element.FontSize > 1000)
                            throw new InvalidOperationException("公式颜色或字号无效。");
                        if (element.RichText != null || element.TextEffects != null || element.MindMap != null || element.Table != null)
                            throw new InvalidOperationException("公式对象包含不适用的文字或结构数据。");
                        try { BoardFormula.Parse(element.Content); }
                        catch (FormatException exception) { throw new InvalidOperationException("公式内容无效：" + exception.Message, exception); }
                    }
                    if (!Enum.IsDefined(typeof(BoardTextVerticalAlignment), element.TextVerticalAlignment))
                        throw new InvalidOperationException("文字垂直对齐方式无效。");
                    if (!Enum.IsDefined(typeof(BoardTextDirection), element.TextDirection))
                        throw new InvalidOperationException("文字方向无效。");
                    if ((element.Type == BoardElementType.Vector) != (element.Vector != null))
                        throw new InvalidOperationException("图形与顶点数据不匹配。");
                    if (element.Vector != null && !IsValidColor(element.FillColor)) throw new InvalidOperationException("图形颜色无效。");
                    element.Vector?.Validate();
                    if ((element.Type == BoardElementType.MindMap) != (element.MindMap != null))
                        throw new InvalidOperationException("导图与节点数据不匹配。");
                    element.MindMap?.Validate();
                    if (element.MindMap != null && element.ImageAssetIds.Any(id => !assetIds.Contains(id)))
                        throw new InvalidOperationException("导图节点引用的图片不存在。");
                    if (element.Appearance != null)
                    {
                        if (!element.IsClosedShape) throw new InvalidOperationException("外观设置只适用于封闭形状。");
                        element.Appearance.Validate();
                    }
                    if (!Enum.IsDefined(typeof(RotationAnchor), element.Pivot)) throw new InvalidOperationException("对象的旋转中心无效。");
                    if (element.ObjectMask && !element.SupportsObjectMask) throw new InvalidOperationException("此对象不支持图片或形状蒙层。");
                    if (element.Picture != null)
                    {
                        if (element.Type != BoardElementType.Image) throw new InvalidOperationException("图片设置仅适用于图片对象。");
                        element.Picture.Validate();
                    }
                    element.TextEffects?.Validate();
                    element.Interaction?.Validate();
                    if (element.IsMedia)
                    {
                        if (string.IsNullOrWhiteSpace(element.AssetId)) throw new InvalidOperationException("缺少媒体资源标识。");
                        if (element.MediaSettings == null) element.MediaSettings = new MediaSettings();
                        element.MediaSettings.Validate();
                        if (element.Type == BoardElementType.Video && element.MediaSettings.CoverAssetId != null &&
                            !assetIds.Contains(element.MediaSettings.CoverAssetId))
                            throw new InvalidOperationException("视频封面引用的课件资源不存在。");
                    }
                    if (element.Type == BoardElementType.Image &&
                        (string.IsNullOrWhiteSpace(element.AssetId) || !assetIds.Contains(element.AssetId)))
                        throw new InvalidOperationException("图片对象引用的课件资源不存在。");
                    if (element.Table != null)
                    {
                        if (element.Type != BoardElementType.Table) throw new InvalidOperationException("单元格数据仅适用于表格。");
                        element.Table.Validate();
                    }
                    else if (element.Type == BoardElementType.Table) ValidateTableContent(element.Content);
                }

                int totalStrokePoints = 0;
                foreach (var stroke in page.Strokes)
                {
                    if (stroke == null || string.IsNullOrWhiteSpace(stroke.Id) ||
                        !elementIds.Add(stroke.Id) || !IsValidColor(stroke.Color) ||
                        !IsFinite(stroke.Thickness) || stroke.Thickness < 0.5 || stroke.Thickness > 100 ||
                        stroke.Points == null || stroke.Points.Count == 0 || stroke.Points.Count > DocumentCapacity.MaximumPointsPerStroke)
                        throw new InvalidOperationException("页面笔迹数据无效。");

                    totalStrokePoints += stroke.Points.Count;
                    if (totalStrokePoints > DocumentCapacity.MaximumPointsPerPage)
                        throw new InvalidOperationException("页面笔迹点数量超出限制。");

                    foreach (var point in stroke.Points)
                    {
                        // Resizing the page crops its display, just as it does for objects.
                        // Keep off-canvas ink so enlarging the page or undoing restores it.
                        if (point == null || !IsFinite(point.X) || !IsFinite(point.Y) ||
                            !IsFinite(point.Pressure) || point.Pressure < 0 || point.Pressure > 1 ||
                            point.X < 0 || point.Y < 0)
                            throw new InvalidOperationException("页面笔迹坐标无效。");
                    }
                }
            }
        }

        private void MigrateLegacyStrokePressure()
        {
            foreach (BoardPage page in Pages ?? new List<BoardPage>())
            {
                foreach (BoardStroke stroke in page?.Strokes ?? new List<BoardStroke>())
                {
                    foreach (BoardStrokePoint point in stroke?.Points ?? new List<BoardStrokePoint>())
                    {
                        if (point != null) point.Pressure = 1;
                    }
                }
            }
        }

        private void MigrateLegacyLineDirection()
        {
            foreach (BoardPage page in Pages ?? new List<BoardPage>())
            {
                foreach (BoardElement element in page?.Elements ?? new List<BoardElement>())
                {
                    if (element == null ||
                        (element.Type != BoardElementType.Line && element.Type != BoardElementType.Arrow)) continue;
                    element.LineStartX = 0;
                    element.LineStartY = 1;
                    element.LineEndX = 1;
                    element.LineEndY = 0;
                }
            }
        }

        private void MigrateLegacyLineStyles()
        {
            foreach (BoardPage page in Pages ?? new List<BoardPage>())
            {
                foreach (BoardElement element in page?.Elements ?? new List<BoardElement>())
                {
                    if (element == null) continue;
                    element.LineDashStyle = BoardLineDashStyle.Solid;
                    element.LineStartHead = BoardLineHeadStyle.None;
                    element.LineEndHead = element.Type == BoardElementType.Arrow
                        ? BoardLineHeadStyle.Triangle : BoardLineHeadStyle.None;
                }
            }
        }

        private void MigrateLegacyElementOpacity()
        {
            foreach (BoardElement element in (Pages ?? Enumerable.Empty<BoardPage>()).SelectMany(page => page?.Elements ?? new List<BoardElement>()))
                if (element != null) element.Opacity = 1;
        }

        private void MigrateLegacyFunctionGraphParameters()
        {
            foreach (BoardElement element in (Pages ?? Enumerable.Empty<BoardPage>()).SelectMany(page => page?.Elements ?? new List<BoardElement>()))
            {
                if (element?.Type != BoardElementType.FunctionGraph || element.FunctionGraph == null) continue;
                element.FunctionGraph.CoefficientA = 1;
                element.FunctionGraph.CoefficientB = 0;
                element.FunctionGraph.CoefficientC = 0;
            }
        }

        private void MigrateLegacySolidGeometry()
        {
            foreach (BoardElement element in (Pages ?? Enumerable.Empty<BoardPage>()).SelectMany(page => page?.Elements ?? new List<BoardElement>()))
            {
                if (element?.Type != BoardElementType.SolidGeometry || element.SolidGeometry == null) continue;
                element.SolidGeometry.ApplyLegacySchemaDefaults();
            }
        }

        private static void ValidateMatchActivity(BoardMatchActivity activity)
        {
            if (activity.Theme < 0 || activity.Theme > 3)
                throw new InvalidOperationException("配对活动主题设置无效。");
            if (activity.Pairs == null || activity.Pairs.Count < 2 || activity.Pairs.Count > 12)
                throw new InvalidOperationException("配对活动必须包含 2 到 12 组题目。");

            var pairIds = new HashSet<string>(StringComparer.Ordinal);
            int totalTextLength = 0;
            foreach (BoardMatchPair pair in activity.Pairs)
            {
                if (pair == null || string.IsNullOrWhiteSpace(pair.Id) || pair.Id.Length > 64 ||
                    !pairIds.Add(pair.Id) || string.IsNullOrWhiteSpace(pair.Prompt) ||
                    string.IsNullOrWhiteSpace(pair.Answer) || pair.Prompt.Length > 200 || pair.Answer.Length > 200)
                    throw new InvalidOperationException("配对活动题目数据无效。");

                totalTextLength += pair.Prompt.Length + pair.Answer.Length;
                if (totalTextLength > 4800)
                    throw new InvalidOperationException("配对活动文字总长度超出限制。");
            }
        }

        private static void ValidateChoiceActivity(BoardChoiceActivity activity)
        {
            if (activity.Theme < 0 || activity.Theme > 3)
                throw new InvalidOperationException("选择题活动主题设置无效。");
            if (activity.Questions == null || activity.Questions.Count < 1 || activity.Questions.Count > 50)
                throw new InvalidOperationException("选择题活动必须包含 1 到 50 道题目。");

            var questionIds = new HashSet<string>(StringComparer.Ordinal);
            int totalTextLength = 0;
            foreach (BoardChoiceQuestion question in activity.Questions)
            {
                if (question == null || string.IsNullOrWhiteSpace(question.Id) || question.Id.Length > 64 ||
                    !questionIds.Add(question.Id) || string.IsNullOrWhiteSpace(question.Prompt) ||
                    question.Prompt.Length > 2000 || question.Options == null ||
                    question.Options.Count < 2 || question.Options.Count > 4)
                    throw new InvalidOperationException("选择题题目数据无效。");

                var localOptionIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (BoardChoiceOption option in question.Options)
                {
                    if (option == null || string.IsNullOrWhiteSpace(option.Id) || option.Id.Length > 64 ||
                        !localOptionIds.Add(option.Id) || string.IsNullOrWhiteSpace(option.Text) || option.Text.Length > 200)
                        throw new InvalidOperationException("选择题选项数据无效。");
                    totalTextLength += option.Text.Length;
                }

                if (!localOptionIds.Contains(question.CorrectOptionId))
                    throw new InvalidOperationException("选择题正确答案必须对应其中一个选项。");
                totalTextLength += question.Prompt.Length;
                if (totalTextLength > 20000)
                    throw new InvalidOperationException("选择题活动文字总长度超出限制。");
            }
        }

        internal static bool IsValidColor(string value)
        {
            if (string.IsNullOrEmpty(value) || (value.Length != 7 && value.Length != 9) || value[0] != '#')
                return false;
            for (int i = 1; i < value.Length; i++)
            {
                char character = value[i];
                if (!((character >= '0' && character <= '9') ||
                      (character >= 'A' && character <= 'F') ||
                      (character >= 'a' && character <= 'f')))
                    return false;
            }
            return true;
        }

        private static void ValidateTableContent(string content)
        {
            if (content == null || content.Length > 100000)
                throw new InvalidOperationException("表格内容无效或超出限制。");

            string[] rows = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (rows.Length < 1 || rows.Length > 50)
                throw new InvalidOperationException("表格最多支持 50 行。");

            foreach (string row in rows)
            {
                if (row.Split('|').Length > 50)
                    throw new InvalidOperationException("表格最多支持 50 列。");
            }
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    [DataContract]
    public sealed class BoardPage
    {
        [DataMember(Order = 0)]
        public string Id { get; set; }

        [DataMember(Order = 1)]
        public string Title { get; set; }

        [DataMember(Order = 2)]
        public string BackgroundColor { get; set; }

        [DataMember(Order = 3)]
        public List<BoardElement> Elements { get; set; }

        [DataMember(Order = 4)]
        public List<BoardStroke> Strokes { get; set; }

        [DataMember(Order = 5, EmitDefaultValue = false)]
        public BoardMatchActivity MatchActivity { get; set; }

        [DataMember(Order = 6, EmitDefaultValue = false)]
        public string BackgroundAssetId { get; set; }

        [DataMember(Order = 7, EmitDefaultValue = false)]
        public BoardChoiceActivity ChoiceActivity { get; set; }

        [DataMember(Order = 8, EmitDefaultValue = false)]
        public BoardTransition Transition { get; set; }

        [DataMember(Order = 9)]
        public List<BoardAnimation> Animations { get; set; } = new List<BoardAnimation>();

        [DataMember(Order = 10, EmitDefaultValue = false)]
        public List<BoardExercise> Exercises { get; set; }

        [DataMember(Order = 11, EmitDefaultValue = false)]
        public BoardPoemPractice PoemPractice { get; set; }

        [DataMember(Order = 12, EmitDefaultValue = false)]
        public BoardEnglishPractice EnglishPractice { get; set; }

        public static BoardPage Create(string title)
        {
            return new BoardPage
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = title,
                BackgroundColor = "#FFFFFFFF",
                Elements = new List<BoardElement>(),
                Strokes = new List<BoardStroke>()
            };
        }

        public bool MoveElementToIndex(string elementId, int targetIndex)
        {
            if (Elements == null || string.IsNullOrWhiteSpace(elementId)) return false;
            int currentIndex = Elements.FindIndex(item => item.Id == elementId);
            if (currentIndex < 0) return false;

            int destination = Math.Max(0, Math.Min(targetIndex, Elements.Count - 1));
            if (currentIndex == destination) return false;

            BoardElement element = Elements[currentIndex];
            Elements.RemoveAt(currentIndex);
            Elements.Insert(destination, element);
            return true;
        }
    }

    [DataContract]
    public sealed class BoardMatchActivity
    {
        [DataMember(Order = 0)]
        public List<BoardMatchPair> Pairs { get; set; }

        [DataMember(Order = 1)]
        public int Theme { get; set; }

        [DataMember(Order = 2)]
        public bool ShowTime { get; set; } = true;

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Theme = 0;
            ShowTime = true;
        }

        public BoardMatchActivity Clone()
        {
            return new BoardMatchActivity
            {
                Pairs = Pairs == null ? null : Pairs.Select(pair => pair == null ? null : pair.Clone()).ToList(),
                Theme = Theme,
                ShowTime = ShowTime
            };
        }
    }

    [DataContract]
    public sealed class BoardMatchPair
    {
        [DataMember(Order = 0)]
        public string Id { get; set; }

        [DataMember(Order = 1)]
        public string Prompt { get; set; }

        [DataMember(Order = 2)]
        public string Answer { get; set; }

        public BoardMatchPair Clone()
        {
            return new BoardMatchPair { Id = Id, Prompt = Prompt, Answer = Answer };
        }
    }

    [DataContract]
    public sealed class BoardChoiceActivity
    {
        [DataMember(Order = 0)]
        public List<BoardChoiceQuestion> Questions { get; set; }

        [DataMember(Order = 1)]
        public int Theme { get; set; }

        [DataMember(Order = 2)]
        public bool ShowTime { get; set; } = true;

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Theme = 0;
            ShowTime = true;
        }

        public BoardChoiceActivity Clone()
        {
            return new BoardChoiceActivity
            {
                Questions = Questions == null ? null : Questions.Select(question =>
                    question == null ? null : question.Clone()).ToList(),
                Theme = Theme,
                ShowTime = ShowTime
            };
        }
    }

    [DataContract]
    public sealed class BoardChoiceQuestion
    {
        [DataMember(Order = 0)] public string Id { get; set; }
        [DataMember(Order = 1)] public string Prompt { get; set; }
        [DataMember(Order = 2)] public List<BoardChoiceOption> Options { get; set; }
        [DataMember(Order = 3)] public string CorrectOptionId { get; set; }

        public BoardChoiceQuestion Clone()
        {
            return new BoardChoiceQuestion
            {
                Id = Id,
                Prompt = Prompt,
                CorrectOptionId = CorrectOptionId,
                Options = Options == null ? null : Options.Select(option =>
                    option == null ? null : option.Clone()).ToList()
            };
        }
    }

    [DataContract]
    public sealed class BoardChoiceOption
    {
        [DataMember(Order = 0)] public string Id { get; set; }
        [DataMember(Order = 1)] public string Text { get; set; }

        public BoardChoiceOption Clone() => new BoardChoiceOption { Id = Id, Text = Text };
    }

    [DataContract]
    public sealed class BoardStroke
    {
        [DataMember(Order = 0)]
        public string Id { get; set; }

        [DataMember(Order = 1)]
        public string Color { get; set; }

        [DataMember(Order = 2)]
        public double Thickness { get; set; }

        [DataMember(Order = 3)]
        public List<BoardStrokePoint> Points { get; set; }

        [DataMember(Order = 4, EmitDefaultValue = false)]
        public bool PressureSensitive { get; set; }

        public static BoardStroke Create(string color, double thickness)
        {
            return new BoardStroke
            {
                Id = Guid.NewGuid().ToString("N"),
                Color = color,
                Thickness = thickness,
                Points = new List<BoardStrokePoint>()
            };
        }
    }

    [DataContract]
    public sealed class BoardStrokePoint
    {
        [DataMember(Order = 0)]
        public double X { get; set; }

        [DataMember(Order = 1)]
        public double Y { get; set; }

        [DataMember(Order = 2)]
        public double Pressure { get; set; } = 1;
    }

    [DataContract]
    public sealed class BoardElement
    {
        public const string DefaultFontFamily = "Microsoft YaHei UI";

        [DataMember(Order = 0)]
        public string Id { get; set; }

        [DataMember(Order = 1)]
        public BoardElementType Type { get; set; }

        [DataMember(Order = 2)]
        public double Left { get; set; }

        [DataMember(Order = 3)]
        public double Top { get; set; }

        [DataMember(Order = 4)]
        public double Width { get; set; }

        [DataMember(Order = 5)]
        public double Height { get; set; }

        [DataMember(Order = 6)]
        public double Rotation { get; set; }

        [DataMember(Order = 7)]
        public string Content { get; set; }

        [DataMember(Order = 8)]
        public string FillColor { get; set; }

        [DataMember(Order = 9)]
        public string TextColor { get; set; }

        [DataMember(Order = 10)]
        public double FontSize { get; set; }

        [DataMember(Order = 11)]
        public string AssetId { get; set; }

        [DataMember(Order = 12)]
        public bool IsLocked { get; set; }

        [DataMember(Order = 13)]
        public string GroupId { get; set; }

        [DataMember(Order = 14, EmitDefaultValue = false)]
        public double StrokeThickness { get; set; }

        [DataMember(Order = 15, EmitDefaultValue = false)]
        public string FontFamily { get; set; }

        [DataMember(Order = 16, EmitDefaultValue = false)]
        public bool IsBold { get; set; }

        [DataMember(Order = 17, EmitDefaultValue = false)]
        public bool IsItalic { get; set; }

        [DataMember(Order = 18, EmitDefaultValue = false)]
        public BoardRichText RichText { get; set; }

        [DataMember(Order = 19, EmitDefaultValue = false)]
        public BoardTextVerticalAlignment TextVerticalAlignment { get; set; }

        [DataMember(Order = 20, EmitDefaultValue = false)]
        public BoardTextDirection TextDirection { get; set; }

        [DataMember(Order = 21, EmitDefaultValue = false)]
        public BoardTextEffects TextEffects { get; set; }

        [DataMember(Order = 22, EmitDefaultValue = false)]
        public double LineStartX { get; set; } = 0;

        [DataMember(Order = 23, EmitDefaultValue = false)]
        public double LineStartY { get; set; }

        [DataMember(Order = 24, EmitDefaultValue = false)]
        public double LineEndX { get; set; }

        [DataMember(Order = 25, EmitDefaultValue = false)]
        public double LineEndY { get; set; } = 0;

        [DataMember(Order = 26, EmitDefaultValue = false)]
        public BoardLineDashStyle LineDashStyle { get; set; }

        [DataMember(Order = 27, EmitDefaultValue = false)]
        public BoardLineHeadStyle LineStartHead { get; set; }

        [DataMember(Order = 28, EmitDefaultValue = false)]
        public BoardLineHeadStyle LineEndHead { get; set; }

        [DataMember(Order = 29, EmitDefaultValue = false)]
        public double Opacity { get; set; } = 1;

        [DataMember(Order = 30, EmitDefaultValue = false)]
        public BoardInteraction Interaction { get; set; }

        [DataMember(Order = 31, EmitDefaultValue = false)]
        public bool InitiallyHidden { get; set; }

        [DataMember(Order = 32, EmitDefaultValue = false)]
        public MediaSettings MediaSettings { get; set; }

        [DataMember(Order = 33, EmitDefaultValue = false)]
        public PictureSettings Picture { get; set; }

        [DataMember(Order = 34, EmitDefaultValue = false)]
        public bool ObjectMask { get; set; }

        [DataMember(Order = 35, EmitDefaultValue = false)]
        public VectorShape Vector { get; set; }

        [DataMember(Order = 36, EmitDefaultValue = false)]
        public ShapeAppearance Appearance { get; set; }

        [DataMember(Order = 37, EmitDefaultValue = false)]
        public RotationAnchor Pivot { get; set; }

        [DataMember(Order = 38, EmitDefaultValue = false)]
        public BoardTable Table { get; set; }

        [DataMember(Order = 39, EmitDefaultValue = false)]
        public BoardMindMap MindMap { get; set; }

        [DataMember(Order = 40, EmitDefaultValue = false)]
        public BoardFunctionGraph FunctionGraph { get; set; }

        [DataMember(Order = 41, EmitDefaultValue = false)]
        public BoardDynamicGeometry DynamicGeometry { get; set; }

        [DataMember(Order = 42, EmitDefaultValue = false)]
        public BoardSolidGeometry SolidGeometry { get; set; }

        [DataMember(Order = 43, EmitDefaultValue = false)]
        public BoardChart Chart { get; set; }

        [DataMember(Order = 44, EmitDefaultValue = false)]
        public string FlashcardPayload { get; set; }

        public IEnumerable<string> ImageAssetIds
        {
            get
            {
                if (ImageAssetId != null) yield return ImageAssetId;
                if (MindMap?.Nodes != null)
                    foreach (var node in MindMap.Nodes)
                        if (node?.PictureId != null) yield return node.PictureId;
            }
        }

        public double PivotX => Pivot == RotationAnchor.Center ? .5 : AnchorIndex % 3 * .5;
        public double PivotY => Pivot == RotationAnchor.Center ? .5 : AnchorIndex / 3 * .5;
        private int AnchorIndex => (int)Pivot > 4 ? (int)Pivot : (int)Pivot - 1;

        public bool IsClosedShape => IsShape && Vector?.IsOpen != true;
        public bool IsShape => Type == BoardElementType.Rectangle || Type == BoardElementType.Ellipse || Type == BoardElementType.Vector;
        public bool SupportsObjectMask => Type == BoardElementType.Image || IsShape || Type == BoardElementType.Line || Type == BoardElementType.Arrow;
        public bool IsMasked => ObjectMask || (Type == BoardElementType.Text && TextEffects?.Masked == true);

        public bool IsExternalResource => Type == BoardElementType.Attachment || Type == BoardElementType.WebLink;
        public bool HasEmbeddedFile => IsMedia || Type == BoardElementType.Attachment;
        public bool IsMedia => Type == BoardElementType.Audio || Type == BoardElementType.Video;
        public string ImageAssetId => Type == BoardElementType.Image ? AssetId :
            Type == BoardElementType.Video ? MediaSettings?.CoverAssetId : null;

        public static bool IsValidFontFamily(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length <= 128 &&
                !name.Any(char.IsControl) && name.IndexOfAny(new[] { ':', '/', '\\', '#' }) < 0;
        }

        public static BoardElement CreateText(double left, double top)
        {
            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.Text,
                Left = left,
                Top = top,
                Width = 300,
                Height = 64,
                Content = "双击编辑文字",
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = 28,
                Opacity = 1
            };
        }

        public static BoardElement CreateFormula(string markup, double left, double top, double fontSize = 28)
        {
            BoardFormula.Parse(markup);
            if (double.IsNaN(fontSize) || double.IsInfinity(fontSize) || fontSize < 1 || fontSize > 1000)
                throw new ArgumentOutOfRangeException("fontSize");
            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.Formula,
                Left = left,
                Top = top,
                Width = 240,
                Height = 72,
                Content = markup,
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = fontSize,
                Opacity = 1
            };
        }

        public static BoardElement CreateFunctionGraph(double left, double top)
        {
            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.FunctionGraph,
                Left = left,
                Top = top,
                Width = 480,
                Height = 320,
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = 16,
                Opacity = 1,
                FunctionGraph = new BoardFunctionGraph()
            };
        }

        public static BoardElement CreateChart(double left, double top)
        {
            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.Chart,
                Left = left,
                Top = top,
                Width = 420,
                Height = 280,
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = 16,
                Opacity = 1,
                Chart = new BoardChart()
            };
        }

        public static BoardElement CreateDynamicGeometry(double left, double top)
        {
            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.DynamicGeometry,
                Left = left,
                Top = top,
                Width = BoardDynamicGeometry.DrawingWidth,
                Height = BoardDynamicGeometry.DefaultElementHeight,
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = 16,
                Opacity = 1,
                DynamicGeometry = new BoardDynamicGeometry()
            };
        }

        public static BoardElement CreateSolidGeometry(double left, double top)
        {
            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.SolidGeometry,
                Left = left,
                Top = top,
                Width = BoardSolidGeometry.DrawingWidth,
                Height = BoardSolidGeometry.DefaultElementHeight,
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = 16,
                Opacity = 1,
                SolidGeometry = new BoardSolidGeometry()
            };
        }

        public static BoardElement CreateVector(VectorShape shape, double left, double top)
        {
            shape.Validate();
            var element = CreateShape(BoardElementType.Rectangle, left, top);
            element.Type = BoardElementType.Vector;
            element.Vector = shape.Clone();
            if (shape.IsOpen) element.FillColor = "#FF284A79";
            if (shape.Kind == VectorKind.RegularPolygon || shape.Kind == VectorKind.Star || shape.Kind == VectorKind.RightAngle)
                element.Height = element.Width;
            return element;
        }

        public static BoardElement CreateShape(BoardElementType type, double left, double top)
        {
            if (type != BoardElementType.Rectangle && type != BoardElementType.Ellipse &&
                type != BoardElementType.Line && type != BoardElementType.Arrow)
                throw new ArgumentOutOfRangeException("type");

            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = type,
                Left = left,
                Top = top,
                Width = 180,
                Height = 120,
                FillColor = "#FFB7D9F5",
                TextColor = "#FF202733",
                FontSize = 22,
                StrokeThickness = 2,
                LineStartX = 0,
                LineStartY = 1,
                LineEndX = 1,
                LineEndY = 0,
                LineEndHead = type == BoardElementType.Arrow
                    ? BoardLineHeadStyle.Triangle : BoardLineHeadStyle.None,
                Opacity = 1
            };
        }

        public static BoardElement CreateImage(string assetId, double left, double top, double width, double height)
        {
            if (string.IsNullOrWhiteSpace(assetId))
                throw new ArgumentException("图片资源标识不能为空。", "assetId");

            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.Image,
                AssetId = assetId,
                Left = left,
                Top = top,
                Width = width,
                Height = height,
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = 0,
                Opacity = 1
            };
        }

        public static BoardElement CreateTable(double left, double top)
        {
            return new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = BoardElementType.Table,
                Left = left,
                Top = top,
                Width = 480,
                Height = 270,
                Content = "标题 1|标题 2|标题 3\n内容|内容|内容\n内容|内容|内容",
                FillColor = "#FFFFFFFF",
                TextColor = "#FF202733",
                FontSize = 14,
                Opacity = 1
            };
        }
    }

    public sealed class BoardAsset
    {
        public const int MaximumContentLength = 20 * 1024 * 1024;

        public string Id { get; set; }
        public string FileName { get; set; }
        public string ContentType { get; set; }
        public byte[] Data { get; set; }
    }

    public enum RotationAnchor { Center, TopLeft, Top, TopRight, Left, Right, BottomLeft, Bottom, BottomRight }

    [DataContract]
    public enum BoardElementType
    {
        [EnumMember]
        Text,
        [EnumMember]
        Rectangle,
        [EnumMember]
        Ellipse,
        [EnumMember]
        Image,
        [EnumMember]
        Table,
        [EnumMember]
        Line,
        [EnumMember]
        Arrow,
        [EnumMember]
        Audio,
        [EnumMember]
        Video,
        [EnumMember]
        Attachment,
        [EnumMember]
        WebLink,
        [EnumMember]
        Vector,
        [EnumMember]
        MindMap,
        [EnumMember]
        Formula,
        [EnumMember]
        FunctionGraph,
        [EnumMember]
        DynamicGeometry,
        [EnumMember]
        SolidGeometry,
        [EnumMember]
        Chart
    }

    [DataContract]
    public enum BoardLineDashStyle
    {
        [EnumMember] Solid,
        [EnumMember] Dashed,
        [EnumMember] Dotted,
        [EnumMember] DashDot,
        [EnumMember] LongDash,
        [EnumMember] LongDashDot,
        [EnumMember] LongDashDotDot,
        [EnumMember] DashDotDot
    }

    [DataContract]
    public enum BoardLineHeadStyle
    {
        [EnumMember] None,
        [EnumMember] Triangle,
        [EnumMember] Open,
        [EnumMember] Diamond,
        [EnumMember] Oval,
        [EnumMember] Stealth
    }
}

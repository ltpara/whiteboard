using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class BoardDocument
    {
        public const int CurrentSchemaVersion = 1;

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

        public static BoardDocument CreateNew(string title = "未命名课件")
        {
            var document = new BoardDocument
            {
                SchemaVersion = CurrentSchemaVersion,
                Id = Guid.NewGuid().ToString("N"),
                Title = title,
                CanvasWidth = 960,
                CanvasHeight = 540,
                Pages = new List<BoardPage> { BoardPage.Create("页面 1") }
            };

            return document;
        }

        public void Validate()
        {
            if (SchemaVersion != CurrentSchemaVersion)
                throw new InvalidOperationException("课件版本不受支持。");
            if (string.IsNullOrWhiteSpace(Id))
                throw new InvalidOperationException("课件标识无效。");
            if (string.IsNullOrWhiteSpace(Title))
                Title = "未命名课件";
            if (!IsFinite(CanvasWidth) || !IsFinite(CanvasHeight) || CanvasWidth <= 0 || CanvasHeight <= 0)
                throw new InvalidOperationException("页面尺寸无效。");
            if (Pages == null || Pages.Count == 0 || Pages.Count > 500)
                throw new InvalidOperationException("课件必须包含 1 到 500 个页面。");

            var pageIds = new HashSet<string>(StringComparer.Ordinal);
            var elementIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var page in Pages)
            {
                if (page == null || string.IsNullOrWhiteSpace(page.Id))
                    throw new InvalidOperationException("页面数据无效。");
                if (!pageIds.Add(page.Id))
                    throw new InvalidOperationException("课件包含重复的页面标识。");
                if (page.Elements == null || page.Elements.Count > 10000)
                    throw new InvalidOperationException("页面对象数量无效。");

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
                        element.Width < 0 || element.Height < 0 || element.FontSize < 0)
                        throw new InvalidOperationException("页面对象的位置或尺寸无效。");
                }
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

        public static BoardPage Create(string title)
        {
            return new BoardPage
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = title,
                BackgroundColor = "#FFFFFFFF",
                Elements = new List<BoardElement>()
            };
        }
    }

    [DataContract]
    public sealed class BoardElement
    {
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
                Content = "双击画布对象并在右侧编辑文字",
                FillColor = "#00FFFFFF",
                TextColor = "#FF202733",
                FontSize = 28
            };
        }

        public static BoardElement CreateShape(BoardElementType type, double left, double top)
        {
            if (type != BoardElementType.Rectangle && type != BoardElementType.Ellipse)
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
                FontSize = 22
            };
        }
    }

    [DataContract]
    public enum BoardElementType
    {
        [EnumMember]
        Text,
        [EnumMember]
        Rectangle,
        [EnumMember]
        Ellipse
    }
}

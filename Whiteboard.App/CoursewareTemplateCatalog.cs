using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public sealed class CoursewareTemplate
    {
        private readonly Func<BoardDocument> _createDocument;

        internal CoursewareTemplate(string title, string description, Func<BoardDocument> createDocument)
        {
            Title = title;
            Description = description;
            _createDocument = createDocument;
        }

        public string Title { get; private set; }
        public string Description { get; private set; }

        public BoardDocument CreateDocument()
        {
            BoardDocument document = _createDocument();
            document.Validate();
            return document;
        }

        public override string ToString()
        {
            return Title;
        }
    }

    public static class CoursewareTemplateCatalog
    {
        private static readonly IReadOnlyList<CoursewareTemplate> TemplateItems =
            new ReadOnlyCollection<CoursewareTemplate>(new List<CoursewareTemplate>
            {
                new CoursewareTemplate("课堂教学", "三页结构，包含学习目标、课堂内容和课后练习。", CreateLessonTemplate),
                new CoursewareTemplate("思维导图", "可编辑的中心主题、分支节点和连接箭头。", CreateMindMapTemplate),
                new CoursewareTemplate("坐标系", "预置坐标轴、刻度标记和数值标签。", CreateCoordinateTemplate),
                new CoursewareTemplate("配对活动", "带有三组题目的课堂互动配对活动。", CreateMatchingTemplate),
                new CoursewareTemplate("选择题", "带有选项与正确答案的课堂互动题目。", CreateChoiceTemplate)
            });

        public static IReadOnlyList<CoursewareTemplate> Templates
        {
            get { return TemplateItems; }
        }

        private static BoardDocument CreateLessonTemplate()
        {
            BoardDocument document = BoardDocument.CreateNew("课堂教学");
            document.Pages.Clear();
            AddLessonPage(document, "学习目标", "本课学习目标", new[]
            {
                "理解本课的核心概念",
                "掌握关键步骤与方法",
                "能够运用所学解决问题"
            });
            AddLessonPage(document, "课堂内容", "课堂内容", new[]
            {
                "一、导入与回顾",
                "二、新知讲解",
                "三、示例演练"
            });
            AddLessonPage(document, "课后练习", "巩固与拓展", new[]
            {
                "基础练习",
                "思考题",
                "拓展任务"
            });
            return document;
        }

        private static void AddLessonPage(BoardDocument document, string pageTitle,
            string heading, IList<string> items)
        {
            BoardPage page = BoardPage.Create(pageTitle);
            page.Elements.Add(CreateText(72, 62, 816, 60, heading, 34, "#FF1E2633"));
            BoardElement divider = CreateConnector(72, 138, 888, 138, null);
            divider.FillColor = "#FF2B7BF3";
            page.Elements.Add(divider);
            for (int index = 0; index < items.Count; index++)
                page.Elements.Add(CreateText(92, 178 + index * 88, 760, 54,
                    (index + 1) + ".  " + items[index], 24, "#FF354154"));
            document.Pages.Add(page);
        }

        private static BoardDocument CreateMindMapTemplate()
        {
            BoardDocument document = BoardDocument.CreateNew("思维导图");
            BoardPage page = document.Pages[0];
            page.Title = "思维导图";
            string groupId = Guid.NewGuid().ToString("N");
            page.Elements.Add(CreateConnector(391, 234, 590, 114, groupId, true));
            page.Elements.Add(CreateConnector(391, 267, 590, 267, groupId, true));
            page.Elements.Add(CreateConnector(391, 300, 590, 420, groupId, true));
            page.Elements.Add(CreateNode("主题", 90, 225, 300, 100, "#FFE7F2FF", groupId, 30));
            page.Elements.Add(CreateNode("分支一", 590, 82, 250, 64, "#FFEAF7EE", groupId, 22));
            page.Elements.Add(CreateNode("分支二", 590, 235, 250, 64, "#FFFFF3DB", groupId, 22));
            page.Elements.Add(CreateNode("分支三", 590, 388, 250, 64, "#FFFFE8E8", groupId, 22));
            return document;
        }

        private static BoardDocument CreateCoordinateTemplate()
        {
            BoardDocument document = BoardDocument.CreateNew("坐标系");
            BoardPage page = document.Pages[0];
            page.Title = "坐标系";
            page.Elements.Add(CreateText(72, 38, 816, 50, "坐标系与数值", 30, "#FF1E2633"));
            page.Elements.Add(CreateConnector(172, 286, 780, 286, null, true));
            page.Elements.Add(CreateConnector(476, 452, 476, 92, null, true));
            page.Elements.Add(CreateConnector(324, 278, 324, 294, null));
            page.Elements.Add(CreateConnector(400, 278, 400, 294, null));
            page.Elements.Add(CreateConnector(552, 278, 552, 294, null));
            page.Elements.Add(CreateConnector(628, 278, 628, 294, null));
            page.Elements.Add(CreateConnector(468, 206, 484, 206, null));
            page.Elements.Add(CreateConnector(468, 366, 484, 366, null));
            page.Elements.Add(CreateText(304, 300, 40, 34, "−2", 18, "#FF354154"));
            page.Elements.Add(CreateText(382, 300, 40, 34, "−1", 18, "#FF354154"));
            page.Elements.Add(CreateText(466, 300, 40, 34, "0", 18, "#FF354154"));
            page.Elements.Add(CreateText(542, 300, 40, 34, "1", 18, "#FF354154"));
            page.Elements.Add(CreateText(618, 300, 40, 34, "2", 18, "#FF354154"));
            page.Elements.Add(CreateText(792, 267, 42, 38, "x", 22, "#FF354154"));
            page.Elements.Add(CreateText(485, 70, 42, 38, "y", 22, "#FF354154"));
            return document;
        }

        private static BoardDocument CreateMatchingTemplate()
        {
            BoardDocument document = BoardDocument.CreateNew("配对活动");
            document.Pages[0].Title = "配对活动";
            document.Pages[0].MatchActivity = new BoardMatchActivity
            {
                Pairs = new List<BoardMatchPair>
                {
                    new BoardMatchPair { Id = Guid.NewGuid().ToString("N"), Prompt = "春", Answer = "季节" },
                    new BoardMatchPair { Id = Guid.NewGuid().ToString("N"), Prompt = "三角形", Answer = "图形" },
                    new BoardMatchPair { Id = Guid.NewGuid().ToString("N"), Prompt = "水蒸气", Answer = "气体" }
                }
            };
            document.Pages[0].Elements.Add(CreateText(120, 70, 720, 64, "课堂配对活动", 32, "#FF1E2633"));
            document.Pages[0].Elements.Add(CreateText(120, 145, 720, 48,
                "授课时打开活动，让学生将左侧内容与右侧答案配对。", 18, "#FF6C7887"));
            return document;
        }

        private static BoardDocument CreateChoiceTemplate()
        {
            BoardDocument document = BoardDocument.CreateNew("选择题");
            BoardPage page = document.Pages[0];
            page.Title = "选择题";
            page.ChoiceActivity = new BoardChoiceActivity
            {
                Questions = new List<BoardChoiceQuestion>
                {
                    new BoardChoiceQuestion
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Prompt = "水在标准大气压下的沸点是多少？",
                        CorrectOptionId = "option-2",
                        Options = new List<BoardChoiceOption>
                        {
                            new BoardChoiceOption { Id = "option-1", Text = "50 ℃" },
                            new BoardChoiceOption { Id = "option-2", Text = "100 ℃" },
                            new BoardChoiceOption { Id = "option-3", Text = "150 ℃" }
                        }
                    }
                }
            };
            page.Elements.Add(CreateText(110, 70, 740, 64, "随堂选择题", 32, "#FF1E2633"));
            page.Elements.Add(CreateText(110, 150, 740, 52, "水在标准大气压下的沸点是多少？", 24, "#FF354154"));
            page.Elements.Add(CreateText(142, 238, 640, 42, "A.  50 ℃", 20, "#FF354154"));
            page.Elements.Add(CreateText(142, 302, 640, 42, "B.  100 ℃", 20, "#FF354154"));
            page.Elements.Add(CreateText(142, 366, 640, 42, "C.  150 ℃", 20, "#FF354154"));
            return document;
        }

        private static BoardElement CreateText(double left, double top, double width, double height,
            string content, double fontSize, string color)
        {
            BoardElement element = BoardElement.CreateText(left, top);
            element.Width = width;
            element.Height = height;
            element.Content = content;
            element.FontSize = fontSize;
            element.TextColor = color;
            return element;
        }

        private static BoardElement CreateNode(string text, double left, double top, double width,
            double height, string fillColor, string groupId, double fontSize)
        {
            BoardElement element = CreateText(left, top, width, height, text, fontSize, "#FF1E2633");
            element.FillColor = fillColor;
            element.StrokeThickness = 2;
            element.GroupId = groupId;
            return element;
        }

        private static BoardElement CreateShape(BoardElementType type, double left, double top,
            double width, double height, string strokeColor, double strokeThickness)
        {
            BoardElement element = BoardElement.CreateShape(type, left, top);
            element.Width = width;
            element.Height = height;
            element.FillColor = strokeColor;
            element.StrokeThickness = strokeThickness;
            return element;
        }

        private static BoardElement CreateConnector(double startX, double startY, double endX,
            double endY, string groupId, bool arrowHead = false)
        {
            double left = Math.Min(startX, endX);
            double top = Math.Min(startY, endY);
            double width = Math.Max(1, Math.Abs(endX - startX));
            double height = Math.Max(1, Math.Abs(endY - startY));
            BoardElement element = CreateShape(arrowHead ? BoardElementType.Arrow : BoardElementType.Line,
                left, top, width, height, "#FF4A6C92", 2);
            element.LineStartX = (startX - left) / width;
            element.LineStartY = (startY - top) / height;
            element.LineEndX = (endX - left) / width;
            element.LineEndY = (endY - top) / height;
            element.LineEndHead = arrowHead ? BoardLineHeadStyle.Triangle : BoardLineHeadStyle.None;
            element.GroupId = groupId;
            return element;
        }
    }
}

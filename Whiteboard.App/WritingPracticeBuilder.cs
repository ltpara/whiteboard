using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public enum WritingGridType
    {
        TianZi,
        MiZi,
        EnglishFourLine
    }

    internal static class WritingPracticeBuilder
    {
        public const int MaximumCharacters = 12;
        public const int ColumnCount = 4;
        private const double CellSize = 76;

        public static List<string> GetTextElements(string value)
        {
            string text = (value ?? string.Empty).Trim();
            var elements = new List<string>();
            TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(text);
            while (enumerator.MoveNext())
            {
                string element = enumerator.GetTextElement();
                if (string.IsNullOrWhiteSpace(element) || element.Any(char.IsControl))
                    throw new InvalidOperationException("请输入连续的汉字或词语，不要包含空格或控制字符。");
                elements.Add(element);
                if (elements.Count > MaximumCharacters)
                    throw new InvalidOperationException("描红内容最多输入 12 个字符。");
            }

            if (elements.Count == 0)
                throw new InvalidOperationException("请输入要描红的汉字或词语。");
            return elements;
        }

        public static List<BoardElement> Create(double left, double top, string text,
            WritingGridType gridType, int rows)
        {
            if (!Enum.IsDefined(typeof(WritingGridType), gridType))
                throw new InvalidOperationException("书写格类型无效。");
            if (rows < 1 || rows > 4)
                throw new InvalidOperationException("书写练习行数需为 1 至 4 行。");

            List<string> characters = GetTextElements(text);
            string groupId = Guid.NewGuid().ToString("N");
            double width = ColumnCount * CellSize;
            double height = rows * CellSize;
            var elements = new List<BoardElement>();

            if (gridType != WritingGridType.EnglishFourLine)
            {
                for (int column = 0; column <= ColumnCount; column++)
                    elements.Add(CreateGuideLine(left + column * CellSize - 0.5, top, 1, height,
                        groupId, false, false, true));
                for (int row = 0; row <= rows; row++)
                    elements.Add(CreateGuideLine(left, top + row * CellSize - 0.5, width, 1,
                        groupId, false, false, false));
            }

            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < ColumnCount; column++)
                {
                    double cellLeft = left + column * CellSize;
                    double cellTop = top + row * CellSize;
                    if (gridType == WritingGridType.EnglishFourLine)
                    {
                        if (column == 0)
                        {
                            if (row == 0)
                                elements.Add(CreateGuideLine(left, top - 0.5, width, 1,
                                    groupId, false, false, false));
                            elements.Add(CreateGuideLine(left, cellTop + CellSize / 3 - 0.5,
                                width, 1, groupId, false, false, false));
                            elements.Add(CreateGuideLine(left, cellTop + 2 * CellSize / 3 - 0.5,
                                width, 1, groupId, true, false, false));
                            elements.Add(CreateGuideLine(left, cellTop + CellSize - 0.5,
                                width, 1, groupId, false, false, false));
                        }
                        if (row == 0)
                            elements.Add(CreateGuideLine(left + column * CellSize - 0.5, top, 1, height,
                                groupId, false, false, true));
                        if (column == ColumnCount - 1 && row == 0)
                            elements.Add(CreateGuideLine(left + width - 0.5, top, 1, height,
                                groupId, false, false, true));
                    }
                    else
                    {
                        elements.Add(CreateGuideLine(cellLeft + CellSize / 2 - 0.5, cellTop, 1, CellSize,
                            groupId, true, false, true));
                        elements.Add(CreateGuideLine(cellLeft, cellTop + CellSize / 2 - 0.5, CellSize, 1,
                            groupId, true, false, false));

                        if (gridType == WritingGridType.MiZi)
                        {
                            elements.Add(CreateDiagonal(cellLeft, cellTop, CellSize, CellSize,
                                groupId, 0, 0, 1, 1));
                            elements.Add(CreateDiagonal(cellLeft, cellTop, CellSize, CellSize,
                                groupId, 0, 1, 1, 0));
                        }
                    }
                }
            }

            int cellIndex = 0;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < ColumnCount; column++)
                {
                    string character = characters[cellIndex % characters.Count];
                    BoardElement sample = BoardElement.CreateText(left + column * CellSize,
                        top + row * CellSize);
                    sample.Width = CellSize;
                    sample.Height = CellSize;
                    sample.Content = character;
                    sample.FillColor = "#00FFFFFF";
                    sample.TextColor = "#80D16472";
                    sample.FontFamily = gridType == WritingGridType.EnglishFourLine ? "Arial" : "KaiTi";
                    sample.FontSize = gridType == WritingGridType.EnglishFourLine ? 36 : 54;
                    sample.TextVerticalAlignment = BoardTextVerticalAlignment.Center;
                    sample.GroupId = groupId;
                    BoardRichText richText = BoardRichText.FromPlainText(sample);
                    richText.Paragraphs[0].Alignment = BoardTextAlignment.Center;
                    sample.RichText = richText;
                    elements.Add(sample);
                    cellIndex++;
                }
            }

            return elements;
        }

        private static BoardElement CreateGuideLine(double left, double top, double width, double height,
            string groupId, bool dashed, bool diagonal, bool vertical)
        {
            BoardElement line = BoardElement.CreateShape(BoardElementType.Line, left, top);
            line.Width = width;
            line.Height = height;
            line.FillColor = diagonal ? "#FFC5CCD6" : dashed ? "#FFA9B3C0" : "#FF768395";
            line.StrokeThickness = diagonal ? 0.8 : dashed ? 0.9 : 1.2;
            line.LineDashStyle = dashed ? BoardLineDashStyle.Dashed :
                diagonal ? BoardLineDashStyle.Dotted : BoardLineDashStyle.Solid;
            line.GroupId = groupId;

            if (vertical)
            {
                line.LineStartX = 0.5;
                line.LineStartY = 0;
                line.LineEndX = 0.5;
                line.LineEndY = 1;
            }
            else
            {
                line.LineStartX = 0;
                line.LineStartY = 0.5;
                line.LineEndX = 1;
                line.LineEndY = 0.5;
            }
            return line;
        }

        private static BoardElement CreateDiagonal(double left, double top, double width, double height,
            string groupId, double startX, double startY, double endX, double endY)
        {
            BoardElement line = CreateGuideLine(left, top, width, height, groupId, false, true, false);
            line.LineStartX = startX;
            line.LineStartY = startY;
            line.LineEndX = endX;
            line.LineEndY = endY;
            return line;
        }
    }
}

using System;
using System.Collections.Generic;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class PoemPracticeBuilder
    {
        public static List<BoardElement> CreateElements(BoardPoemPractice practice, double canvasWidth)
        {
            if (practice == null) throw new ArgumentNullException(nameof(practice));
            practice.Validate();
            string groupId = practice.GroupId ?? Guid.NewGuid().ToString("N");
            practice.GroupId = groupId;
            double center = canvasWidth / 2;
            var elements = new List<BoardElement>();

            BoardElement title = CreateText(practice.Title, center - 290, 56, 580, 54,
                Math.Max(18, Math.Min(34, 560d / practice.Title.Length)), "#FF202733", true, groupId, false);
            AlignText(title, BoardTextAlignment.Center);
            elements.Add(title);

            BoardElement author = CreateText("〔" + practice.Author + "〕", center - 210, 115, 420, 36,
                Math.Max(16, Math.Min(19, 380d / (practice.Author.Length + 2))),
                "#FF687386", false, groupId, false);
            AlignText(author, BoardTextAlignment.Center);
            elements.Add(author);

            double rowHeight = practice.Lines.Count <= 4 ? 54 : 45;
            double bodyTop = practice.Lines.Count <= 4 ? 178 : 158;
            for (int index = 0; index < practice.Lines.Count; index++)
            {
                BoardElement verse = CreateText(practice.Lines[index], center - 300,
                    bodyTop + rowHeight * index, 600, rowHeight,
                    Math.Max(18, Math.Min(28, 560d / practice.Lines[index].Length)), "#FF26364B", false,
                    groupId, practice.MaskVerses);
                AlignText(verse, BoardTextAlignment.Center);
                elements.Add(verse);
            }

            return elements;
        }

        private static BoardElement CreateText(string content, double left, double top,
            double width, double height, double fontSize, string color, bool bold,
            string groupId, bool masked)
        {
            BoardElement element = BoardElement.CreateText(left, top);
            element.Content = content;
            element.Width = width;
            element.Height = height;
            element.FontFamily = "KaiTi";
            element.FontSize = fontSize;
            element.TextColor = color;
            element.IsBold = bold;
            element.GroupId = groupId;
            if (masked) element.TextEffects = new BoardTextEffects { Masked = true };
            element.RichText = BoardRichText.FromPlainText(element);
            return element;
        }

        private static void AlignText(BoardElement element, BoardTextAlignment alignment)
        {
            element.RichText.Paragraphs[0].Alignment = alignment;
        }
    }
}

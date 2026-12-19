using System;
using System.Collections.Generic;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class EnglishWordPracticeBuilder
    {
        private const double PreferredCardHeight = 78;

        public static List<BoardElement> CreateElements(BoardEnglishPractice practice,
            double canvasWidth, double canvasHeight)
        {
            if (practice == null) throw new ArgumentNullException(nameof(practice));
            practice.Validate();
            if (!IsPositiveFinite(canvasWidth) || !IsPositiveFinite(canvasHeight))
                throw new InvalidOperationException("页面尺寸无效，无法排版英语词卡。");

            string groupId = practice.GroupId ?? Guid.NewGuid().ToString("N");
            practice.GroupId = groupId;
            int columnCount = canvasWidth >= 720 ? 4 : canvasWidth >= 500 ? 3 : 2;
            int rowCount = (practice.Words.Count + columnCount - 1) / columnCount;
            double horizontalMargin = Math.Min(34, canvasWidth * 0.04);
            double columnGap = Math.Min(10, canvasWidth * 0.015);
            double topMargin = Math.Min(16, canvasHeight * 0.03);
            double rowGap = Math.Min(8, canvasHeight * 0.015);
            double cardWidth = (canvasWidth - 2 * horizontalMargin - (columnCount - 1) * columnGap) / columnCount;
            double cardHeight = Math.Min(PreferredCardHeight,
                (canvasHeight - 2 * topMargin - (rowCount - 1) * rowGap) / rowCount);
            var elements = new List<BoardElement>(practice.Words.Count);
            for (int index = 0; index < practice.Words.Count; index++)
            {
                int row = index / columnCount;
                int column = index % columnCount;
                BoardEnglishWord word = practice.Words[index];
                BoardElement card = BoardElement.CreateText(
                    horizontalMargin + column * (cardWidth + columnGap),
                    topMargin + row * (cardHeight + rowGap));
                card.Width = cardWidth;
                card.Height = cardHeight;
                string ipa = EnglishDictionaryStore.NormalizePhoneticToIpa(word.Phonetic);
                card.Content = word.Word + "\n/" + ipa + "/\n" + Shorten(word.Translation, 72);
                card.FontFamily = "Arial";
                card.TextColor = "#FF26364B";
                card.FillColor = "#FFF2F6FB";
                card.TextVerticalAlignment = BoardTextVerticalAlignment.Center;
                card.GroupId = groupId;
                double scale = Math.Min(cardWidth / 200, cardHeight / PreferredCardHeight);
                card.FontSize = Math.Max(6, 18 * scale);
                card.RichText = CreateCardRichText(word, ipa, Shorten(word.Translation, 72), scale);
                elements.Add(card);
            }
            return elements;
        }

        private static BoardRichText CreateCardRichText(BoardEnglishWord word, string ipa, string translation, double scale)
        {
            return new BoardRichText
            {
                Paragraphs = new List<BoardTextParagraph>
                {
                    Paragraph(word.Word, Math.Max(8, 20 * scale), "#FF243750", true),
                    Paragraph("/" + ipa + "/", Math.Max(7, 13 * scale), "#FF69798B", false),
                    Paragraph(translation, Math.Max(7, 14 * scale), "#FF46576B", false)
                }
            };
        }

        private static BoardTextParagraph Paragraph(string text, double fontSize, string color, bool bold)
        {
            return new BoardTextParagraph
            {
                Alignment = BoardTextAlignment.Center,
                Runs = new List<BoardTextRun>
                {
                    new BoardTextRun
                    {
                        Text = text,
                        FontFamily = "Arial",
                        FontSize = fontSize,
                        Color = color,
                        Bold = bold
                    }
                }
            };
        }

        private static string Shorten(string value, int maximumLength) =>
            value.Length <= maximumLength ? value : value.Substring(0, maximumLength - 1) + "…";

        private static bool IsPositiveFinite(double value) => value > 0 &&
            !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    [DataContract]
    internal sealed class WordFlashcardData
    {
        [DataMember(Order = 0)] public string Word { get; set; } = string.Empty;
        [DataMember(Order = 1)] public string Phonetic { get; set; } = string.Empty;
        [DataMember(Order = 2)] public string Translation { get; set; } = string.Empty;
        [DataMember(Order = 3)] public string Definition { get; set; } = string.Empty;
        [DataMember(Order = 4)] public string ExampleSentence { get; set; } = string.Empty;
        [DataMember(Order = 5)] public bool ShowingBack { get; set; }

        public WordFlashcardData Clone()
        {
            return new WordFlashcardData
            {
                Word = Word ?? string.Empty,
                Phonetic = Phonetic ?? string.Empty,
                Translation = Translation ?? string.Empty,
                Definition = Definition ?? string.Empty,
                ExampleSentence = ExampleSentence ?? string.Empty,
                ShowingBack = ShowingBack
            };
        }
    }

    /// <summary>
    /// Builds and flips K12 interactive English Word Flashcards as native <see cref="BoardElement"/>
    /// cards on the whiteboard canvas (front: English word + IPA; back: Chinese meaning + example).
    /// </summary>
    internal static class WordFlashcardHelper
    {
        public const string FrontFillColor = "#FFFFFBEB";
        public const string BackFillColor = "#FFECFDF5";

        private static readonly DataContractJsonSerializer Serializer =
            new DataContractJsonSerializer(typeof(WordFlashcardData));

        public static bool IsFlashcard(BoardElement element)
        {
            return element != null &&
                   element.Type == BoardElementType.Text &&
                   !string.IsNullOrWhiteSpace(element.FlashcardPayload) &&
                   TryParse(element.FlashcardPayload, out _);
        }

        public static string Serialize(WordFlashcardData data)
        {
            if (data == null) return null;
            using (var ms = new MemoryStream())
            {
                Serializer.WriteObject(ms, data);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static bool TryParse(string payload, out WordFlashcardData data)
        {
            data = null;
            if (string.IsNullOrWhiteSpace(payload)) return false;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(payload);
                using (var ms = new MemoryStream(bytes))
                {
                    var parsed = Serializer.ReadObject(ms) as WordFlashcardData;
                    if (parsed == null || string.IsNullOrWhiteSpace(parsed.Word))
                        return false;
                    data = parsed;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string GetSpokenText(BoardElement element)
        {
            if (element != null && TryParse(element.FlashcardPayload, out WordFlashcardData data))
                return data.Word.Trim();
            return (element?.Content ?? string.Empty).Trim();
        }

        public static BoardElement CreateFlashcardElement(
            WordFlashcardData input, double canvasWidth, double canvasHeight, int slotIndex)
        {
            if (input == null || string.IsNullOrWhiteSpace(input.Word))
                throw new ArgumentException("Word is required for a flashcard.", nameof(input));

            WordFlashcardData data = Normalize(input);
            double cardW = 360;
            double cardH = string.IsNullOrWhiteSpace(data.ExampleSentence) ? 204 : 238;
            double safeCanvasW = canvasWidth > 100 ? canvasWidth : 960;
            double safeCanvasH = canvasHeight > 100 ? canvasHeight : 540;
            cardW = Math.Min(cardW, Math.Max(260, safeCanvasW - 48));
            cardH = Math.Min(cardH, Math.Max(180, safeCanvasH - 48));

            int slot = Math.Abs(slotIndex) % 5;
            double left = Math.Max(20, Math.Min(safeCanvasW - cardW - 20, (safeCanvasW - cardW) * 0.5 + (slot - 2) * 28));
            double top = Math.Max(20, Math.Min(safeCanvasH - cardH - 20, (safeCanvasH - cardH) * 0.34 + slot * 24));

            BoardElement card = BoardElement.CreateText(left, top);
            card.Width = cardW;
            card.Height = cardH;
            card.FontFamily = "Microsoft YaHei UI";
            card.FontSize = 22;
            card.TextColor = "#FF0F172A";
            card.TextVerticalAlignment = BoardTextVerticalAlignment.Center;
            ApplyFace(card, data);
            return card;
        }

        public static void ApplyFace(BoardElement element, WordFlashcardData input)
        {
            if (element == null || input == null) return;
            WordFlashcardData data = Normalize(input);
            string ipa = FormatPhonetic(data.Phonetic);

            element.FlashcardPayload = Serialize(data);
            element.FillColor = data.ShowingBack ? BackFillColor : FrontFillColor;
            element.TextVerticalAlignment = BoardTextVerticalAlignment.Center;

            if (!data.ShowingBack)
            {
                var lines = new List<string> { "🃏 英语单词闪卡 · 正面", data.Word };
                if (!string.IsNullOrEmpty(ipa)) lines.Add(ipa);
                lines.Add("👆 点击上方「🔄 翻面」查看中文释义");
                element.Content = string.Join("\n", lines);
                element.RichText = BuildFrontRichText(data.Word, ipa);
            }
            else
            {
                string meaning = string.IsNullOrWhiteSpace(data.Translation)
                    ? "（可双击编辑补充中文释义）"
                    : data.Translation;
                var lines = new List<string>
                {
                    "🃏 英语单词闪卡 · 释义面",
                    string.IsNullOrEmpty(ipa) ? data.Word : $"{data.Word}  {ipa}",
                    meaning
                };
                string sub = !string.IsNullOrWhiteSpace(data.ExampleSentence)
                    ? "例句：" + data.ExampleSentence
                    : (!string.IsNullOrWhiteSpace(data.Definition) ? data.Definition : string.Empty);
                if (!string.IsNullOrEmpty(sub)) lines.Add(sub);
                element.Content = string.Join("\n", lines);
                element.RichText = BuildBackRichText(data.Word, ipa, meaning, sub);
            }
        }

        private static WordFlashcardData Normalize(WordFlashcardData src)
        {
            return new WordFlashcardData
            {
                Word = TrimMax(src.Word, 64),
                Phonetic = TrimMax(src.Phonetic, 64),
                Translation = TrimMax(src.Translation, 180),
                Definition = TrimMax(src.Definition, 180),
                ExampleSentence = TrimMax(src.ExampleSentence, 180),
                ShowingBack = src.ShowingBack
            };
        }

        private static string TrimMax(string value, int maxLen)
        {
            string cleaned = (value ?? string.Empty).Replace("\r\n", " ").Replace('\n', ' ').Trim();
            if (cleaned.Length <= maxLen) return cleaned;
            return cleaned.Substring(0, maxLen - 1).TrimEnd() + "…";
        }

        private static string FormatPhonetic(string phonetic)
        {
            string normalized = EnglishDictionaryStore.NormalizePhoneticToIpa(phonetic);
            return string.IsNullOrEmpty(normalized) ? string.Empty : $"/{normalized}/";
        }

        private static BoardRichText BuildFrontRichText(string word, string ipa)
        {
            var paragraphs = new List<BoardTextParagraph>
            {
                MakeParagraph("🃏 英语单词闪卡 · 正面", 12, "#FFB45309", bold: true),
                MakeParagraph(word, 34, "#FF0F172A", bold: true)
            };
            if (!string.IsNullOrEmpty(ipa))
                paragraphs.Add(MakeParagraph(ipa, 18, "#FF2563EB", bold: false));
            paragraphs.Add(MakeParagraph("👆 点击上方「🔄 翻面」查看中文释义", 12.5, "#FF64748B", bold: false));
            return new BoardRichText { Paragraphs = paragraphs };
        }

        private static BoardRichText BuildBackRichText(string word, string ipa, string meaning, string subLine)
        {
            var paragraphs = new List<BoardTextParagraph>
            {
                MakeParagraph("🃏 英语单词闪卡 · 释义面", 12, "#FF047857", bold: true)
            };

            var headerRuns = new List<BoardTextRun>
            {
                new BoardTextRun
                {
                    Text = word,
                    FontFamily = "Microsoft YaHei UI",
                    FontSize = 24,
                    Color = "#FF0F172A",
                    Bold = true
                }
            };
            if (!string.IsNullOrEmpty(ipa))
            {
                headerRuns.Add(new BoardTextRun
                {
                    Text = "  " + ipa,
                    FontFamily = "Microsoft YaHei UI",
                    FontSize = 16,
                    Color = "#FF0284C7",
                    Bold = false
                });
            }
            paragraphs.Add(new BoardTextParagraph
            {
                Alignment = BoardTextAlignment.Center,
                Runs = headerRuns
            });

            paragraphs.Add(MakeParagraph(meaning, 20, "#FF065F46", bold: true));
            if (!string.IsNullOrEmpty(subLine))
                paragraphs.Add(MakeParagraph(subLine, 13.5, "#FF334155", bold: false));
            return new BoardRichText { Paragraphs = paragraphs };
        }

        private static BoardTextParagraph MakeParagraph(string text, double fontSize, string color, bool bold)
        {
            return new BoardTextParagraph
            {
                Alignment = BoardTextAlignment.Center,
                Runs = new List<BoardTextRun>
                {
                    new BoardTextRun
                    {
                        Text = text,
                        FontFamily = "Microsoft YaHei UI",
                        FontSize = fontSize,
                        Color = color,
                        Bold = bold
                    }
                }
            };
        }
    }
}

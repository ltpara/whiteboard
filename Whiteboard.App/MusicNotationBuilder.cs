using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class MusicNote
    {
        public string Name { get; set; }
        public string Label { get; set; }
        public double Frequency { get; set; }
        public int StaffStep { get; set; }
    }

    internal static class MusicNoteCatalog
    {
        private static readonly MusicNote[] Notes =
        {
            Note("C4", "C", 261.63, -2), Note("D4", "D", 293.66, -1),
            Note("E4", "E", 329.63, 0), Note("F4", "F", 349.23, 1),
            Note("G4", "G", 392.00, 2), Note("A4", "A", 440.00, 3),
            Note("B4", "B", 493.88, 4), Note("C5", "C", 523.25, 5),
            Note("D5", "D", 587.33, 6), Note("E5", "E", 659.25, 7),
            Note("F5", "F", 698.46, 8), Note("G5", "G", 783.99, 9)
        };

        public static IReadOnlyList<MusicNote> All => Notes;

        public static MusicNote Find(string name) => Notes.FirstOrDefault(note =>
            string.Equals(note.Name, name, StringComparison.OrdinalIgnoreCase));

        private static MusicNote Note(string name, string label, double frequency, int staffStep) =>
            new MusicNote { Name = name, Label = label, Frequency = frequency, StaffStep = staffStep };
    }

    internal static class ToneSynthesizer
    {
        public static byte[] CreateWave(double frequency, int durationMilliseconds = 180,
            int sampleRate = 22050)
        {
            if (double.IsNaN(frequency) || double.IsInfinity(frequency) || frequency < 20 || frequency > 20000)
                throw new ArgumentOutOfRangeException(nameof(frequency));
            if (durationMilliseconds < 20 || durationMilliseconds > 2000)
                throw new ArgumentOutOfRangeException(nameof(durationMilliseconds));
            int sampleCount = sampleRate * durationMilliseconds / 1000;
            const short channels = 1;
            const short bitsPerSample = 16;
            int dataLength = sampleCount * channels * bitsPerSample / 8;
            using (var stream = new MemoryStream(44 + dataLength))
            using (var writer = new BinaryWriter(stream, Encoding.ASCII))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataLength);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write(channels);
                writer.Write(sampleRate);
                writer.Write(sampleRate * channels * bitsPerSample / 8);
                writer.Write((short)(channels * bitsPerSample / 8));
                writer.Write(bitsPerSample);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataLength);
                for (int index = 0; index < sampleCount; index++)
                {
                    double progress = index / (double)sampleCount;
                    double envelope = Math.Min(1, progress * 32) * Math.Min(1, (1 - progress) * 20);
                    short sample = (short)(Math.Sin(2 * Math.PI * frequency * index / sampleRate) *
                        short.MaxValue * .24 * envelope);
                    writer.Write(sample);
                }
                writer.Flush();
                return stream.ToArray();
            }
        }

        public static SoundPlayer Play(MusicNote note)
        {
            if (note == null) throw new ArgumentNullException(nameof(note));
            var stream = new MemoryStream(CreateWave(note.Frequency));
            var player = new SoundPlayer(stream);
            player.Play();
            return player;
        }
    }

    internal static class MusicNotationBuilder
    {
        private const double DesignWidth = 760;
        private const double DesignHeight = 390;
        private const string Ink = "#FF293A50";
        private const string Accent = "#FF386FA4";

        public static List<BoardElement> Create(IReadOnlyList<MusicNote> notes,
            double canvasWidth, double canvasHeight, string title = "我的旋律")
        {
            var elements = new List<BoardElement>();
            string groupId = Guid.NewGuid().ToString("N");
            AddText(elements, title ?? "我的旋律", 60, 18, 640, 38, 25, Ink, true, groupId);
            AddText(elements, "高音谱号  ·  4/4", 92, 72, 210, 26, 15, "#FF687386", false, groupId);
            for (int index = 0; index < 5; index++)
                AddLine(elements, 92, 132 + index * 18, 690, 132 + index * 18, "#FF6B7D91", 1.3, groupId);
            AddText(elements, "𝄞", 103, 126, 48, 74, 54, Accent, false, groupId);
            AddLine(elements, 145, 132, 145, 204, "#FF6B7D91", 1.2, groupId);

            IReadOnlyList<MusicNote> safeNotes = notes ?? new List<MusicNote>();
            for (int index = 0; index < safeNotes.Count; index++)
            {
                MusicNote note = safeNotes[index] ?? MusicNoteCatalog.All[0];
                double x = 184 + index * 42;
                if (x > 656) break;
                double y = 204 - note.StaffStep * 9;
                AddEllipse(elements, x - 9, y - 7, 18, 13, Accent, Accent, 1, groupId);
                AddLine(elements, x + 7, y - 2, x + 7, y - 48, Accent, 2, groupId);
                AddText(elements, note.Name, x - 19, 232, 38, 24, 12, Ink, false, groupId, true);
                if ((index + 1) % 4 == 0)
                    AddLine(elements, x + 28, 128, x + 28, 208, "#FF9AA8B5", 1, groupId);
            }
            if (safeNotes.Count == 0)
                AddText(elements, "点击虚拟键盘添加音符", 250, 160, 300, 28, 17, "#FF8A97A5", false, groupId, true);
            AddText(elements, "音符 " + safeNotes.Count + " 个", 92, 286, 150, 26, 14, "#FF687386", false, groupId);
            AddText(elements, "每个对象均可单独编辑或取消组合后调整", 92, 322, 360, 25, 12, "#FF8A97A5", false, groupId);
            FitToCanvas(elements, canvasWidth, canvasHeight);
            return elements;
        }

        private static void AddLine(ICollection<BoardElement> items, double x1, double y1, double x2,
            double y2, string color, double thickness, string groupId)
        {
            var line = BoardElement.CreateShape(BoardElementType.Line, Math.Min(x1, x2), Math.Min(y1, y2));
            line.Width = Math.Max(1, Math.Abs(x2 - x1));
            line.Height = Math.Max(1, Math.Abs(y2 - y1));
            line.LineStartX = Math.Abs(x2 - x1) < .001 ? .5 : x1 < x2 ? 0 : 1;
            line.LineEndX = Math.Abs(x2 - x1) < .001 ? .5 : x1 < x2 ? 1 : 0;
            line.LineStartY = Math.Abs(y2 - y1) < .001 ? .5 : y1 < y2 ? 0 : 1;
            line.LineEndY = Math.Abs(y2 - y1) < .001 ? .5 : y1 < y2 ? 1 : 0;
            line.FillColor = color;
            line.StrokeThickness = thickness;
            line.GroupId = groupId;
            items.Add(line);
        }

        private static void AddEllipse(ICollection<BoardElement> items, double left, double top,
            double width, double height, string fill, string stroke, double thickness, string groupId)
        {
            var shape = BoardElement.CreateShape(BoardElementType.Ellipse, left, top);
            shape.Width = width;
            shape.Height = height;
            shape.FillColor = fill;
            shape.StrokeThickness = thickness;
            shape.Appearance = new ShapeAppearance { Outline = stroke, Thickness = thickness };
            shape.GroupId = groupId;
            items.Add(shape);
        }

        private static void AddText(ICollection<BoardElement> items, string value, double left,
            double top, double width, double height, double size, string color, bool bold,
            string groupId, bool center = false)
        {
            var text = BoardElement.CreateText(left, top);
            text.Content = value;
            text.Width = width;
            text.Height = height;
            text.FontFamily = "Microsoft YaHei UI";
            text.FontSize = size;
            text.TextColor = color;
            text.IsBold = bold;
            text.TextVerticalAlignment = BoardTextVerticalAlignment.Center;
            text.GroupId = groupId;
            if (center)
                text.RichText = new BoardRichText
                {
                    Paragraphs = new List<BoardTextParagraph>
                    {
                        new BoardTextParagraph
                        {
                            Alignment = BoardTextAlignment.Center,
                            Runs = new List<BoardTextRun> { new BoardTextRun
                            {
                                Text = value, FontFamily = text.FontFamily, FontSize = size,
                                Color = color, Bold = bold
                            } }
                        }
                    }
                };
            items.Add(text);
        }

        private static void FitToCanvas(IList<BoardElement> elements, double canvasWidth, double canvasHeight)
        {
            double scale = Math.Min(1, Math.Min(Math.Max(.1, (canvasWidth - 40) / DesignWidth),
                Math.Max(.1, (canvasHeight - 40) / DesignHeight)));
            double left = Math.Max(0, (canvasWidth - DesignWidth * scale) / 2);
            double top = Math.Max(0, (canvasHeight - DesignHeight * scale) / 2);
            foreach (BoardElement element in elements)
            {
                element.Left = left + element.Left * scale;
                element.Top = top + element.Top * scale;
                element.Width *= scale;
                element.Height *= scale;
                element.StrokeThickness *= scale;
                if (element.Type == BoardElementType.Text) element.FontSize *= scale;
            }
        }
    }
}

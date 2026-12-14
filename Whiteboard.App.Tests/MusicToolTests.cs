using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void MusicNotationAndVirtualKeyboardWorkOffline()
        {
            Assert(MusicNoteCatalog.All.Count == 12 && MusicNoteCatalog.Find("C4")?.Frequency == 261.63 &&
                MusicNoteCatalog.Find("A4")?.Frequency == 440 &&
                MusicNoteCatalog.Find("G5")?.StaffStep == 9 && MusicNoteCatalog.Find("C6") == null,
                "The virtual keyboard did not expose the expected offline musical note range.");
            byte[] wave = ToneSynthesizer.CreateWave(440, 100, 22050);
            Assert(wave.Length == 44 + 2205 * 2 && EncodingAscii(wave, 0, 4) == "RIFF" &&
                EncodingAscii(wave, 8, 8) == "WAVEfmt " && EncodingAscii(wave, 36, 4) == "data" &&
                BitConverter.ToInt32(wave, 24) == 22050 && BitConverter.ToInt32(wave, 40) == 4410,
                "The generated offline note sample did not contain a valid PCM WAVE header.");
            bool rejectedFrequency = false;
            try { ToneSynthesizer.CreateWave(double.NaN); }
            catch (ArgumentOutOfRangeException) { rejectedFrequency = true; }
            Assert(rejectedFrequency, "The offline synthesizer accepted a non-finite frequency.");

            var notes = new[] { MusicNoteCatalog.Find("C4"), MusicNoteCatalog.Find("E4"),
                MusicNoteCatalog.Find("G4"), MusicNoteCatalog.Find("C5") };
            foreach (Tuple<double, double> canvas in new[]
                { Tuple.Create(960d, 540d), Tuple.Create(320d, 240d), Tuple.Create(540d, 960d) })
            {
                var elements = MusicNotationBuilder.Create(notes, canvas.Item1, canvas.Item2, "和弦练习");
                Assert(elements.Count > 15 && elements.Select(element => element.Id).Distinct().Count() == elements.Count &&
                    elements.Select(element => element.GroupId).Distinct().Count() == 1 &&
                    elements.All(element => element.Left >= -0.01 && element.Top >= -0.01 &&
                        element.Left + element.Width <= canvas.Item1 + .01 &&
                        element.Top + element.Height <= canvas.Item2 + .01),
                    "The editable score layout did not fit its canvas or share a movable group.");
                Assert(elements.Any(element => element.Type == BoardElementType.Line) &&
                    elements.Any(element => element.Type == BoardElementType.Ellipse) &&
                    elements.Any(element => element.Type == BoardElementType.Text && element.Content == "C5"),
                    "The score builder omitted staff lines, noteheads, or note labels.");
                using (BoardDocument document = BoardDocument.CreateNew("音乐谱面"))
                {
                    document.CanvasWidth = canvas.Item1;
                    document.CanvasHeight = canvas.Item2;
                    document.Pages[0].Elements.AddRange(elements);
                    document.Validate();
                    BitmapSource thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(document,
                        document.Pages[0], 480, 270);
                    byte[] pixels = CopyPixels(thumbnail);
                    Assert(pixels.Any(value => value != pixels[0]),
                        "The musical score did not appear in its courseware thumbnail.");
                }
            }

            var window = new MusicToolWindow();
            try
            {
                Assert(window.KeyboardPanel.Children.Count == 12 && window.Notes.Count == 0,
                    "The music tool did not show its complete virtual keyboard.");
                foreach (string noteName in new[] { "C4", "E4", "G4", "C5" })
                {
                    Button button = window.KeyboardPanel.Children.OfType<Button>().Single(item =>
                        item.Content.ToString() == noteName);
                    Call(window, "Note_Click", button, new RoutedEventArgs(Button.ClickEvent));
                }
                Assert(window.Notes.Select(note => note.Name).SequenceEqual(new[] { "C4", "E4", "G4", "C5" }) &&
                    window.NoteCountText.Text == "共 4 个音符" &&
                    window.StaffCanvas.Children.OfType<System.Windows.Shapes.Ellipse>().Count() == 4,
                    "Clicking virtual piano keys did not add and preview the corresponding score notes.");
                Call(window, "ClearNotes_Click", window, new RoutedEventArgs());
                Assert(window.Notes.Count == 0 && window.NoteCountText.Text == "共 0 个音符",
                    "Clearing score notes did not reset the score and counter.");
            }
            finally
            {
                window.Close();
            }

            BoardDocument documentForInsertion = BoardDocument.CreateNew("音乐课件");
            MainWindow main = CreateWindow(documentForInsertion,
                new RecoveryStore(Path.Combine(_directory, "music-tools")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");
            byte[] blankCanvas = ExportPixels(main);
            var score = MusicNotationBuilder.Create(notes, documentForInsertion.CanvasWidth,
                documentForInsertion.CanvasHeight, "小星星主题");
            Call(main, "AddSubjectToolElements", score, "插入五线谱");
            BoardPage page = documentForInsertion.Pages[0];
            Assert(page.Elements.Count == score.Count && page.Elements.All(element =>
                element.GroupId == score[0].GroupId) && !ExportPixels(main).SequenceEqual(blankCanvas),
                "Inserting the score did not create grouped editable objects on the board.");
            history.Undo();
            Assert(page.Elements.Count == 0, "Undo did not remove the musical score.");
            history.Redo();
            Assert(page.Elements.Count == score.Count, "Redo did not restore the musical score.");

            string path = Path.Combine(_directory, "music-score.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, documentForInsertion);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.Pages[0].Elements.Count == score.Count &&
                    reopened.Pages[0].Elements.Any(element => element.Content == "小星星主题") &&
                    reopened.Pages[0].Elements.Any(element => element.Content == "C5"),
                    "The title and musical notes did not survive a courseware save and reopen.");
        }

        private static string EncodingAscii(byte[] bytes, int offset, int count) =>
            System.Text.Encoding.ASCII.GetString(bytes, offset, count);
    }
}

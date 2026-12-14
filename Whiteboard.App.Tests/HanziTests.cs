using System;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Whiteboard.App;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void HanziStrokeOrderLoadsOfflineAndSteps()
        {
            BoardDocument document = BoardDocument.CreateNew("汉字笔顺入口");
            MainWindow main = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "hanzi-study")),
                () => MessageBoxResult.Cancel);
            Call(main, "ShowHanziStrokeOrder_Click", main.FindName("AddHanziStrokeOrderButton"), new RoutedEventArgs());
            var window = Application.Current.Windows.OfType<HanziStrokeOrderWindow>().LastOrDefault();
            Assert(window?.IsVisible == true, "The subject tools menu did not open the Hanzi stroke-order window.");
            Call(main, "ShowHanziStrokeOrder_Click", main.FindName("AddHanziStrokeOrderButton"), new RoutedEventArgs());
            Assert(Application.Current.Windows.OfType<HanziStrokeOrderWindow>().Count(item => item.IsVisible) == 1,
                "Repeatedly opening the subject tool created duplicate windows.");
            WaitForTask(window.SearchCharacterAsync("永"));

            Assert(window.PinyinText.Text == "yǒng" && window.RadicalText.Text == "水" &&
                window.StrokeCountText.Text == "5 画" && HanziCharacterDataStore.CharacterCount > 8000,
                "Unexpected offline character data. pinyin=" + window.PinyinText.Text +
                ", radical=" + window.RadicalText.Text + ", strokes=" + window.StrokeCountText.Text +
                ", coverage=" + HanziCharacterDataStore.CharacterCount);
            Assert(window.StrokePreview.CharacterData.Character == "永" &&
                window.StrokePreview.CharacterData.Medians.Count == 5,
                "The offline character view did not load stroke paths and medians.");
            using (Stream resource = typeof(HanziCharacterDataStore).Assembly
                .GetManifestResourceStream("Whiteboard.App.Data.HanziCharacterSources.zip"))
            using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
            {
                string[] requiredFiles = { "dictionary.txt", "graphics.txt", "COPYING", "LGPL",
                    "ARPHICPL.TXT", "SOURCE-REVISION.txt" };
                Assert(requiredFiles.All(name => archive.GetEntry(name) != null),
                    "The embedded character data package omitted a source or license record.");
            }

            HanziStrokeView view = window.StrokePreview;
            view.Measure(new Size(280, 280));
            view.Arrange(new Rect(0, 0, 280, 280));
            view.UpdateLayout();
            byte[] initialPixels = RenderStrokeView(view);

            Call(window, "NextStroke_Click", null, new RoutedEventArgs());
            Assert(view.CompletedStrokeCount == 1 && window.ProgressText.Text.Contains("1 / 5"),
                "The next-stroke control did not advance the demonstration.");
            Call(window, "NextStroke_Click", null, new RoutedEventArgs());
            Call(window, "NextStroke_Click", null, new RoutedEventArgs());
            byte[] laterPixels = RenderStrokeView(view);
            Assert(view.CompletedStrokeCount == 3 && !initialPixels.SequenceEqual(laterPixels),
                "Completed strokes did not update their visual state. step=" + view.CompletedStrokeCount +
                ", pixelsChanged=" + !initialPixels.SequenceEqual(laterPixels) +
                ", renderedBytes=" + laterPixels.Length);

            Call(window, "PreviousStroke_Click", null, new RoutedEventArgs());
            Assert(view.CompletedStrokeCount == 2, "The previous-stroke control did not step backward.");
            Call(window, "PlayStrokes_Click", null, new RoutedEventArgs());
            Assert(window.PlayStrokesButton.Content.ToString() == "暂停",
                "The playback control did not start a timed stroke demonstration.");
            Call(window, "PlayStrokes_Click", null, new RoutedEventArgs());
            Assert(window.PlayStrokesButton.Content.ToString() == "继续",
                "The playback control did not pause the timed demonstration.");
            Call(window, "ResetStrokes_Click", null, new RoutedEventArgs());
            Assert(view.CompletedStrokeCount == 0 && window.PreviousStrokeButton.IsEnabled == false,
                "Reset did not return the demonstration to its first stroke.");

            WaitForTask(window.SearchCharacterAsync("永川"));
            Assert(window.StatusText.Text.Contains("一次查询一个汉字") && view.CharacterData == null,
                "A multi-character search did not show the single-character input requirement.");
            window.Close();
        }

        private static byte[] RenderStrokeView(HanziStrokeView view)
        {
            view.Measure(new Size(280, 280));
            view.Arrange(new Rect(0, 0, 280, 280));
            view.UpdateLayout();
            var bitmap = new RenderTargetBitmap(280, 280, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(view);
            return CopyPixels(bitmap);
        }
    }
}

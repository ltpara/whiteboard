using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static string SilentWave(string name, int seconds)
        {
            string path = Path.Combine(_directory, name + ".wav");
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                const int rate = 44100;
                int bytes = rate * 2 * seconds;
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(bytes + 36);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(rate);
                writer.Write(rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(bytes);
                writer.Write(new byte[bytes]);
            }
            return path;
        }

        private static string SilentMp3()
        {
            string path = Path.Combine(_directory, "silent.mp3");
            // MPEG-1 Layer III, 128 kbps, 44100 Hz, zero side information and audio data.
            var frame = new byte[417];
            frame[0] = 0xff;
            frame[1] = 0xfb;
            frame[2] = 0x90;
            using (var file = File.Create(path))
                for (int i = 0; i < 200; i++) file.Write(frame, 0, frame.Length);
            return path;
        }

        private static void WaitForMedia(Func<bool> ready, MainWindow window, string message, int milliseconds = 6000)
        {
            var watch = Stopwatch.StartNew();
            while (!ready() && watch.ElapsedMilliseconds < milliseconds)
                WaitForTask(Task.Delay(30));
            var player = Get<MediaPlayer>(window, "_mediaPlayer");
            Assert(ready(), message + " " + window.MediaStatus.Text + ", playing=" + Get<bool>(window, "_mediaPlaying") +
                ", slider=" + window.MediaPosition.Value.ToString("R") + ", player=" + player?.Position.TotalSeconds + ", duration=" + player?.NaturalDuration);
        }

        private static void AudioAuthoringAndCache()
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            var trigger = BoardElement.CreateText(30, 30);
            page.Elements.Add(trigger);
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "audio-authoring")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            var path = SilentWave("听力", 2);
            Call(window, "InsertMedia", path, null, BoardElementType.Audio);
            var audio = page.Elements.Last();
            var media = doc.Media.Find(audio.AssetId);
            Assert(audio.Type == BoardElementType.Audio && media != null && window.AudioCard.Visibility == Visibility.Visible &&
                PlaybackVisual(window, audio).Width > 0, "Inserted audio did not display.");
            history.Undo();
            Assert(doc.Media.Items.Count == 0 && page.Elements.Count == 1, "Undo left an embedded audio file.");
            history.Redo();
            window.AudioStart.Text = "1.1";
            window.AudioEnd.Text = "0.4";
            ClickInspector(window.ApplyAudioSettings);
            Assert(window.AudioSettingsError.Text.Length > 0 && audio.MediaSettings.StartMs == 0, "Reversed clip was accepted.");
            window.AudioStart.Text = "0.2";
            window.AudioEnd.Text = "1.2";
            window.AudioAuto.IsChecked = window.AudioLoop.IsChecked = window.AudioAcrossPages.IsChecked = true;
            ClickInspector(window.ApplyAudioSettings);
            Assert(audio.MediaSettings.StartMs == 200 && audio.MediaSettings.EndMs == 1200 && audio.MediaSettings.AutoPlay &&
                audio.MediaSettings.Loop && audio.MediaSettings.AcrossPages, "Audio settings did not apply.");
            string mp3 = SilentMp3();
            Call(window, "InsertMedia", mp3, audio, BoardElementType.Audio);
            Assert(doc.Media.Items.Single().ContentType == "audio/mpeg" && audio.MediaSettings.StartMs == 0, "Replace retained old audio or trim.");
            history.Undo();
            Assert(audio.AssetId == media.Id && audio.MediaSettings.StartMs == 200, "Undo replacement lost playback settings.");
            ClickInspector(window.InteractionsTab);
            ChooseBoardElement(window, trigger);
            window.InteractionActionCombo.SelectedIndex = (int)InteractionAction.PlayAudio + 1;
            Assert(window.InteractionTarget.Items.Count == 1, "Audio target list contains non-audio elements.");
            window.InteractionTarget.SelectedValue = audio.Id;
            ClickInspector(window.ApplyInteraction);
            Call(window, "SelectMany", page.Elements.ToArray(), audio.Id);
            Call(window, "CopySelectedElement");
            Call(window, "DeleteSelectedElement");
            Assert(doc.Media.Items.Count == 0, "Deleting last audio reference retained its package entry.");
            Call(window, "PasteClipboardElement");
            Assert(page.Elements[0].Interaction.TargetId == page.Elements[1].Id && page.Elements[1].MediaSettings.Loop &&
                !page.Elements[1].MediaSettings.AutoPlay && doc.Media.Items.Count == 1, "Paste lost media or link mapping.");
            history.Undo();
            history.Undo();
            Call(window, "DuplicatePage", page.Id);
            Assert(doc.Media.Items.Count == 1 && doc.Pages[1].Elements[0].Interaction.TargetId == doc.Pages[1].Elements[1].Id &&
                !ReferenceEquals(doc.Pages[1].Elements[1].MediaSettings, audio.MediaSettings), "Page duplicate shared mutable settings or lost the audio link.");
            Call(window, "DeletePage", doc.Pages[1].Id);
            File.Delete(path);
            string saved = Path.Combine(_directory, "audio.wboard");
            var store = new BoardDocumentStore();
            store.Save(saved, doc);
            WaitForRecovery(window);
            using (var recovered = Get<RecoveryStore>(window, "_recoveryStore").Open())
            using (var reopened = store.Open(saved))
            {
                var loaded = reopened.Pages[0].Elements[1];
                Assert(recovered.Media.Find(media.Id) != null && loaded.MediaSettings.EndMs == 1200 &&
                    reopened.Pages[0].Elements[0].Interaction.Action == InteractionAction.PlayAudio &&
                    store.ReadPreview(saved).FirstPage.Elements.Count == 2, "Package or recovery lost audio settings.");
                string cached;
                using (var cache = new MediaPlaybackCache())
                {
                    cached = cache.Prepare(reopened.Media.Find(media.Id));
                    Assert(cache.Prepare(reopened.Media.Find(media.Id)) == cached && new FileInfo(cached).Length == media.Length,
                        "Playback cache did not reuse the complete file.");
                }
                Assert(!File.Exists(cached), "Playback cache survived dispose.");
            }
            Call(window, "ShowMediaError", "模拟解码器不可用");
            Assert(window.MediaBar.Visibility == Visibility.Visible && window.MediaControls.Visibility == Visibility.Collapsed,
                "Decoder failure didn't show a nonblocking notice.");
            ClickInspector(window.CloseMedia);
        }

        private static void RealAudioPlayback(bool requireContinuousOutput)
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            var trigger = BoardElement.CreateText(10, 10);
            page.Elements.Add(trigger);
            var picture = AddTestPicture(doc);
            doc.Pages.Add(BoardPage.Create("第二页"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "audio-real")), () => MessageBoxResult.Cancel);
            window.MediaVolume.Value = .12;
            Call(window, "InsertMedia", SilentWave("play", 4), null, BoardElementType.Audio);
            var audio = page.Elements.Last();
            trigger.Interaction = new BoardInteraction { Action = InteractionAction.PlayAudio, TargetId = audio.Id };
            picture.Interaction = trigger.Interaction.Clone();
            window.AudioStart.Text = "0.2";
            window.AudioEnd.Text = "1.4";
            window.AudioAuto.IsChecked = window.AudioLoop.IsChecked = window.AudioAcrossPages.IsChecked = true;
            ClickInspector(window.ApplyAudioSettings);
            Call(window, "EnterTeachingMode");
            WaitForMedia(() => Get<bool>(window, "_mediaPlaying"), window, "WAV autoplay failed.");
            if (requireContinuousOutput)
                WaitForMedia(() => window.MediaPosition.Value > .8, window, "WAV autoplay did not advance.");
            var player = Get<MediaPlayer>(window, "_mediaPlayer");
            ClickInspector(window.ToggleMedia);
            Assert(!Get<bool>(window, "_mediaPlaying"), "Pause failed.");
            window.MediaVolume.Value = .23;
            window.MediaPosition.Value = 1.2;
            Assert(Math.Abs(player.Volume - .23) < .01 && Math.Abs(player.Position.TotalSeconds - 1.2) < .1,
                "Volume or seeking was not sent to the decoder.");
            ClickInspector(window.ToggleMedia);
            if (!requireContinuousOutput) Call(window, "MediaPlayer_Ended", player, EventArgs.Empty);
            WaitForMedia(() => window.MediaPosition.Value < .7 && Get<bool>(window, "_mediaPlaying"), window, "Loop did not seek to clip start.");
            Call(window, "NavigateTeachingPage", 1);
            Assert(Get<MediaPlayer>(window, "_mediaPlayer") == player && Get<bool>(window, "_mediaPlaying"), "Cross-page playback stopped.");
            ClickInspector(window.StopMedia);
            Assert(!Get<bool>(window, "_mediaPlaying") && Math.Abs(window.MediaPosition.Value - .2) < .001 && Math.Abs(player.Position.TotalSeconds - .2) < .08, "Stop did not reset to trim point. Slider=" + window.MediaPosition.Value.ToString("R") + ", player=" + player.Position.TotalSeconds);
            ClickInspector(window.CloseMedia);
            Call(window, "NavigateTeachingPage", -1);
            ClickInspector(window.CloseMedia);
            Call(window, "TriggerPlaybackLink", trigger.Id);
            WaitForMedia(() => Get<bool>(window, "_mediaPlaying"), window, "Text link did not play audio.");
            ClickInspector(window.CloseMedia);
            Call(window, "TriggerPlaybackLink", picture.Id);
            WaitForMedia(() => Get<bool>(window, "_mediaPlaying"), window, "Image link did not play audio.");
            Assert(Get<string>(window, "_playingId") == audio.Id && Math.Abs(window.MediaPosition.Minimum - .2) < .001 &&
                Math.Abs(window.MediaPosition.Maximum - 1.4) < .001, "Image played wrong object or clip.");
            Call(window, "ExitTeachingMode");
            Assert(Get<MediaPlayer>(window, "_mediaPlayer") == null, "Teaching exit did not close the decoder.");
            Call(window, "InsertMedia", SilentMp3(), audio, BoardElementType.Audio);
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Call(window, "TriggerPlaybackLink", audio.Id);
            WaitForMedia(() => Get<bool>(window, "_mediaPlaying"), window, "MP3 did not open for preview.");
            if (requireContinuousOutput)
                WaitForMedia(() => window.MediaPosition.Value > .6, window, "MP3 preview did not advance.");
            Call(window, "NavigateTeachingPage", 1);
            Assert(Get<MediaPlayer>(window, "_mediaPlayer") == null, "Ordinary audio continued across pages.");
            Call(window, "ExitTeachingMode");
            string broken = Path.Combine(_directory, "损坏.wav");
            File.WriteAllText(broken, "invalid audio");
            Call(window, "InsertMedia", broken, audio, BoardElementType.Audio);
            Call(window, "EnterTeachingMode");
            Call(window, "TriggerPlaybackLink", audio.Id);
            WaitForMedia(() => window.MediaBar.Visibility == Visibility.Visible && Get<string>(window, "_playingId") == null,
                window, "Decoder failure did not reach the user.", 15000);
            Call(window, "NavigateTeachingPage", 1);
            Assert(Get<string>(window, "_activePageId") == doc.Pages.Last().Id, "Bad media prevented teaching.");
            Call(window, "ExitTeachingMode");
        }
    }
}

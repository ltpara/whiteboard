using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static byte[] GifSample(int loops = 0, int disposal = 2, bool transparent = false)
        {
            // Two red pixels, then a blue patch on the right, followed by a transparent patch on the left.
            var data = Convert.FromBase64String("R0lGODlhAgABAIAAAP8AAAAA/yH/C05FVFNDQVBFMi4wAwEAAAAh+QQECgAAACwAAAAAAgABAAACAgQKACH5BAgPAAAALAEAAAABAAEAAAICTAEAOw==");
            data[35] = (byte)loops;
            if (transparent) { data[41] = 5; data[44] = 1; }
            data[64] = (byte)(disposal << 2);
            var last = new byte[] { 0x21, 0xf9, 4, 5, 12, 0, 1, 0, 0x2c, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x4c, 1, 0, 0x3b };
            return data.Take(data.Length - 1).Concat(last).ToArray();
        }

        private static int[] GifPixels(BitmapSource image)
        {
            var values = new int[2];
            image.CopyPixels(values, 8, 0);
            return values;
        }

        private static void AnimatedGifFramesAndLifecycle()
        {
            const int red = unchecked((int)0xffff0000), blue = unchecked((int)0xff0000ff);
            using (var animation = GifPlayer.Open(GifSample(1, 3), 2))
            {
                animation.Advance(99);
                Assert(GifPixels(animation.Image).SequenceEqual(new[] { red, red }), "GIF frame ended early.");
                animation.Advance(1);
                Assert(GifPixels(animation.Image).SequenceEqual(new[] { red, blue }), "Patch replaced the wrong GIF pixels.");
                animation.Advance(150);
                Assert(GifPixels(animation.Image).SequenceEqual(new[] { red, red }), "Restore-previous or transparency failed.");
                animation.Advance(120);
                Assert(!animation.Finished, "Finite loop ended before its repeat.");
                animation.Advance(370);
                Assert(animation.Finished, "Finite GIF did not stop after repeating.");
            }
            using (var animation = GifPlayer.Open(GifSample(0, 2, true), 2))
            {
                animation.Advance(250);
                Assert(GifPixels(animation.Image).SequenceEqual(new[] { red, 0 }), "GIF background disposal failed.");
                animation.Advance(120);
                Assert(!animation.Finished && GifPixels(animation.Image)[1] == red, "Infinite GIF did not restart.");
            }
            using (var keyed = GifPlayer.Open(GifSample(), 2, System.Windows.Media.Colors.Red))
            {
                keyed.Advance(100);
                Assert(GifPixels(keyed.Image).SequenceEqual(new[] { 0, blue }), "GIF lost color key on frame change.");
            }
            bool rejected = false;
            try { using (GifPlayer.Open(GifSample(), 1)) { } }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "GIF ignored canvas budget.");
            var doc = BoardDocument.CreateNew();
            var asset = new BoardAsset { Id = "gif", FileName = "两点.gif", ContentType = "image/gif", Data = GifSample() };
            doc.Assets.Add(asset);
            var picture = BoardElement.CreateImage(asset.Id, 10, 10, 200, 100);
            var copy = BoardElement.CreateImage(asset.Id, 250, 10, 200, 100);
            var toggle = BoardElement.CreateText(40, 150);
            toggle.Interaction = new BoardInteraction { Action = InteractionAction.Toggle, TargetId = picture.Id };
            picture.InitiallyHidden = copy.InitiallyHidden = true;
            doc.Pages[0].Elements.AddRange(new[] { picture, copy, toggle });
            doc.Pages.Add(BoardPage.Create("静态页"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "gif")), () => MessageBoxResult.Cancel);
            var players = Get<Dictionary<string, GifPlayer>>(window, "_gifs");
            var timer = Get<DispatcherTimer>(window, "_gifTimer");
            Assert(players.Count == 0 && !timer.IsEnabled, "Preparation started a GIF timer.");
            Call(window, "EnterTeachingMode");
            var player = players.Values.Single();
            Assert(player != null && !timer.IsEnabled, "Hidden copies played or did not share a decoder.");
            Call(window, "TriggerPlaybackLink", toggle.Id);
            Assert(timer.IsEnabled, "Showing GIF did not start playback.");
            WaitForMedia(() => GifPixels(player.Image)[1] == blue, window, "Dispatcher did not animate visible GIF.");
            Call(window, "RenderCanvas");
            Assert(ReferenceEquals(player, players.Values.Single()) && ((Image)((Border)PlaybackVisual(window, picture)).Child).Source == player.Image,
                "Redraw lost GIF progress.");
            Call(window, "TriggerPlaybackLink", toggle.Id);
            Assert(!timer.IsEnabled, "Hiding all copies left the timer running.");
            Call(window, "TriggerPlaybackLink", toggle.Id);
            Call(window, "NavigateTeachingPage", 1);
            Assert(players.Count == 0 && !timer.IsEnabled, "Page change retained the GIF timer or decoder.");
            Call(window, "NavigateTeachingPage", -1);
            Assert(timer.IsEnabled && !ReferenceEquals(player, players.Values.Single()), "Returning did not restart the visible GIF.");
            Call(window, "ExitTeachingMode");
            Assert(!timer.IsEnabled && players.Count == 0, "Teaching exit kept GIF resources alive.");
            picture.InitiallyHidden = false;
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Assert(timer.IsEnabled, "Read-only preview did not play GIF.");
            Call(window, "ExitTeachingMode");
            Assert(!timer.IsEnabled && players.Count == 0, "Preview exit did not release GIF resources.");
        }
    }
}

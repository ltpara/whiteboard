using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.App;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void ProtractorAndCompassToolsWork()
        {
            var document = BoardDocument.CreateNew("量角器与圆规");
            BoardPage page = document.Pages[0];
            var main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "instruments")),
                () => MessageBoxResult.Cancel);
            var canvas = Get<Canvas>(main, "BoardCanvas");

            Get<Button>(main, "AddProtractorButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ProtractorOverlayControl protractor = canvas.Children.OfType<ProtractorOverlayControl>().Single();
            Assert(protractor.IsInteractive, "The protractor overlay was not interactive when inserted.");
            protractor.MoveBy(new Vector(24, 16));
            protractor.RotateBy(31);
            foreach (double angle in new[] { 0, 17, 45, 90, 137, 180 })
                Assert(Math.Abs(protractor.MeasureDegreeAt(protractor.GetBoardPointAtDegree(angle)) - angle) < .001,
                    "The protractor scale did not report the aligned angle " + angle + " degrees.");

            Get<Button>(main, "AddCompassButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CompassOverlayControl compass = canvas.Children.OfType<CompassOverlayControl>().Single();
            Slider radiusSlider = LogicalDescendants(compass).OfType<Slider>().Single();
            radiusSlider.Value = 72;
            Assert(Math.Abs(compass.Radius - 72) < .001, "The compass radius control did not update its preview.");
            Button drawCircle = LogicalDescendants(compass).OfType<Button>()
                .Single(button => (string)button.Content == "画圆");
            drawCircle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            BoardElement circle = page.Elements.Single(item => item.Type == BoardElementType.Ellipse);
            Assert(Math.Abs(circle.Width - 144) < .001 && Math.Abs(circle.Height - 144) < .001 &&
                Math.Abs(circle.Left + circle.Width / 2 - compass.BoardCenter.X) < .001,
                "The compass did not create a circle at its pivot using the selected radius.");

            compass.BeginArc(20);
            compass.UpdateArc(115);
            compass.EndArc();
            compass.BeginArc(140);
            compass.UpdateArc(20);
            compass.EndArc();
            var arcs = page.Elements.Where(item => item.Type == BoardElementType.Vector).ToList();
            Assert(arcs.Count == 2 && arcs.All(arc => arc.Vector.Kind == VectorKind.FreeCurve &&
                arc.Vector.IsOpen && arc.Vector.Points.Count >= 30),
                "The compass did not create editable open paths for clockwise and counterclockwise arcs.");
            foreach (BoardElement arc in arcs)
                foreach (MotionPoint point in arc.Vector.Points)
                {
                    double x = arc.Left + point.X * arc.Width;
                    double y = arc.Top + point.Y * arc.Height;
                    Assert(Math.Abs(Math.Sqrt(Math.Pow(x - compass.BoardCenter.X, 2) +
                        Math.Pow(y - compass.BoardCenter.Y, 2)) - compass.Radius) < .01,
                        "A compass arc point did not remain on the selected circle.");
                }

            CommandHistory history = Get<CommandHistory>(main, "_history");
            history.Undo();
            Assert(page.Elements.Count == 2, "The counterclockwise compass arc was not undoable.");
            history.Redo();
            Assert(page.Elements.Count == 3 && canvas.Children.OfType<CompassOverlayControl>().Count() == 1 &&
                canvas.Children.OfType<ProtractorOverlayControl>().Count() == 1,
                "Compass output or instrument overlays were lost during history redraw.");

            string path = Path.Combine(_directory, "instrument-drawings.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.Pages[0].Elements.Count == 3 &&
                    reopened.Pages[0].Elements.Count(item => item.Type == BoardElementType.Ellipse) == 1 &&
                    reopened.Pages[0].Elements.Count(item => item.Type == BoardElementType.Vector &&
                        item.Vector.Kind == VectorKind.FreeCurve) == 2,
                    "Compass circle and arcs did not survive document save/reopen.");

            Call(main, "Protractor_CloseRequested", protractor, EventArgs.Empty);
            Call(main, "Compass_CloseRequested", compass, EventArgs.Empty);
            Assert(!canvas.Children.OfType<ProtractorOverlayControl>().Any() &&
                !canvas.Children.OfType<CompassOverlayControl>().Any(),
                "Closing the math instruments did not remove their temporary overlays.");
        }
    }
}

using System;
using System.IO;
using System.Linq;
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
        private static void PhysicsDiagramTemplatesAreEditableAndRenderable()
        {
            Assert(ScienceDiagramCatalog.Categories.SequenceEqual(new[]
                { "电路元件", "光学演示", "力学示意", "实验器材" }),
                "The diagram catalog did not provide all planned science categories.");
            Assert(ScienceDiagramCatalog.Categories.SelectMany(ScienceDiagramCatalog.InCategory).Count() == 15,
                "The diagram catalog did not provide the expected starter templates.");

            foreach (ScienceDiagram diagram in ScienceDiagramCatalog.Categories
                .SelectMany(ScienceDiagramCatalog.InCategory))
            {
                foreach (Tuple<double, double> canvas in new[]
                    { Tuple.Create(960d, 540d), Tuple.Create(320d, 240d) })
                {
                    var elements = ScienceDiagramBuilder.Create(diagram.Id, canvas.Item1, canvas.Item2);
                    Assert(elements.Count >= 4 && elements.Select(element => element.Id).Distinct().Count() == elements.Count &&
                        elements.All(element => element.GroupId == elements[0].GroupId) &&
                        elements.Select(element => element.GroupId).Distinct().Count() == 1,
                        "The " + diagram.Id + " diagram did not produce a unique, grouped set of editable board objects. " +
                        "Object count: " + elements.Count + ". Group IDs: " +
                        string.Join(",", elements.Select(element => element.GroupId ?? "(none)").Distinct()));
                    Assert(elements.All(element => element.Left >= -0.01 && element.Top >= -0.01 &&
                        element.Left + element.Width <= canvas.Item1 + 0.01 &&
                        element.Top + element.Height <= canvas.Item2 + 0.01),
                        "A science diagram exceeded its available canvas at " + canvas.Item1 + " x " + canvas.Item2 + ".");

                    using (BoardDocument document = BoardDocument.CreateNew(diagram.Name))
                    {
                        document.CanvasWidth = canvas.Item1;
                        document.CanvasHeight = canvas.Item2;
                        document.Pages[0].Elements.AddRange(elements);
                        document.Validate();
                        BitmapSource thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(document,
                            document.Pages[0], 480, 270);
                        byte[] pixels = CopyPixels(thumbnail);
                        Assert(pixels.Any(value => value != pixels[0]),
                            "A science diagram did not render into a courseware thumbnail.");
                    }
                }
            }

            var ungrouped = ScienceDiagramBuilder.Create("series-circuit", 960, 540, false);
            Assert(ungrouped.All(element => element.GroupId == null),
                "Disabling diagram grouping did not create individually selectable board objects.");

            BoardDocument documentForInsertion = BoardDocument.CreateNew("物理图示");
            MainWindow main = CreateWindow(documentForInsertion,
                new RecoveryStore(Path.Combine(_directory, "physics-diagrams")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");
            byte[] blankCanvas = ExportPixels(main);
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<ScienceDiagramWindow>().LastOrDefault();
                Assert(dialog != null && dialog.CategoryList.Items.Count == 4,
                    "The science diagram picker did not show all categories.");
                dialog.CategoryList.SelectedItem = "电路元件";
                dialog.DiagramList.SelectedItem = ScienceDiagramCatalog.Find("series-circuit");
                Assert(dialog.InsertButton.IsEnabled,
                    "Selecting a science diagram did not enable insertion.");
                dialog.InsertButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "ShowScienceDiagrams_Click", main.FindName("ShowScienceDiagramsButton"), new RoutedEventArgs());
            BoardPage page = documentForInsertion.Pages[0];
            Assert(page.Elements.Count >= 12 && page.Elements.All(element =>
                element.GroupId == page.Elements[0].GroupId),
                "Inserting a circuit diagram did not add a grouped, editable set of board objects.");
            Assert(!ExportPixels(main).SequenceEqual(blankCanvas),
                "Inserting a science diagram did not update the visible canvas.");
            history.Undo();
            Assert(page.Elements.Count == 0, "Undo did not remove all objects in an inserted science diagram.");
            history.Redo();
            Assert(page.Elements.Count >= 12, "Redo did not restore all objects in an inserted science diagram.");

            string path = Path.Combine(_directory, "physics-diagram.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, documentForInsertion);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.Pages[0].Elements.Count == page.Elements.Count &&
                    reopened.Pages[0].Elements.Any(element => element.Type == BoardElementType.Arrow) &&
                    reopened.Pages[0].Elements.Any(element => element.Type == BoardElementType.Vector) &&
                    reopened.Pages[0].Elements.Select(element => element.GroupId).Distinct().Count() == 1,
                    "A science diagram did not preserve its editable board object types after reopening.");
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;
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
        private static void ScienceToolsExposePeriodicTableAndEditableEquations()
        {
            Assert(PeriodicTableStore.All.Count == 118 && PeriodicTableStore.Find("Fe")?.AtomicNumber == 26 &&
                PeriodicTableStore.Find("Og")?.Name == "Oganesson" && PeriodicTableStore.Find("Uue") == null,
                "The offline periodic table did not provide exactly the 118 currently recognized elements.");
            using (Stream resource = typeof(PeriodicTableStore).Assembly
                .GetManifestResourceStream("Whiteboard.App.Data.PeriodicTableSources.zip"))
            using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
            {
                ZipArchiveEntry license = archive.GetEntry("LICENSE.txt");
                Assert(archive.GetEntry("elements.json") != null && license != null &&
                    archive.GetEntry("SOURCE.txt") != null,
                    "The periodic table data archive omitted its contents or source record.");
                using (var reader = new StreamReader(license.Open()))
                    Assert(reader.ReadToEnd().Contains("MIT License"),
                        "The periodic table data archive omitted the MIT license text.");
            }

            BoardDocument document = BoardDocument.CreateNew("化学工具");
            BoardPage page = document.Pages[0];
            MainWindow main = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "science-tools")),
                () => MessageBoxResult.Cancel);

            Call(main, "ShowPeriodicTable_Click", main.FindName("ShowPeriodicTableButton"), new RoutedEventArgs());
            PeriodicTableWindow table = Application.Current.Windows.OfType<PeriodicTableWindow>().LastOrDefault();
            Assert(table?.IsVisible == true && table.ElementTiles.Count == 118 &&
                table.ElementTiles.Select(tile => Tuple.Create(tile.Left, tile.Top)).Distinct().Count() == 118,
                "The interactive periodic table did not arrange 118 distinct element tiles.");
            Call(main, "ShowPeriodicTable_Click", main.FindName("ShowPeriodicTableButton"), new RoutedEventArgs());
            Assert(Application.Current.Windows.OfType<PeriodicTableWindow>().Count(window => window.IsVisible) == 1,
                "Repeatedly opening the periodic table created duplicate windows.");
            table.SearchTextBox.Text = "Fe";
            Call(table, "Search_Click", table.SearchButton, new RoutedEventArgs());
            Assert(table.SymbolText.Text == "Fe" && table.NameText.Text == "Iron" &&
                table.AtomicNumberText.Text == "原子序数 26" && table.PositionText.Text.Contains("第 4 周期") &&
                table.ElectronConfigurationText.Text.Length > 0,
                "Selecting an element did not show its atomic properties and electron configuration.");
            table.Close();

            byte[] blankPixels = ExportPixels(main);
            byte[] blankThumbnail = CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540));
            CommandHistory history = Get<CommandHistory>(main, "_history");
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var editor = Application.Current.Windows.OfType<ChemicalEquationEditorWindow>().LastOrDefault();
                Assert(editor != null && editor.InsertEquationButton.IsEnabled,
                    "The chemical equation editor did not validate its starter equation.");
                editor.EquationTextBox.Text = "2H2 + O2 -> 2H2O";
                Assert(editor.PreviewText.Text == "2H₂ + O₂ → 2H₂O",
                    "The chemical equation preview did not render stoichiometric coefficients and subscripts.");
                editor.InsertEquationButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "AddChemicalEquation_Click", main.FindName("AddChemicalEquationButton"), new RoutedEventArgs());

            BoardElement equation = page.Elements.Single();
            Assert(equation.Type == BoardElementType.Text && equation.Content == "2H2 + O2 → 2H2O" &&
                equation.RichText.PlainText == equation.Content &&
                equation.RichText.Paragraphs[0].Runs.Any(run => run.Text == "2" && run.Script == BoardTextScript.Subscript) &&
                equation.RichText.Paragraphs[0].Runs.Any(run => run.Text == "2H" && run.Script == BoardTextScript.Normal),
                "The chemical equation was not inserted as a selectable, editable text object with rich-text subscripts.");
            Assert(!ExportPixels(main).SequenceEqual(blankPixels) &&
                !CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540))
                    .SequenceEqual(blankThumbnail),
                "The chemical equation did not appear in page rendering and thumbnails.");

            string path = Path.Combine(_directory, "chemical-equation.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                    reopened.Pages[0].Elements[0].RichText.Paragraphs[0].Runs
                        .Any(run => run.Script == BoardTextScript.Subscript),
                    "Chemical equation subscripts did not survive saving and reopening.");

            history.Undo();
            Assert(page.Elements.Count == 0, "Undo did not remove the inserted chemical equation.");
            history.Redo();
            Assert(page.Elements.Count == 1, "Redo did not restore the inserted chemical equation.");
        }
    }
}

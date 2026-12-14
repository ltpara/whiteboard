using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;
using IoPath = System.IO.Path;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void GeographyMapsAndGlobesAreInteractiveAndEditable()
        {
            Assert(GeographyMapStore.All.Count == 177 && GeographyMapStore.Find("CHN")?.ChineseName == "中华人民共和国" &&
                GeographyMapStore.Find("USA")?.EnglishName == "United States of America" &&
                GeographyMapStore.Search("jpn").Single().ChineseName == "日本" &&
                GeographyMapStore.Search("没有这个国家").Count == 0,
                "The offline geography data did not load country names and codes or support searches.");
            using (Stream resource = typeof(GeographyMapStore).Assembly
                .GetManifestResourceStream("Whiteboard.App.Data.GeographySources.zip"))
            using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
            {
                Assert(archive.GetEntry("countries.json") != null && archive.GetEntry("SOURCE.txt") != null,
                    "The geography archive omitted its data or source record.");
                using (var reader = new StreamReader(archive.GetEntry("SOURCE.txt").Open()))
                {
                    string source = reader.ReadToEnd();
                    Assert(source.Contains("ca96624a56bd078437bca8184e78163e5039ad19") &&
                        source.Contains("public domain"),
                        "The geography archive did not record a pinned public-domain source.");
                }
            }

            Rect mapBounds = new Rect(0, 0, 640, 320);
            Rect globeBounds = new Rect(170, 10, 300, 300);
            foreach (MapCountry country in GeographyMapStore.All)
            {
                Geometry mapGeometry = GeographyProjection.CountryGeometry(country,
                    GeographyView.WorldMap, 0, mapBounds);
                Assert(mapGeometry is GeometryGroup mapGroup && mapGroup.Children.Count > 0,
                    "A country did not render on the offline world map: " + country.Code + ".");
                GeographyProjection.CountryGeometry(country, GeographyView.Globe, 0, globeBounds);
                GeographyProjection.CountryGeometry(country, GeographyView.Globe, 120, globeBounds);
            }

            GeographyWindow geography = new GeographyWindow();
            try
            {
                Assert(geography.CountryNameText.Text == "中华人民共和国" &&
                    geography.MapCanvas.Children.OfType<System.Windows.Shapes.Path>().Count() == 178,
                    "The geography window did not initially show the selected country and world map.");
                geography.SearchTextBox.Text = "USA";
                Call(geography, "Search_Click", geography.SearchTextBox, new RoutedEventArgs());
                Assert(geography.SelectedCountryCode == "USA" &&
                    geography.CountryNameText.Text == GeographyMapStore.Find("USA").ChineseName,
                    "Searching for a country code did not select and display the matching country.");
                geography.ViewComboBox.SelectedIndex = 1;
                geography.RotationSlider.Value = 120;
                Assert(geography.SelectedView == GeographyView.Globe && geography.RotationSlider.IsEnabled &&
                    Math.Abs(geography.CentralLongitude - 120) < .01 &&
                    geography.MapCanvas.Clip is EllipseGeometry &&
                    geography.MapCanvas.Children.OfType<System.Windows.Shapes.Path>().Count() == 178,
                    "The interactive globe did not rotate, clip its outlines, or retain country selection.");
            }
            finally
            {
                geography.Close();
            }

            foreach (Tuple<GeographyView, double, double, double> scenario in new[]
                {
                    Tuple.Create(GeographyView.WorldMap, 0d, 960d, 540d),
                    Tuple.Create(GeographyView.WorldMap, 0d, 320d, 240d),
                    Tuple.Create(GeographyView.Globe, 0d, 960d, 540d),
                    Tuple.Create(GeographyView.Globe, 120d, 320d, 240d)
                })
            {
                var elements = GeographyProjection.CreateElements(GeographyMapStore.All,
                    scenario.Item1, scenario.Item2, scenario.Item3, scenario.Item4);
                BoardElement outOfBounds = elements.FirstOrDefault(element => element.Left < -0.01 ||
                    element.Top < -0.01 || element.Left + element.Width > scenario.Item3 + .01 ||
                    element.Top + element.Height > scenario.Item4 + .01);
                Assert(elements.Count > 100 && outOfBounds == null,
                    "The " + scenario.Item1 + " view at " + scenario.Item3 + " x " + scenario.Item4 +
                    " omitted country boundaries or exceeded the canvas. Object count: " + elements.Count +
                    ". Out-of-bounds object: " + (outOfBounds == null ? "none" : outOfBounds.Type + " " +
                        outOfBounds.Left + "," + outOfBounds.Top + " " + outOfBounds.Width + "x" + outOfBounds.Height));
                Assert(elements.Count(element => element.Type == BoardElementType.Vector &&
                    !string.IsNullOrEmpty(element.GroupId)) > 60,
                    "Country paths were not represented as country-selectable vector objects.");
                using (BoardDocument rendered = BoardDocument.CreateNew("地图预览"))
                {
                    rendered.CanvasWidth = scenario.Item3;
                    rendered.CanvasHeight = scenario.Item4;
                    rendered.Pages[0].Elements.AddRange(elements);
                    rendered.Validate();
                    var thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(rendered,
                        rendered.Pages[0], 480, 270);
                    byte[] pixels = CopyPixels(thumbnail);
                    Assert(pixels.Length > 0 && pixels.Any(value => value != pixels[0]),
                        "An inserted geography view did not render to a non-empty thumbnail.");
                }
            }

            BoardDocument document = BoardDocument.CreateNew("地理课件");
            MainWindow main = CreateWindow(document,
                new RecoveryStore(IoPath.Combine(_directory, "geography")),
                () => MessageBoxResult.Cancel);
            Assert(!Get<bool>(main, "_isTeachingMode") && !Get<bool>(main, "_isPreviewMode"),
                "The geography insertion test started in a non-editing mode.");
            byte[] blankCanvas = ExportPixels(main);
            CommandHistory history = Get<CommandHistory>(main, "_history");
            var globeElements = GeographyProjection.CreateElements(GeographyMapStore.All,
                GeographyView.Globe, 45, document.CanvasWidth, document.CanvasHeight);
            Call(main, "AddSubjectToolElements", globeElements, "插入地球仪");
            BoardPage page = document.Pages[0];
            Assert(page.Elements.Count > 100 && page.Elements.Any(element => element.Type == BoardElementType.Ellipse) &&
                page.Elements.Any(element => element.Type == BoardElementType.Vector) &&
                !ExportPixels(main).SequenceEqual(blankCanvas),
                "Inserting the globe did not add editable country vectors and update the canvas. " +
                "Count " + page.Elements.Count + ", types " + string.Join(",", page.Elements
                    .GroupBy(element => element.Type).Select(group => group.Key + ":" + group.Count())) +
                ", pixels changed " + !ExportPixels(main).SequenceEqual(blankCanvas));
            history.Undo();
            Assert(page.Elements.Count == 0, "Undo did not remove the inserted geography view.");
            history.Redo();
            Assert(page.Elements.Count > 177, "Redo did not restore the inserted geography view.");

            string path = IoPath.Combine(_directory, "geography.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.Pages[0].Elements.Count == page.Elements.Count &&
                    !page.Elements.Select(element => element.Id).Except(
                        reopened.Pages[0].Elements.Select(element => element.Id), StringComparer.Ordinal).Any() &&
                    GeographyMapStore.All.Count(country => reopened.Pages[0].Elements.Any(element =>
                        element.GroupId == country.Code)) > 60,
                    "Country grouping or globe paths did not survive saving and reopening.");
        }
    }
}

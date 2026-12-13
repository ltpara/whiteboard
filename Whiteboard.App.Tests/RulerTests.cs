using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void RulersMoveRotateAndSnapDrawing()
        {
            var document = BoardDocument.CreateNew("尺规工具");
            BoardPage page = document.Pages[0];
            var main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "rulers")),
                () => MessageBoxResult.Cancel);
            var canvas = Get<Canvas>(main, "BoardCanvas");

            Get<Button>(main, "AddStraightRulerButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.UpdateLayout();
            RulerOverlayControl ruler = canvas.Children.OfType<RulerOverlayControl>().Single();
            Assert(!ruler.IsTriangle && ruler.EdgeCount == 2 && ruler.IsHitTestVisible,
                "The straight ruler was not inserted as an interactive temporary overlay.");
            Point original = ruler.GetBoardEdgePoint(0, .4);
            ruler.MoveBy(new Vector(16, 12));
            ruler.RotateBy(30);
            Point moved = ruler.GetBoardEdgePoint(0, .4);
            Assert((moved - original).Length > 20 && Math.Abs(ruler.RotationDegrees - 30) < .001,
                "The ruler could not be moved and rotated. Delta=" + (moved - original).Length + ", angle=" + ruler.RotationDegrees + ", original=" + original + ", moved=" + moved + ".");

            Point edgeStart = ruler.GetBoardEdgePoint(0, .15);
            Point edgeEnd = ruler.GetBoardEdgePoint(0, .85);
            Vector direction = edgeEnd - edgeStart;
            Vector normal = new Vector(-direction.Y, direction.X);
            normal.Normalize();
            Point draggedStart = edgeStart + normal * 7;
            Point draggedEnd = edgeEnd + normal * 11;
            Assert(ruler.TryProjectNearestEdge(draggedStart, 18, out int nearestEdge, out Point projected) &&
                nearestEdge == 0 && (projected - edgeStart).Length < 0.01,
                "The ruler edge did not provide stable point snapping.");
            Point lowerStart = ruler.GetBoardEdgePoint(1, .2);
            Point lowerEnd = ruler.GetBoardEdgePoint(1, .8);
            Vector lowerDirection = lowerEnd - lowerStart;
            Vector lowerNormal = new Vector(-lowerDirection.Y, lowerDirection.X);
            lowerNormal.Normalize();
            Assert(ruler.TryProjectNearestEdge(lowerStart + lowerDirection * .5 + lowerNormal * 6, 18,
                out int lowerEdge, out _) && lowerEdge == 1,
                "The second straightedge edge did not snap independently.");

            Type toolType = typeof(MainWindow).GetNestedType("BoardTool", System.Reflection.BindingFlags.NonPublic);
            Call(main, "SetActiveTool", Enum.Parse(toolType, "Line"));
            Assert(!ruler.IsHitTestVisible, "The ruler intercepted pointer input while a drawing tool was active.");
            Call(main, "StartLineGesture", draggedStart, false);
            Call(main, "UpdateLineGesture", draggedEnd);
            Call(main, "FinishLineGesture");
            BoardElement drawnLine = page.Elements.Single(item => item.Type == BoardElementType.Line);
            Point lineStart = new Point(drawnLine.Left + drawnLine.Width * drawnLine.LineStartX,
                drawnLine.Top + drawnLine.Height * drawnLine.LineStartY);
            Point lineEnd = new Point(drawnLine.Left + drawnLine.Width * drawnLine.LineEndX,
                drawnLine.Top + drawnLine.Height * drawnLine.LineEndY);
            Assert((ruler.ProjectToEdge(0, lineStart) - lineStart).Length < 0.01 &&
                (ruler.ProjectToEdge(0, lineEnd) - lineEnd).Length < 0.01,
                "A straight line drawn near the ruler did not follow its edge.");

            Call(main, "SetActiveTool", Enum.Parse(toolType, "Pen"));
            Point penStart = ruler.GetBoardEdgePoint(0, .25) + normal * 6;
            Point penEnd = ruler.GetBoardEdgePoint(0, .75) + normal * 9;
            Call(main, "StartInputGesture", penStart, false);
            Call(main, "ProcessInputPoint", penEnd);
            Call(main, "FinishInputGesture");
            BoardStroke snappedStroke = page.Strokes.Single();
            Assert(snappedStroke.Points.Count >= 2 && snappedStroke.Points.All(point =>
            {
                Point value = new Point(point.X, point.Y);
                return (ruler.ProjectToEdge(0, value) - value).Length < 0.01;
            }), "A pen stroke near the ruler edge was not constrained to a straight path.");

            CommandHistory history = Get<CommandHistory>(main, "_history");
            history.Undo();
            Assert(page.Strokes.Count == 0, "Ruler-snapped pen strokes were not undoable.");
            history.Redo();
            Assert(page.Strokes.Count == 1, "Ruler-snapped pen strokes were not redoable.");

            Call(main, "Ruler_CloseRequested", ruler, EventArgs.Empty);
            Assert(canvas.Children.OfType<RulerOverlayControl>().Count() == 0,
                "Closing a ruler did not remove its temporary overlay.");
            Get<Button>(main, "AddTriangleRulerButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RulerOverlayControl triangle = canvas.Children.OfType<RulerOverlayControl>().Single(item => item.IsTriangle);
            Assert(triangle.EdgeCount == 3, "The 45-degree set square did not expose all three drawing edges.");
            for (int edge = 0; edge < triangle.EdgeCount; edge++)
            {
                Point edgeA = triangle.GetBoardEdgePoint(edge, .2);
                Point edgeB = triangle.GetBoardEdgePoint(edge, .8);
                Vector edgeDirection = edgeB - edgeA;
                Vector edgeNormal = new Vector(-edgeDirection.Y, edgeDirection.X);
                edgeNormal.Normalize();
                Assert(triangle.TryProjectNearestEdge(edgeA + edgeDirection * .5 + edgeNormal * 5, 12,
                    out int projectedEdge, out _) && projectedEdge == edge,
                    "A set-square edge did not expose a stable snap target: " + edge);
            }
            triangle.MoveBy(new Vector(80, 40));
            triangle.RotateBy(17);
            Point triangleStart = triangle.GetBoardEdgePoint(2, .2);
            Point triangleEnd = triangle.GetBoardEdgePoint(2, .8);
            Vector triangleDirection = triangleEnd - triangleStart;
            Vector triangleNormal = new Vector(-triangleDirection.Y, triangleDirection.X);
            triangleNormal.Normalize();
            Call(main, "SetActiveTool", Enum.Parse(toolType, "Line"));
            Call(main, "StartLineGesture", triangleStart + triangleNormal * 8, false);
            Call(main, "UpdateLineGesture", triangleEnd + triangleNormal * 9);
            Call(main, "FinishLineGesture");
            Assert(page.Elements.Count == 2 && canvas.Children.OfType<RulerOverlayControl>().Count() == 1,
                "The temporary set square was saved as content or did not survive canvas redraw.");
            BoardElement triangleLine = page.Elements.Last();
            Point triangleLineStart = new Point(triangleLine.Left + triangleLine.Width * triangleLine.LineStartX,
                triangleLine.Top + triangleLine.Height * triangleLine.LineStartY);
            Point triangleLineEnd = new Point(triangleLine.Left + triangleLine.Width * triangleLine.LineEndX,
                triangleLine.Top + triangleLine.Height * triangleLine.LineEndY);
            Assert((triangle.ProjectToEdge(2, triangleLineStart) - triangleLineStart).Length < 0.01 &&
                (triangle.ProjectToEdge(2, triangleLineEnd) - triangleLineEnd).Length < 0.01,
                "The set-square hypotenuse did not constrain a drawn line.");

            history.Undo();
            Assert(page.Elements.Count == 1, "Set-square edge drawing was not undoable.");
            history.Redo();
            Assert(page.Elements.Count == 2, "Set-square edge drawing was not redoable.");
            string path = Path.Combine(_directory, "ruler-drawing.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.Pages[0].Elements.Count == 2 &&
                    reopened.Pages[0].Strokes.Single().Points.Count >= 2,
                    "Ruler-guided line and pen drawings did not survive saving and reopening.");
        }
    }
}

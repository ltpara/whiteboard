using System.Collections.Generic;
using System.Linq;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class ChemicalEquationBuilder
    {
        public static BoardElement Create(ChemicalEquationExpression expression, double left, double top,
            double availableWidth)
        {
            var element = BoardElement.CreateText(left, top);
            element.Content = expression.Text;
            element.Width = System.Math.Min(availableWidth, System.Math.Max(260, expression.Text.Length * 27));
            element.Height = 82;
            element.FontFamily = "Arial";
            element.FontSize = 34;
            element.TextColor = "#FF202733";
            element.TextVerticalAlignment = BoardTextVerticalAlignment.Center;
            element.RichText = new BoardRichText
            {
                Paragraphs = new List<BoardTextParagraph>
                {
                    new BoardTextParagraph
                    {
                        Alignment = BoardTextAlignment.Center,
                        Runs = expression.Segments.Select(segment => new BoardTextRun
                        {
                            Text = segment.Text,
                            FontFamily = "Arial",
                            FontSize = 34,
                            Color = "#FF202733",
                            Script = segment.Script
                        }).ToList()
                    }
                }
            };
            return element;
        }
    }
}

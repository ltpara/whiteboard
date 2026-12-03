using System;
using System.Collections.Generic;
using System.Linq;

namespace Whiteboard.Core.Models
{
    public enum BoardElementLayoutOperation
    {
        AlignLeft,
        AlignCenterHorizontally,
        AlignRight,
        AlignTop,
        AlignCenterVertically,
        AlignBottom,
        DistributeHorizontally,
        DistributeVertically
    }

    public sealed class BoardElementPosition
    {
        public string ElementId { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
    }

    public static class BoardElementLayout
    {
        public static IList<BoardElementPosition> Calculate(IEnumerable<BoardElement> source,
            BoardElementLayoutOperation operation)
        {
            if (source == null) throw new ArgumentNullException("source");
            List<BoardElement> elements = source.ToList();
            int minimumCount = operation == BoardElementLayoutOperation.DistributeHorizontally ||
                operation == BoardElementLayoutOperation.DistributeVertically ? 3 : 2;
            if (elements.Count < minimumCount)
                throw new ArgumentException("所选对象数量不足以执行此排布操作。", "source");

            var positions = elements.ToDictionary(item => item.Id,
                item => new BoardElementPosition { ElementId = item.Id, Left = item.Left, Top = item.Top },
                StringComparer.Ordinal);

            switch (operation)
            {
                case BoardElementLayoutOperation.AlignLeft:
                {
                    double edge = elements.Min(item => item.Left);
                    foreach (BoardElement element in elements) positions[element.Id].Left = edge;
                    break;
                }
                case BoardElementLayoutOperation.AlignCenterHorizontally:
                {
                    double center = (elements.Min(item => item.Left) + elements.Max(item => item.Left + item.Width)) / 2;
                    foreach (BoardElement element in elements) positions[element.Id].Left = center - element.Width / 2;
                    break;
                }
                case BoardElementLayoutOperation.AlignRight:
                {
                    double edge = elements.Max(item => item.Left + item.Width);
                    foreach (BoardElement element in elements) positions[element.Id].Left = edge - element.Width;
                    break;
                }
                case BoardElementLayoutOperation.AlignTop:
                {
                    double edge = elements.Min(item => item.Top);
                    foreach (BoardElement element in elements) positions[element.Id].Top = edge;
                    break;
                }
                case BoardElementLayoutOperation.AlignCenterVertically:
                {
                    double center = (elements.Min(item => item.Top) + elements.Max(item => item.Top + item.Height)) / 2;
                    foreach (BoardElement element in elements) positions[element.Id].Top = center - element.Height / 2;
                    break;
                }
                case BoardElementLayoutOperation.AlignBottom:
                {
                    double edge = elements.Max(item => item.Top + item.Height);
                    foreach (BoardElement element in elements) positions[element.Id].Top = edge - element.Height;
                    break;
                }
                case BoardElementLayoutOperation.DistributeHorizontally:
                    Distribute(elements, positions, true);
                    break;
                case BoardElementLayoutOperation.DistributeVertically:
                    Distribute(elements, positions, false);
                    break;
                default:
                    throw new ArgumentOutOfRangeException("operation");
            }

            return elements.Select(item => positions[item.Id]).ToList();
        }

        private static void Distribute(IList<BoardElement> elements,
            IDictionary<string, BoardElementPosition> positions, bool horizontal)
        {
            List<BoardElement> ordered = horizontal
                ? elements.OrderBy(item => item.Left).ThenBy(item => item.Top).ToList()
                : elements.OrderBy(item => item.Top).ThenBy(item => item.Left).ToList();
            BoardElement first = ordered[0];
            BoardElement last = ordered[ordered.Count - 1];
            double start = horizontal ? first.Left : first.Top;
            double end = horizontal
                ? last.Left + last.Width
                : last.Top + last.Height;
            double totalLength = ordered.Sum(item => horizontal ? item.Width : item.Height);
            double gap = (end - start - totalLength) / (ordered.Count - 1);
            double cursor = start;
            foreach (BoardElement element in ordered)
            {
                if (horizontal) positions[element.Id].Left = cursor;
                else positions[element.Id].Top = cursor;
                cursor += (horizontal ? element.Width : element.Height) + gap;
            }
        }
    }
}

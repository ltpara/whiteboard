using System;
using System.Collections.Generic;
using System.Windows;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;

namespace SolidGeometry.Wpf
{
    public enum SolidViewportInteractionMode
    {
        Rotate = 0,
        FacePaint = 1,
        PickSectionPoints = 2,
        LineCutSection = 3
    }

    public sealed class SolidGeometryStateChangedEventArgs : EventArgs
    {
        public SolidGeometryStateChangedEventArgs(SolidGeometryState previous, SolidGeometryState current, string operationName)
        {
            Previous = previous?.Clone();
            Current = current?.Clone();
            OperationName = operationName ?? "编辑立体几何";
        }

        public SolidGeometryState Previous { get; }
        public SolidGeometryState Current { get; }
        public string OperationName { get; }
    }

    public sealed class SolidSketchRecognizedEventArgs : EventArgs
    {
        public SolidSketchRecognizedEventArgs(
            SolidGeometryState recognizedState,
            Rect suggestedBounds,
            IReadOnlyList<SolidRecognitionCandidate> candidates,
            IReadOnlyList<SketchStroke2D> originalStrokes)
        {
            RecognizedState = recognizedState?.Clone();
            SuggestedBounds = suggestedBounds;
            Candidates = candidates;
            OriginalStrokes = originalStrokes;
        }

        public SolidGeometryState RecognizedState { get; }
        public Rect SuggestedBounds { get; }
        public IReadOnlyList<SolidRecognitionCandidate> Candidates { get; }
        public IReadOnlyList<SketchStroke2D> OriginalStrokes { get; }
    }

    public sealed class SolidSketchFallbackEventArgs : EventArgs
    {
        public SolidSketchFallbackEventArgs(IReadOnlyList<SketchStroke2D> originalStrokes, string reason)
        {
            OriginalStrokes = originalStrokes;
            Reason = reason;
        }

        public IReadOnlyList<SketchStroke2D> OriginalStrokes { get; }
        public string Reason { get; }
    }
}

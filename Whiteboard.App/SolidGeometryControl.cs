using System;
using System.Windows;
using System.Windows.Controls;
using SolidGeometry.Core.Models;
using SolidGeometry.Wpf;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class SolidGeometryChangedEventArgs : EventArgs
    {
        public SolidGeometryChangedEventArgs(BoardSolidGeometry previous, BoardSolidGeometry current, string operation)
        {
            Previous = previous.Clone();
            Current = current.Clone();
            Operation = operation;
        }

        public BoardSolidGeometry Previous { get; }
        public BoardSolidGeometry Current { get; }
        public string Operation { get; }
    }

    /// <summary>
    /// Thin Whiteboard adapter hosting the standalone SolidGeometry.Wpf.SolidGeometryWorkspace control.
    /// </summary>
    internal sealed class SolidGeometryControl : Grid
    {
        private readonly SolidGeometryWorkspace _workspace;
        private BoardSolidGeometry _geometry;

        // Backward-compatible reflection fields for automated verification
        private readonly ComboBox _kindSelector;
        private readonly CheckBox _sectionToggle;
        private readonly Slider _sectionSlider;
        private readonly ComboBox _columnsSelector;
        private readonly ComboBox _rowsSelector;
        private readonly ComboBox _layersSelector;

        public SolidGeometryControl(BoardSolidGeometry geometry, bool interactive,
            double width = BoardSolidGeometry.DrawingWidth, double height = BoardSolidGeometry.DefaultElementHeight,
            bool isDarkBackground = false)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            Width = Math.Max(BoardSolidGeometry.MinimumWidth, width);
            Height = Math.Max(BoardSolidGeometry.MinimumHeight, height);
            Background = System.Windows.Media.Brushes.Transparent;
            ClipToBounds = false;

            _workspace = new SolidGeometryWorkspace(_geometry.ToCoreState(), interactive)
            {
                IsDarkBackground = isDarkBackground
            };
            _workspace.InteractionStarted += Workspace_InteractionStarted;
            _workspace.StatePreviewChanged += Workspace_StatePreviewChanged;
            _workspace.StateCommitted += Workspace_StateCommitted;
            _workspace.SnapshotRequested += (s, e) => SnapshotRequested?.Invoke(this, e);
            _workspace.BringToFrontRequested += (s, e) => BringToFrontRequested?.Invoke(this, EventArgs.Empty);
            _workspace.CloneRequested += (s, e) => CloneRequested?.Invoke(this, EventArgs.Empty);
            _workspace.DeleteRequested += (s, e) => DeleteRequested?.Invoke(this, EventArgs.Empty);
            _workspace.ShowSelectionChrome = false;
            Children.Add(_workspace);

            _kindSelector = _workspace.Toolbar.KindSelector;
            _sectionToggle = _workspace.Toolbar.HorizontalSectionToggle;
            _sectionSlider = _workspace.Toolbar.HorizontalSectionSlider;
            _columnsSelector = _workspace.Toolbar.ColumnsSelector;
            _rowsSelector = _workspace.Toolbar.RowsSelector;
            _layersSelector = _workspace.Toolbar.LayersSelector;
        }

        public event EventHandler<SolidGeometryChangedEventArgs> RotationStarted;
        public event EventHandler<SolidGeometryChangedEventArgs> PreviewChanged;
        public event EventHandler<SolidGeometryChangedEventArgs> Committed;
        public event EventHandler<SolidGeometrySnapshotEventArgs> SnapshotRequested;
        public event EventHandler BringToFrontRequested;
        public event EventHandler CloneRequested;
        public event EventHandler DeleteRequested;

        public BoardSolidGeometry Geometry => _geometry.Clone();
        public SolidGeometryWorkspace Workspace => _workspace;

        public void SetSelectionChrome(bool selected, bool placeToolbarBelowBox, double canvasScale = 1.0,
            double elementLeft = double.NaN, double elementWidth = double.NaN, double canvasWidth = double.NaN)
        {
            _workspace.ShowSelectionChrome = selected;
            _workspace.SetToolbarBelowBox(placeToolbarBelowBox, canvasScale, elementLeft, elementWidth, canvasWidth);
        }

        public void SetCanvasScale(double canvasScale)
        {
            _workspace.SetCanvasScale(canvasScale);
        }

        public void SetGeometry(BoardSolidGeometry geometry)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            _workspace.SetState(_geometry.ToCoreState());
        }

        internal void BeginRotationEdit() => _workspace.BeginRotationEdit();
        internal void UpdateRotationEdit(double horizontalDelta, double verticalDelta) =>
            _workspace.UpdateRotationEdit(horizontalDelta, verticalDelta);
        internal void EndRotationEdit() => _workspace.EndRotationEdit();

        internal void BeginControlEdit(string operation) => _workspace.Toolbar.BeginSliderEdit(operation);
        internal void EndControlEdit() => _workspace.Toolbar.EndSliderEdit();

        private void Workspace_InteractionStarted(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _geometry = BoardSolidGeometry.FromCoreState(e.Current);
            RotationStarted?.Invoke(this, new SolidGeometryChangedEventArgs(
                BoardSolidGeometry.FromCoreState(e.Previous), _geometry, e.OperationName));
        }

        private void Workspace_StatePreviewChanged(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _geometry = BoardSolidGeometry.FromCoreState(e.Current);
            PreviewChanged?.Invoke(this, new SolidGeometryChangedEventArgs(
                BoardSolidGeometry.FromCoreState(e.Previous), _geometry, e.OperationName));
        }

        private void Workspace_StateCommitted(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _geometry = BoardSolidGeometry.FromCoreState(e.Current);
            Committed?.Invoke(this, new SolidGeometryChangedEventArgs(
                BoardSolidGeometry.FromCoreState(e.Previous), _geometry, e.OperationName));
        }
    }
}

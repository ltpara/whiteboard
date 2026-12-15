using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// All-in-one portable WPF workspace hosting the 3D viewport, touch floating toolbar,
    /// GB/T three-view projection panel, and 2D extracted cross-section inspection card.
    /// Drop into any C# WPF canvas or window with zero Whiteboard dependencies.
    /// </summary>
    public sealed class SolidGeometryWorkspace : Grid
    {
        private readonly SolidGeometryToolbar _toolbar;
        private readonly SolidGeometryViewport _viewport;
        private readonly SolidGeometryThreeViewsPanel _threeViewsPanel;
        private readonly SolidGeometrySectionCard _sectionCard;
        private readonly ColumnDefinition _sideColumn;
        private readonly StackPanel _sidePanel;
        private SolidGeometryState _state;
        private bool _showSectionCard;

        public SolidGeometryWorkspace(SolidGeometryState state = null, bool interactive = true)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            Background = Brushes.Transparent;

            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _toolbar = new SolidGeometryToolbar(_state, interactive)
            {
                Margin = new Thickness(4, 2, 4, 4),
                Visibility = interactive ? Visibility.Visible : Visibility.Collapsed
            };
            _toolbar.StatePreviewChanged += Toolbar_StatePreviewChanged;
            _toolbar.StateCommitted += Toolbar_StateCommitted;
            _toolbar.UnfoldAnimationRequested += (s, target) => _viewport.AnimateUnfoldTo(target);
            _toolbar.ViewPresetRequested += (s, preset) => _viewport.AnimateToViewPreset(preset);
            _toolbar.InteractionModeRequested += (s, mode) => _viewport.InteractionMode = mode;
            _toolbar.PaintColorSelected += (s, hex) => _viewport.ActivePaintColorHex = hex;
            _toolbar.ExtractSectionCardToggled += (s, show) =>
            {
                _showSectionCard = show;
                RefreshSidePanels();
            };
            Grid.SetRow(_toolbar, 0);
            Children.Add(_toolbar);

            var bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _sideColumn = new ColumnDefinition { Width = new GridLength(0) };
            bodyGrid.ColumnDefinitions.Add(_sideColumn);

            _viewport = new SolidGeometryViewport(_state, interactive);
            _viewport.InteractionStarted += (s, e) => InteractionStarted?.Invoke(this, e);
            _viewport.StatePreviewChanged += Viewport_StatePreviewChanged;
            _viewport.StateCommitted += Viewport_StateCommitted;
            Grid.SetColumn(_viewport, 0);
            bodyGrid.Children.Add(_viewport);

            _sidePanel = new StackPanel
            {
                Margin = new Thickness(6, 4, 4, 4),
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _threeViewsPanel = new SolidGeometryThreeViewsPanel(_state) { Height = 165, Margin = new Thickness(0, 0, 0, 6) };
            _sectionCard = new SolidGeometrySectionCard { Height = 152 };
            _sectionCard.CloseRequested += (s, e) =>
            {
                _showSectionCard = false;
                _toolbar.SetExtractCardChecked(false);
                RefreshSidePanels();
            };
            _sidePanel.Children.Add(_threeViewsPanel);
            _sidePanel.Children.Add(_sectionCard);
            Grid.SetColumn(_sidePanel, 1);
            bodyGrid.Children.Add(_sidePanel);

            Grid.SetRow(bodyGrid, 1);
            Children.Add(bodyGrid);

            RefreshSidePanels();
        }

        public event EventHandler<SolidGeometryStateChangedEventArgs> InteractionStarted;
        public event EventHandler<SolidGeometryStateChangedEventArgs> StatePreviewChanged;
        public event EventHandler<SolidGeometryStateChangedEventArgs> StateCommitted;

        public SolidGeometryState State => _state.Clone();
        public SolidGeometryViewport Viewport => _viewport;
        public SolidGeometryToolbar Toolbar => _toolbar;

        public bool ShowFloatingToolbar
        {
            get => _toolbar.Visibility == Visibility.Visible;
            set => _toolbar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        public bool IsInteractive
        {
            get => _viewport.IsInteractive;
            set
            {
                _viewport.IsInteractive = value;
                _toolbar.SetInteractive(value);
                _toolbar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void SetState(SolidGeometryState state)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            _viewport.SetState(_state);
            _toolbar.SetState(_state);
            RefreshSidePanels();
        }

        public void BeginRotationEdit() => _viewport.BeginRotationEdit();
        public void UpdateRotationEdit(double dx, double dy) => _viewport.UpdateRotationEdit(dx, dy);
        public void EndRotationEdit() => _viewport.EndRotationEdit();

        private void Toolbar_StatePreviewChanged(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _viewport.SetState(_state);
            RefreshSidePanels();
            StatePreviewChanged?.Invoke(this, e);
        }

        private void Toolbar_StateCommitted(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _viewport.SetState(_state);
            RefreshSidePanels();
            StateCommitted?.Invoke(this, e);
        }

        private void Viewport_StatePreviewChanged(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _toolbar.SetState(_state);
            RefreshSidePanels();
            StatePreviewChanged?.Invoke(this, e);
        }

        private void Viewport_StateCommitted(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _toolbar.SetState(_state);
            RefreshSidePanels();
            StateCommitted?.Invoke(this, e);
        }

        private void RefreshSidePanels()
        {
            bool showThreeViews = _state.ShowThreeViews;
            SolidMesh mesh = SolidMeshCatalog.CreateMesh(_state);
            CrossSectionResult sec = CrossSectionSolver.ComputeSection(_state, mesh);
            bool showSectionCard = _showSectionCard && sec != null && sec.IsValid;

            _threeViewsPanel.Visibility = showThreeViews ? Visibility.Visible : Visibility.Collapsed;
            _sectionCard.Visibility = showSectionCard ? Visibility.Visible : Visibility.Collapsed;

            if (showThreeViews) _threeViewsPanel.SetState(_state);
            if (showSectionCard) _sectionCard.SetSection(sec, _state.SectionColorHex);

            bool anySide = showThreeViews || showSectionCard;
            _sidePanel.Visibility = anySide ? Visibility.Visible : Visibility.Collapsed;
            _sideColumn.Width = anySide ? new GridLength(172) : new GridLength(0);
        }
    }
}

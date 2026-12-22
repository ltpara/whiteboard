using System;
using System.Windows;
using ClassroomAi.Wpf;
using FunctionGraph.Core.Models;
using FunctionGraph.Wpf;

namespace TeachingBoard.Host
{
    public partial class StandaloneFunctionToolWindow : Window
    {
        public event Action<FunctionCurveState> InsertCurveRequested;
        public event Action<byte[], string> SnapshotRequested;

        public StandaloneFunctionToolWindow(FunctionCurveState initialCurve = null, FunctionViewportState initialViewport = null)
        {
            InitializeComponent();
            SourceInitialized += (s, e) => TutorDockLayoutHelper.ClampDialogToWorkArea(this, Owner);

            Workspace.InsertCurveToBoardRequested += curve =>
            {
                InsertCurveRequested?.Invoke(curve);
                if (IsVisible)
                {
                    try { Close(); } catch { }
                }
            };
            Workspace.SnapshotToBoardRequested += (png, title) =>
            {
                SnapshotRequested?.Invoke(png, title);
            };
            Workspace.CloseRequested += () =>
            {
                try { Close(); } catch { }
            };
            Workspace.TitleBarDragRequested += () =>
            {
                try { DragMove(); } catch { }
            };

            if (initialCurve != null)
                Workspace.LoadCurveState(initialCurve, initialViewport);
        }

        public FunctionToolWorkspace ToolWorkspace => Workspace;
    }
}

using System;
using System.Windows;
using FunctionGraph.Core.Models;
using FunctionGraph.Wpf;

namespace Whiteboard.App
{
    public partial class FunctionToolWindow : Window
    {
        public event Action<FunctionCurveState> InsertCurveRequested;
        public event Action<byte[], string> SnapshotRequested;

        public FunctionToolWindow(FunctionCurveState initialCurve = null)
        {
            InitializeComponent();
            SourceInitialized += (s, e) => WindowDockLayoutHelper.ClampDialogToWorkArea(this, Owner);

            Workspace.InsertCurveToBoardRequested += curve =>
            {
                InsertCurveRequested?.Invoke(curve);
            };
            Workspace.SnapshotToBoardRequested += (png, title) =>
            {
                SnapshotRequested?.Invoke(png, title);
            };

            if (initialCurve != null)
                Workspace.LoadCurveState(initialCurve);
        }

        public FunctionToolWorkspace ToolWorkspace => Workspace;
    }
}

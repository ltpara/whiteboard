using System;
using System.Windows;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private HanziStrokeOrderWindow _hanziStrokeOrderWindow;

        private void ShowHanziStrokeOrder_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_hanziStrokeOrderWindow?.IsVisible == true)
            {
                _hanziStrokeOrderWindow.Activate();
                return;
            }

            var window = new HanziStrokeOrderWindow();
            _hanziStrokeOrderWindow = window;
            if (IsVisible) window.Owner = this;
            window.Closed += (closedSender, closedArgs) =>
            {
                if (ReferenceEquals(_hanziStrokeOrderWindow, window))
                    _hanziStrokeOrderWindow = null;
            };
            window.Show();
        }
    }
}

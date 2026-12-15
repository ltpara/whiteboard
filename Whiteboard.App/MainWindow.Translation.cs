using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private ITranslationService _translationService;
        private TranslationWindow _translationWindow;

        private void TeachingTranslation_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();

            if (_translationWindow != null)
            {
                if (_translationWindow.WindowState == WindowState.Minimized)
                    _translationWindow.WindowState = WindowState.Normal;
                _translationWindow.Activate();
                return;
            }

            var window = new TranslationWindow(GetTranslationService()) { Owner = this };
            _translationWindow = window;
            window.Closed += (closedSender, closedArgs) =>
            {
                if (ReferenceEquals(_translationWindow, window))
                    _translationWindow = null;
            };
            window.Show();
        }

        private ITranslationService GetTranslationService()
        {
            if (_translationService != null) return _translationService;
            string modelDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "Translation");
            _translationService = new MarianTranslationService(new MarianTranslationOptions(modelDirectory));
            return _translationService;
        }

        private void ResetTranslationTool()
        {
            TranslationWindow window = _translationWindow;
            _translationWindow = null;
            if (window != null && window.IsVisible)
                window.Close();

            ITranslationService service = _translationService;
            _translationService = null;
            if (service != null)
                _ = DisposeTranslationServiceAsync(service);
        }

        private async Task DisposeTranslationServiceAsync(ITranslationService service)
        {
            try
            {
                await service.DisposeAsync();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to release the classroom translation session.", exception);
            }
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            ResetTutorTool();
            ResetTranslationTool();
        }
    }
}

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
        private TranslationApiSettingsStore _translationApiSettings;
        private TutorProcessService _sharedLocalTutor;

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

            var window = new TranslationWindow(
                GetTranslationService(),
                OpenTranslationApiSettings,
                DescribeTranslationBackend,
                IsOnlineTranslationEnabled)
            {
                Owner = this
            };
            _translationWindow = window;
            window.Closed += (closedSender, closedArgs) =>
            {
                if (ReferenceEquals(_translationWindow, window))
                    _translationWindow = null;
            };
            window.Show();
        }

        private string GetClassroomAiModelRoot()
        {
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localData, "ltpara", "Whiteboard", "Models", "ClassroomAi");
        }

        private TranslationApiSettingsStore GetTranslationApiSettingsStore()
        {
            if (_translationApiSettings != null) return _translationApiSettings;
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string settingsPath = Path.Combine(localData, "ltpara", "Whiteboard", "AIClassroom", "translation-api.json");
            _translationApiSettings = new TranslationApiSettingsStore(settingsPath);
            return _translationApiSettings;
        }

        private TutorProcessService GetSharedTutorService()
        {
            if (_sharedLocalTutor != null) return _sharedLocalTutor;
            string tutorDirectory = Path.Combine(GetClassroomAiModelRoot(), "Tutor");
            _sharedLocalTutor = new TutorProcessService(tutorDirectory);
            return _sharedLocalTutor;
        }

        private bool IsOnlineTranslationEnabled()
        {
            OpenAiCompatibleTranslationOptions options = GetTranslationApiSettingsStore().Load();
            return options != null && options.IsConfigured;
        }

        private string DescribeTranslationBackend()
        {
            OpenAiCompatibleTranslationOptions apiOptions = GetTranslationApiSettingsStore().Load();
            bool hasLocalQwen = GetSharedTutorService().IsModelAvailable;
            if (apiOptions != null && apiOptions.IsConfigured)
                return hasLocalQwen
                    ? $"在线 API ({apiOptions.Model}) · 断网回退本地 Qwen / Marian"
                    : $"在线 API ({apiOptions.Model}) · 断网回退离线 Marian";
            return hasLocalQwen
                ? "本地 Qwen 离线翻译（回退离线 Marian）"
                : "本机离线 Marian 翻译";
        }

        private void OpenTranslationApiSettings(Window owner)
        {
            var dialog = new TranslationApiSettingsDialog(GetTranslationApiSettingsStore())
            {
                Owner = owner ?? this
            };
            if (dialog.ShowDialog() == true)
            {
                _translationWindow?.RefreshBackendStatus();
                _tutorWindow?.RefreshTranslationBackendStatus();
            }
        }

        private ITranslationService GetTranslationService()
        {
            if (_translationService != null) return _translationService;

            string translationModelDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "Translation");
            TranslationApiSettingsStore settingsStore = GetTranslationApiSettingsStore();
            var onlineService = new OpenAiCompatibleTranslationService(() => settingsStore.Load());
            TutorProcessService sharedQwen = GetSharedTutorService();
            var marianService = new MarianTranslationService(new MarianTranslationOptions(translationModelDirectory));

            ClassroomPhraseCatalog phraseCatalog = LoadPhraseCatalogSafely(
                Path.Combine(translationModelDirectory, "classroom-phrases.json"));

            _translationService = new FallbackTranslationService(
                new[]
                {
                    new TranslationProviderStage(
                        "在线 API",
                        onlineService,
                        isEnabled: () => onlineService.IsAvailable,
                        owned: true),
                    new TranslationProviderStage(
                        "本地 Qwen",
                        sharedQwen,
                        isEnabled: () => sharedQwen.IsModelAvailable,
                        owned: false),
                    new TranslationProviderStage(
                        "离线 Marian",
                        marianService,
                        isEnabled: () => true,
                        owned: true)
                },
                phraseCatalogProvider: () => phraseCatalog,
                onFallback: (stageName, error) =>
                    ApplicationLog.Error($"Translation provider '{stageName}' failed; falling back to next provider.", error));

            return _translationService;
        }

        private static ClassroomPhraseCatalog LoadPhraseCatalogSafely(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return ClassroomPhraseCatalog.Empty;
            try
            {
                using (FileStream stream = File.OpenRead(path))
                    return ClassroomPhraseCatalog.Load(stream);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to load classroom phrase catalog.", exception);
                return ClassroomPhraseCatalog.Empty;
            }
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

            TutorProcessService tutor = _sharedLocalTutor;
            _sharedLocalTutor = null;
            if (tutor != null)
                _ = DisposeSharedTutorAsync(tutor);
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

        private async Task DisposeSharedTutorAsync(TutorProcessService tutor)
        {
            try
            {
                await tutor.DisposeAsync();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to release the shared local Qwen process.", exception);
            }
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            ResetTutorTool();
            ResetTranslationTool();
        }
    }
}

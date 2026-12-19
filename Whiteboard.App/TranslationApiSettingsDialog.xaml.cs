using ClassroomAi.Core.Translation;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace Whiteboard.App
{
    public partial class TranslationApiSettingsDialog : Window
    {
        private readonly TranslationApiSettingsStore _store;
        private readonly bool _hasDedicatedHunyuanModel;
        private readonly bool _hasLocalTutorModel;
        private CancellationTokenSource _testCancellation;

        internal TranslationApiSettingsDialog(TranslationApiSettingsStore store)
            : this(store, hasDedicatedHunyuanModel: true, hasLocalTutorModel: true)
        {
        }

        internal TranslationApiSettingsDialog(
            TranslationApiSettingsStore store,
            bool hasDedicatedHunyuanModel,
            bool hasLocalTutorModel)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _hasDedicatedHunyuanModel = hasDedicatedHunyuanModel;
            _hasLocalTutorModel = hasLocalTutorModel;
            InitializeComponent();

            OpenAiCompatibleTranslationOptions current = _store.Load();
            EnableApiCheckBox.IsChecked = current.Enabled;
            BaseUrlTextBox.Text = string.IsNullOrWhiteSpace(current.BaseUrl)
                ? OpenAiCompatibleTranslationOptions.DefaultBaseUrl
                : current.BaseUrl;
            ModelTextBox.Text = string.IsNullOrWhiteSpace(current.Model)
                ? OpenAiCompatibleTranslationOptions.DefaultModel
                : current.Model;
            ApiKeyPasswordBox.Password = current.ApiKey ?? string.Empty;

            if (!_hasDedicatedHunyuanModel)
            {
                UseHunyuanTranslatorCheckBox.IsChecked = false;
                UseHunyuanTranslatorCheckBox.IsEnabled = false;
                HunyuanHintText.Text = "未检测到混元离线翻译模型文件（Models\\ClassroomAi\\Translator\\*.gguf），当前默认由本地外教或轻量离线引擎负责翻译。";
            }
            else if (!_hasLocalTutorModel)
            {
                UseHunyuanTranslatorCheckBox.IsChecked = true;
                UseHunyuanTranslatorCheckBox.IsEnabled = false;
                HunyuanHintText.Text = "当前仅检测到混元翻译模型（未安装本地外教模型），离线翻译将自动使用混元模型。";
            }
            else
            {
                UseHunyuanTranslatorCheckBox.IsChecked = _store.UseDedicatedHunyuanTranslator;
                UseHunyuanTranslatorCheckBox.IsEnabled = true;
                HunyuanHintText.Text = "默认关闭：仅使用本地外教模型（如 Gemma-4）兼顾翻译，节省约 1.5 GB 内存（推荐 8 GB 电脑）；开启后需额外约 1.5 GB 内存（推荐 16 GB+ 电脑），关闭后将立即释放混元进程内存。";
            }

            UpdateFieldStates();
            Closed += (s, e) =>
            {
                _testCancellation?.Cancel();
                _testCancellation?.Dispose();
                _testCancellation = null;
            };
        }

        private void EnableApiCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            UpdateFieldStates();
        }

        private void UpdateFieldStates()
        {
            bool enabled = EnableApiCheckBox.IsChecked == true;
            ApiFieldsPanel.IsEnabled = enabled;
            TestButton.IsEnabled = enabled;
        }

        private OpenAiCompatibleTranslationOptions BuildOptionsFromUi(bool forceEnabled)
        {
            return new OpenAiCompatibleTranslationOptions(
                enabled: forceEnabled || EnableApiCheckBox.IsChecked == true,
                baseUrl: BaseUrlTextBox.Text,
                apiKey: ApiKeyPasswordBox.Password,
                model: ModelTextBox.Text);
        }

        private async void TestButton_Click(object sender, RoutedEventArgs e)
        {
            OpenAiCompatibleTranslationOptions options = BuildOptionsFromUi(forceEnabled: true);
            if (!options.IsConfigured)
            {
                SetStatus("请先填写 API 地址、模型名称和 API Key。", isError: true);
                return;
            }

            try
            {
                options.ResolveChatCompletionsUri();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, isError: true);
                return;
            }

            _testCancellation?.Cancel();
            _testCancellation?.Dispose();
            _testCancellation = new CancellationTokenSource();
            CancellationToken token = _testCancellation.Token;

            TestButton.IsEnabled = false;
            SaveButton.IsEnabled = false;
            SetStatus("正在向 " + options.Model + " 发送测试翻译请求…", isError: false);

            try
            {
                using (var service = new OpenAiCompatibleTranslationService(options))
                {
                    TranslationResult result = await service.TranslateAsync(
                        new TranslationRequest("Hello! What is your name?", TranslationDirection.EnglishToChinese),
                        token);
                    SetStatus(
                        $"连接成功（{result.Elapsed.TotalMilliseconds:F0} ms）：Hello! What is your name? → {result.TranslatedText}",
                        isError: false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SetStatus("测试失败：" + ex.Message, isError: true);
            }
            finally
            {
                if (IsLoaded)
                {
                    TestButton.IsEnabled = EnableApiCheckBox.IsChecked == true;
                    SaveButton.IsEnabled = true;
                }
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            OpenAiCompatibleTranslationOptions options = BuildOptionsFromUi(forceEnabled: false);
            if (options.Enabled)
            {
                if (!options.IsConfigured)
                {
                    SetStatus("启用在线翻译 API 时，API 地址、模型名称和 API Key 不能为空。", isError: true);
                    return;
                }
                try
                {
                    options.ResolveChatCompletionsUri();
                }
                catch (Exception ex)
                {
                    SetStatus(ex.Message, isError: true);
                    return;
                }
            }

            try
            {
                bool? useHunyuan = UseHunyuanTranslatorCheckBox.IsEnabled
                    ? (bool?)(UseHunyuanTranslatorCheckBox.IsChecked == true)
                    : null;
                _store.Save(options, useHunyuan);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                SetStatus("保存设置失败：" + ex.Message, isError: true);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void SetStatus(string text, bool isError)
        {
            TestStatusText.Text = text;
            TestStatusText.Foreground = isError
                ? Brushes.Firebrick
                : new SolidColorBrush(Color.FromRgb(40, 102, 74));
        }
    }
}

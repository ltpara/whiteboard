using ClassroomAi.Core.Translation;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Whiteboard.App
{
    public partial class TranslationWindow : Window
    {
        private readonly ITranslationService _service;
        private readonly Action<Window> _openSettings;
        private readonly Func<string> _describeBackend;
        private readonly Func<bool> _isOnlineEnabled;
        private readonly Guid _sessionId = Guid.NewGuid();
        private readonly DispatcherTimer _debounceTimer;
        private Guid _turnId;
        private long _revision;
        private CancellationTokenSource _activeCancellation;
        private bool _isImeComposing;
        private bool _suppressTextChanged;
        private bool _closing;

        public TranslationWindow(ITranslationService service)
            : this(service, null, null, null)
        {
        }

        internal TranslationWindow(
            ITranslationService service,
            Action<Window> openSettings,
            Func<string> describeBackend,
            Func<bool> isOnlineEnabled)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _openSettings = openSettings;
            _describeBackend = describeBackend;
            _isOnlineEnabled = isOnlineEnabled;
            InitializeComponent();
            DirectionSelector.ItemsSource = new[]
            {
                new DirectionOption("自动识别", TranslationDirection.Auto),
                new DirectionOption("中译英", TranslationDirection.ChineseToEnglish),
                new DirectionOption("英译中", TranslationDirection.EnglishToChinese)
            };
            DirectionSelector.DisplayMemberPath = nameof(DirectionOption.Label);
            DirectionSelector.SelectedValuePath = nameof(DirectionOption.Direction);
            DirectionSelector.SelectedValue = TranslationDirection.Auto;

            if (_openSettings != null)
                SettingsButton.Visibility = Visibility.Visible;

            _debounceTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = GetDebounceInterval()
            };
            _debounceTimer.Tick += DebounceTimer_Tick;
            TextCompositionManager.AddPreviewTextInputStartHandler(InputText, InputText_PreviewTextInputStart);
            TextCompositionManager.AddPreviewTextInputUpdateHandler(InputText, InputText_PreviewTextInputUpdate);
            TextCompositionManager.AddPreviewTextInputHandler(InputText, InputText_PreviewTextInput);
            RefreshBackendStatus();
            Loaded += TranslationWindow_Loaded;
            Closed += TranslationWindow_Closed;
        }

        internal void RefreshBackendStatus()
        {
            _debounceTimer.Interval = GetDebounceInterval();
            if (_describeBackend != null)
                EngineSubtitleText.Text = "当前引擎：" + _describeBackend();
        }

        private TimeSpan GetDebounceInterval()
        {
            return _isOnlineEnabled != null && _isOnlineEnabled()
                ? TimeSpan.FromMilliseconds(850)
                : TimeSpan.FromMilliseconds(400);
        }

        private void TranslationWindow_Loaded(object sender, RoutedEventArgs e)
        {
            InputText.Focus();
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            _openSettings?.Invoke(this);
        }

        private void InputText_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressTextChanged || _isImeComposing || _closing) return;
            ScheduleTranslation();
        }

        private void InputText_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _isImeComposing = false;
        }

        private void DirectionSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_turnId == Guid.Empty || _closing) return;
            ScheduleTranslation();
        }

        private void InputText_PreviewTextInputStart(object sender, TextCompositionEventArgs e)
        {
            _isImeComposing = true;
            _debounceTimer.Stop();
            InvalidateCurrentTranslation();
            StatusText.Text = "正在输入…";
        }

        private void InputText_PreviewTextInputUpdate(object sender, TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.TextComposition?.CompositionText))
            {
                _isImeComposing = false;
                return;
            }
            _isImeComposing = true;
            _debounceTimer.Stop();
        }

        private void InputText_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            _isImeComposing = false;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing && !_isImeComposing)
                    ScheduleTranslation();
            }), DispatcherPriority.Background);
        }

        private void ScheduleTranslation()
        {
            _debounceTimer.Stop();
            InvalidateCurrentTranslation();
            TranslationText.Text = string.Empty;
            TranslationStatusText.Text = string.Empty;
            TranslationStatusText.ToolTip = null;

            if (string.IsNullOrWhiteSpace(InputText.Text))
            {
                _turnId = Guid.Empty;
                StatusText.Text = "输入中文或英文";
                return;
            }

            if (_turnId == Guid.Empty)
                _turnId = Guid.NewGuid();
            StatusText.Text = "正在等待输入…";
            _debounceTimer.Interval = GetDebounceInterval();
            _debounceTimer.Start();
        }

        private void InvalidateCurrentTranslation()
        {
            _revision++;
            CancellationTokenSource cancellation = _activeCancellation;
            _activeCancellation = null;
            if (cancellation != null)
                cancellation.Cancel();
        }

        private void DebounceTimer_Tick(object sender, EventArgs e)
        {
            _debounceTimer.Stop();
            _ = TranslateCurrentAsync();
        }

        private void TranslateButton_Click(object sender, RoutedEventArgs e)
        {
            _debounceTimer.Stop();
            if (_turnId == Guid.Empty && !string.IsNullOrWhiteSpace(InputText.Text))
                _turnId = Guid.NewGuid();
            InvalidateCurrentTranslation();
            _ = TranslateCurrentAsync();
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TranslationText.Text)) return;
            try
            {
                Clipboard.SetText(TranslationText.Text);
                StatusText.Text = "已复制译文";
            }
            catch
            {
            }
        }

        private async Task TranslateCurrentAsync()
        {
            if (_closing || string.IsNullOrWhiteSpace(InputText.Text)) return;
            if (_isImeComposing)
            {
                StatusText.Text = "请先完成输入法组合输入";
                return;
            }

            if (_turnId == Guid.Empty)
                _turnId = Guid.NewGuid();
            string sourceText = InputText.Text;
            TranslationDirection direction = DirectionSelector.SelectedValue is TranslationDirection selected
                ? selected
                : TranslationDirection.Auto;
            long revision = _revision;
            Guid turnId = _turnId;
            var cancellation = new CancellationTokenSource();
            _activeCancellation = cancellation;
            var request = new TranslationRequest(sourceText, direction, _sessionId, turnId, revision);
            TranslationText.Text = string.Empty;
            TranslationStatusText.Text = string.Empty;
            TranslationStatusText.ToolTip = null;
            StatusText.Text = _isOnlineEnabled != null && _isOnlineEnabled() ? "正在翻译…" : "正在本地翻译…";

            try
            {
                TranslationResult result = await _service.TranslateAsync(request, cancellation.Token);
                if (!IsCurrentResult(result, revision, turnId)) return;
                TranslationText.Text = result.TranslatedText;
                switch (result.Status)
                {
                    case TranslationStatus.DirectionRequired:
                        StatusText.Text = "方向不明确，请手动选择翻译方向";
                        TranslationStatusText.Text = "请选择中译英或英译中";
                        break;
                    case TranslationStatus.Unchanged:
                        StatusText.Text = "数字和符号无需翻译";
                        TranslationStatusText.Text = "原样保留";
                        break;
                    case TranslationStatus.PhraseMatched:
                        StatusText.Text = "翻译完成";
                        TranslationStatusText.Text = "课堂审核短语";
                        break;
                    default:
                        StatusText.Text = "翻译完成";
                        string provider = string.IsNullOrWhiteSpace(result.ProviderName)
                            ? "本机离线翻译"
                            : result.ProviderName;
                        TranslationStatusText.Text = $"{provider} · {result.Elapsed.TotalMilliseconds:F0} ms";
                        break;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (TranslationResourceException exception)
            {
                if (!IsCurrent(revision, turnId)) return;
                StatusText.Text = "离线翻译资源缺失或校验失败";
                TranslationStatusText.Text = "请安装或修复翻译模型包";
                TranslationStatusText.ToolTip = exception.Message;
            }
            catch (TranslationIncompleteException exception)
            {
                if (!IsCurrent(revision, turnId)) return;
                StatusText.Text = "译文未完成";
                TranslationStatusText.Text = "请缩短输入后重试";
                TranslationStatusText.ToolTip = exception.Message;
            }
            catch (Exception exception)
            {
                if (!IsCurrent(revision, turnId)) return;
                StatusText.Text = "翻译失败，可重试";
                TranslationStatusText.Text = exception.Message;
            }
            finally
            {
                if (ReferenceEquals(_activeCancellation, cancellation))
                    _activeCancellation = null;
                cancellation.Dispose();
            }
        }

        private bool IsCurrentResult(TranslationResult result, long revision, Guid turnId)
        {
            return result != null && result.SessionId == _sessionId && result.TurnId == turnId &&
                result.Revision == revision && IsCurrent(revision, turnId);
        }

        private bool IsCurrent(long revision, Guid turnId)
        {
            return !_closing && revision == _revision && turnId == _turnId;
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            _isImeComposing = false;
            _debounceTimer.Stop();
            InvalidateCurrentTranslation();
            _suppressTextChanged = true;
            InputText.Clear();
            _suppressTextChanged = false;
            _turnId = Guid.Empty;
            TranslationText.Text = string.Empty;
            TranslationStatusText.Text = string.Empty;
            TranslationStatusText.ToolTip = null;
            StatusText.Text = "输入中文或英文";
            InputText.Focus();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (DirectionSelector.IsDropDownOpen)
                {
                    DirectionSelector.IsDropDownOpen = false;
                    e.Handled = true;
                    return;
                }
                Close();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                TranslateButton_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        private void TranslationWindow_Closed(object sender, EventArgs e)
        {
            _closing = true;
            _debounceTimer.Stop();
            _debounceTimer.Tick -= DebounceTimer_Tick;
            InvalidateCurrentTranslation();
            TextCompositionManager.RemovePreviewTextInputStartHandler(InputText, InputText_PreviewTextInputStart);
            TextCompositionManager.RemovePreviewTextInputUpdateHandler(InputText, InputText_PreviewTextInputUpdate);
            TextCompositionManager.RemovePreviewTextInputHandler(InputText, InputText_PreviewTextInput);
        }

        private sealed class DirectionOption
        {
            public string Label { get; }
            public TranslationDirection Direction { get; }

            public DirectionOption(string label, TranslationDirection direction)
            {
                Label = label;
                Direction = direction;
            }
        }
    }
}

using ClassroomAi.Wpf;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Safety;
using ClassroomAi.Core.Translation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class TranslationWindow : Window
    {
        private readonly TranslationWindowServices _services;
        private readonly ITranslationService _service;
        private readonly Action<Window> _openSettings;
        private readonly Func<string> _describeBackend;
        private readonly Func<bool> _isOnlineEnabled;
        private readonly Guid _sessionId = Guid.NewGuid();
        private readonly DispatcherTimer _debounceTimer;
        private TranslationDirection _selectedDirection = TranslationDirection.Auto;
        private TranslationDirection _lastAppliedDirection = TranslationDirection.Auto;
        private Guid _turnId;
        private long _revision;
        private CancellationTokenSource _activeCancellation;
        private bool _isImeComposing;
        private bool _suppressTextChanged;
        private bool _suppressDirectionChanged;
        private bool _suppressEngineModeChanged;
        private bool _closing;
        private bool _largeDisplayMode;
        private bool _suppressDockToggle;
        private CompanionDockMode _dockMode = CompanionDockMode.FloatingCenter;
        private string _activeDictionaryWord;
        private BoardEnglishWord _activeDictionaryEntry;
        private string _suggestedCorrectedSource;
        private static readonly RuleBasedGrammarFeedbackService SourceGrammarChecker = new RuleBasedGrammarFeedbackService();
        private readonly List<TranslationHistoryItem> _historyItems = new List<TranslationHistoryItem>();
        private readonly List<Task> _activeTasks = new List<Task>();
        private Task _cleanupTask;
        private IDisposable _translationQueueSubscription;

        public Task ShutdownCleanupTask => _cleanupTask ?? Task.CompletedTask;

        private void TrackActiveTask(Task task)
        {
            if (task == null || task.IsCompleted) return;
            _activeTasks.RemoveAll(t => t == null || t.IsCompleted);
            if (!_activeTasks.Contains(task))
                _activeTasks.Add(task);
        }

        internal sealed class TranslationHistoryItem
        {
            public string Source { get; }
            public string Translated { get; }
            public TranslationDirection Direction { get; }
            public TranslationHistoryItem(string source, string translated, TranslationDirection direction)
            {
                Source = source;
                Translated = translated;
                Direction = direction;
            }
        }

        public TranslationWindow(ITranslationService service)
            : this(new TranslationWindowServices(service, ownsVoiceServices: false))
        {
        }

        internal TranslationWindow(
            ITranslationService service,
            Action<Window> openSettings,
            Func<string> describeBackend,
            Func<bool> isOnlineEnabled)
            : this(new TranslationWindowServices(
                service,
                openSettings: openSettings,
                describeBackend: describeBackend,
                isOnlineEnabled: isOnlineEnabled,
                ownsVoiceServices: false))
        {
        }

        internal TranslationWindow(TranslationWindowServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _service = _services.Translation;
            _openSettings = _services.OpenSettings;
            _describeBackend = _services.DescribeBackend;
            _isOnlineEnabled = _services.IsOnlineEnabled;
            InitializeComponent();

            if (_openSettings != null)
                SettingsButton.Visibility = Visibility.Visible;
            if (_services.InsertToWhiteboard != null)
                InsertToBoardButton.Visibility = Visibility.Visible;
            if (_services.OpenTutorWindow != null)
                SwitchToTutorButton.Visibility = Visibility.Visible;
            if (_services.SendToTutorPractice != null)
                SendToTutorPracticeButton.Visibility = Visibility.Visible;
            if (_services.OnMinimizedToOrb != null)
                MinimizeToOrbButton.Visibility = Visibility.Visible;

            _debounceTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = GetDebounceInterval()
            };
            _debounceTimer.Tick += DebounceTimer_Tick;

            InitializeVoiceFeatures();
            _translationQueueSubscription = _services.SubscribeTranslationQueueState?.Invoke(OnTranslationQueueStateChanged);

            TextCompositionManager.AddPreviewTextInputStartHandler(InputText, InputText_PreviewTextInputStart);
            TextCompositionManager.AddPreviewTextInputUpdateHandler(InputText, InputText_PreviewTextInputUpdate);
            TextCompositionManager.AddPreviewTextInputHandler(InputText, InputText_PreviewTextInput);
            RefreshBackendStatus();
            UpdateActionButtonsState();
            Loaded += TranslationWindow_Loaded;
            Closed += TranslationWindow_Closed;
        }

        internal TranslationDirection SelectedDirection => _selectedDirection;

        internal void RefreshBackendStatus()
        {
            _debounceTimer.Interval = GetDebounceInterval();
            string rawDesc = _describeBackend != null ? _describeBackend() : string.Empty;
            bool isOnline = !string.IsNullOrEmpty(TutorK12Helpers.FormatOnlineEngineTag(rawDesc)) ||
                            (_isOnlineEnabled != null && _isOnlineEnabled());
            string engineTag = TutorK12Helpers.FormatEngineDisplayTag(rawDesc);
            if (string.IsNullOrEmpty(engineTag) && isOnline) engineTag = "online";
            EngineSubtitleText.Text = engineTag;
            EngineSubtitleText.Visibility = string.IsNullOrEmpty(engineTag) ? Visibility.Collapsed : Visibility.Visible;
            SyncOnlineModeSwitch(isOnline);
        }

        private void OnTranslationQueueStateChanged(Guid sessionId, long revision, bool queued)
        {
            if (_closing || sessionId != _sessionId) return;
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnTranslationQueueStateChanged(sessionId, revision, queued)));
                return;
            }
            if (_closing || sessionId != _sessionId || revision != _revision || _activeCancellation == null) return;
            if (queued)
            {
                bool tutorReplying = _services.IsTutorReplyActive?.Invoke() == true;
                TranslationStatusText.Text = tutorReplying
                    ? "外教正在回复中，翻译已排队，回复结束后自动出结果…"
                    : "翻译排队中，稍后自动出结果…";
            }
            else
            {
                TranslationStatusText.Text = "正在生成译文…";
            }
        }

        private void SyncOnlineModeSwitch(bool isOnline)
        {
            if (OnlineModeSwitchBorder == null) return;
            bool canSwitch = _services.SetOnlineMode != null;
            OnlineModeSwitchBorder.Visibility = canSwitch ? Visibility.Visible : Visibility.Collapsed;
            _suppressEngineModeChanged = true;
            try
            {
                if (OnlineModeRadio != null) OnlineModeRadio.IsChecked = isOnline;
                if (LocalModeRadio != null) LocalModeRadio.IsChecked = !isOnline;
            }
            finally
            {
                _suppressEngineModeChanged = false;
            }
        }

        private void EngineModeRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressEngineModeChanged || _closing || !IsLoaded || _services?.SetOnlineMode == null) return;
            bool wantOnline = OnlineModeRadio != null && OnlineModeRadio.IsChecked == true;
            bool actualOnline = _services.SetOnlineMode(wantOnline, this);
            SyncOnlineModeSwitch(actualOnline);
            StatusText.Text = actualOnline ? "已切换为 online 模式" : "已切换为本地模式";
            if (!string.IsNullOrWhiteSpace(InputText.Text) && !_isVoiceRecording)
            {
                _debounceTimer.Stop();
                if (_turnId == Guid.Empty) _turnId = Guid.NewGuid();
                InvalidateCurrentTranslation();
                _ = TranslateCurrentAsync();
            }
        }

        private TimeSpan GetDebounceInterval()
        {
            return _isOnlineEnabled != null && _isOnlineEnabled()
                ? TimeSpan.FromMilliseconds(850)
                : TimeSpan.FromMilliseconds(700);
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

        private void DirectionRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressDirectionChanged || _closing) return;
            if (sender is RadioButton radio && radio.Tag is string tag)
            {
                _selectedDirection = tag == "ZhToEn"
                    ? TranslationDirection.ChineseToEnglish
                    : (tag == "EnToZh" ? TranslationDirection.EnglishToChinese : TranslationDirection.Auto);
                if (!string.IsNullOrWhiteSpace(InputText.Text) && !_isVoiceRecording)
                {
                    if (_turnId == Guid.Empty) _turnId = Guid.NewGuid();
                    ScheduleTranslation();
                }
            }
        }

        private void SwapDirectionButton_Click(object sender, RoutedEventArgs e)
        {
            SwapDirectionAndReverseText();
        }

        internal void SwapDirectionAndReverseText()
        {
            if (_closing || _isVoiceRecording) return;

            TranslationDirection nextDirection;
            if (_selectedDirection == TranslationDirection.ChineseToEnglish)
            {
                nextDirection = TranslationDirection.EnglishToChinese;
            }
            else if (_selectedDirection == TranslationDirection.EnglishToChinese)
            {
                nextDirection = TranslationDirection.ChineseToEnglish;
            }
            else
            {
                nextDirection = _lastAppliedDirection == TranslationDirection.ChineseToEnglish
                    ? TranslationDirection.EnglishToChinese
                    : (_lastAppliedDirection == TranslationDirection.EnglishToChinese
                        ? TranslationDirection.ChineseToEnglish
                        : TranslationDirection.EnglishToChinese);
            }

            SetSelectedDirection(nextDirection);

            string existingTranslation = (TranslationText.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(existingTranslation))
            {
                _debounceTimer.Stop();
                InvalidateCurrentTranslation();
                _suppressTextChanged = true;
                InputText.Text = existingTranslation;
                InputText.CaretIndex = InputText.Text.Length;
                _suppressTextChanged = false;
                _turnId = Guid.NewGuid();
                _ = TranslateCurrentAsync(triggerAutoSpeak: false);
            }
            else if (!string.IsNullOrWhiteSpace(InputText.Text))
            {
                _debounceTimer.Stop();
                InvalidateCurrentTranslation();
                _turnId = Guid.NewGuid();
                _ = TranslateCurrentAsync(triggerAutoSpeak: false);
            }
            else
            {
                StatusText.Text = nextDirection == TranslationDirection.ChineseToEnglish
                    ? "已切换为 中 → 英"
                    : "已切换为 英 → 中";
            }
        }

        internal void SetSelectedDirection(TranslationDirection direction)
        {
            _selectedDirection = direction;
            _suppressDirectionChanged = true;
            try
            {
                if (AutoDirectionButton != null)
                    AutoDirectionButton.IsChecked = direction == TranslationDirection.Auto;
                if (ZhToEnDirectionButton != null)
                    ZhToEnDirectionButton.IsChecked = direction == TranslationDirection.ChineseToEnglish;
                if (EnToZhDirectionButton != null)
                    EnToZhDirectionButton.IsChecked = direction == TranslationDirection.EnglishToChinese;
            }
            finally
            {
                _suppressDirectionChanged = false;
            }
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
            HideDictionaryCard();
            HideSourceGrammarHintCard();
            UpdateActionButtonsState();

            if (string.IsNullOrWhiteSpace(InputText.Text))
            {
                _turnId = Guid.Empty;
                StatusText.Text = "输入中文或英文，或点击下方麦克风实时翻译";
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
            _ = TranslateCurrentAsync(triggerAutoSpeak: false);
        }

        private void TranslateButton_Click(object sender, RoutedEventArgs e)
        {
            _debounceTimer.Stop();
            if (_turnId == Guid.Empty && !string.IsNullOrWhiteSpace(InputText.Text))
                _turnId = Guid.NewGuid();
            InvalidateCurrentTranslation();
            _ = TranslateCurrentAsync(triggerAutoSpeak: AutoSpeakCheckBox.IsChecked == true);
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

        private void InsertToBoardButton_Click(object sender, RoutedEventArgs e)
        {
            InsertCurrentToWhiteboard();
        }

        internal bool InsertCurrentToWhiteboard()
        {
            if (_services.InsertToWhiteboard == null) return false;
            string source = (InputText.Text ?? string.Empty).Trim();
            string translated = (TranslationText.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(translated)) return false;

            _services.InsertToWhiteboard(source, translated);
            StatusText.Text = "📌 已插入双语卡片到当前白板页";
            return true;
        }

        internal Task TranslateCurrentAsync() => TranslateCurrentAsync(triggerAutoSpeak: false);

        private Task TranslateCurrentAsync(bool triggerAutoSpeak)
        {
            Task task = TranslateCurrentCoreAsync(triggerAutoSpeak);
            TrackActiveTask(task);
            return task;
        }

        private async Task TranslateCurrentCoreAsync(bool triggerAutoSpeak)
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

            K12SafetyDecision safety = K12ContentGuard.CheckTranslationInput(sourceText);
            if (!safety.IsAllowed)
            {
                TranslationText.Text = safety.UserNotice;
                TranslationStatusText.Text = "K12 课堂安全护栏";
                StatusText.Text = "已拦截不适宜课堂内容";
                UpdateActionButtonsState();
                return;
            }
            TranslationDirection direction = _selectedDirection;
            long revision = _revision;
            Guid turnId = _turnId;
            var cancellation = new CancellationTokenSource();
            _activeCancellation = cancellation;
            var request = new TranslationRequest(sourceText, direction, _sessionId, turnId, revision);
            TranslationText.Text = string.Empty;
            TranslationStatusText.Text = string.Empty;
            TranslationStatusText.ToolTip = null;
            HideDictionaryCard();
            HideSourceGrammarHintCard();
            UpdateActionButtonsState();
            StatusText.Text = _isOnlineEnabled != null && _isOnlineEnabled() ? "正在翻译…" : "正在本地翻译…";

            try
            {
                TranslationResult result = await _service.TranslateAsync(request, cancellation.Token);
                if (!IsCurrentResult(result, revision, turnId)) return;
                _lastAppliedDirection = result.Direction;
                TranslationText.Text = result.TranslatedText;
                UpdateWordDictionaryCard(sourceText, result.TranslatedText);

                bool isUntranslatedEcho = result.Status != TranslationStatus.DirectionRequired &&
                    result.Status != TranslationStatus.Unchanged &&
                    TranslationTextCleaner.IsLikelyUntranslatedEcho(sourceText, result.TranslatedText, result.Direction);

                if (!isUntranslatedEcho)
                    UpdateSourceGrammarHintCard(sourceText, result.Direction);

                if (!isUntranslatedEcho &&
                    !string.IsNullOrWhiteSpace(result.TranslatedText) &&
                    result.Status != TranslationStatus.DirectionRequired &&
                    result.Status != TranslationStatus.Unchanged)
                {
                    RecordTranslationHistory(sourceText, result.TranslatedText, result.Direction);
                }
                UpdateActionButtonsState();

                string dirTag = result.Direction == TranslationDirection.ChineseToEnglish
                    ? "中 → 英"
                    : (result.Direction == TranslationDirection.EnglishToChinese ? "英 → 中" : "");
                string dirPrefix = string.IsNullOrEmpty(dirTag) ? string.Empty : dirTag + " · ";

                if (isUntranslatedEcho)
                {
                    StatusText.Text = "原文可能存在拼写错误或无意义内容，未译出有效译文";
                    TranslationStatusText.Text = dirPrefix + "原样返回，请检查原文";
                }
                else
                {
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
                            TranslationStatusText.Text = dirPrefix + "课堂审核短语";
                            break;
                        default:
                            StatusText.Text = "翻译完成";
                            string engineTag = TutorK12Helpers.FormatEngineDisplayTag(result.ProviderName);
                            string providerPart = string.IsNullOrEmpty(engineTag) ? string.Empty : engineTag + " · ";
                            TranslationStatusText.Text = $"{dirPrefix}{providerPart}{result.Elapsed.TotalMilliseconds:F0} ms";
                            break;
                    }
                }

                if (triggerAutoSpeak &&
                    !isUntranslatedEcho &&
                    !string.IsNullOrWhiteSpace(result.TranslatedText) &&
                    result.Status != TranslationStatus.DirectionRequired)
                {
                    await SpeakCurrentTranslationAsync();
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
                UpdateActionButtonsState();
            }
        }

        private void LargeDisplayToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            _largeDisplayMode = LargeDisplayToggle.IsChecked == true;
            InputText.FontSize = _largeDisplayMode ? 26 : 19;
            TranslationText.FontSize = _largeDisplayMode ? 31 : 21;
            TranslationText.LineHeight = _largeDisplayMode ? 44 : 30;
            DictWordText.FontSize = _largeDisplayMode ? 22 : 16;
            DictPhoneticText.FontSize = _largeDisplayMode ? 18 : 14;
            DictTranslationText.FontSize = _largeDisplayMode ? 17 : 13.5;
            DictDefinitionText.FontSize = _largeDisplayMode ? 15 : 12;
            if (SourceGrammarCorrectedText != null)
                SourceGrammarCorrectedText.FontSize = _largeDisplayMode ? 19 : 14;
            if (SourceGrammarExplanationText != null)
                SourceGrammarExplanationText.FontSize = _largeDisplayMode ? 15 : 12;
            StatusText.Text = _largeDisplayMode ? "🔍 已开启大字投屏模式" : "已恢复标准字号";
        }

        internal void UpdateWordDictionaryCard(string sourceText, string translatedText)
        {
            HideDictionaryCard();
            string candidate = ExtractSingleEnglishWord(sourceText);
            if (string.IsNullOrEmpty(candidate))
                candidate = ExtractSingleEnglishWord(translatedText);
            if (string.IsNullOrEmpty(candidate)) return;

            try
            {
                List<BoardEnglishWord> matches = EnglishDictionaryStore.Search(candidate, 3);
                BoardEnglishWord exact = matches.FirstOrDefault(m =>
                    string.Equals(m.Word, candidate, StringComparison.OrdinalIgnoreCase));
                if (exact == null) return;

                _activeDictionaryWord = exact.Word;
                _activeDictionaryEntry = exact;
                DictWordText.Text = exact.Word;
                string exactIpa = EnglishDictionaryStore.NormalizePhoneticToIpa(exact.Phonetic);
                DictPhoneticText.Text = string.IsNullOrWhiteSpace(exactIpa) ? string.Empty : $"/{exactIpa}/";
                DictTranslationText.Text = exact.Translation ?? string.Empty;
                DictDefinitionText.Text = string.IsNullOrWhiteSpace(exact.Definition) ? string.Empty : exact.Definition;
                DictDefinitionText.Visibility = string.IsNullOrWhiteSpace(exact.Definition) ? Visibility.Collapsed : Visibility.Visible;
                SpeakDictWordButton.IsEnabled = _services.CanSpeak;
                if (PinDictFlashcardButton != null)
                    PinDictFlashcardButton.Visibility = _services.InsertWordFlashcard != null ? Visibility.Visible : Visibility.Collapsed;
                WordDictionaryCard.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Offline dictionary lookup in TranslationWindow failed.", ex);
            }
        }

        private void HideDictionaryCard()
        {
            _activeDictionaryWord = null;
            _activeDictionaryEntry = null;
            if (WordDictionaryCard != null)
                WordDictionaryCard.Visibility = Visibility.Collapsed;
        }

        internal void UpdateSourceGrammarHintCard(string sourceText, TranslationDirection direction)
        {
            HideSourceGrammarHintCard();
            if (SourceGrammarHintCard == null || direction != TranslationDirection.EnglishToChinese)
                return;

            string trimmed = (sourceText ?? string.Empty).Trim();
            if (trimmed.Length < 4 || !trimmed.Contains(' '))
                return;

            try
            {
                GrammarFeedbackResult review = SourceGrammarChecker
                    .ReviewAsync(new GrammarFeedbackRequest(trimmed, "TranslationSourceCheck"), CancellationToken.None)
                    .GetAwaiter().GetResult();

                var allIssues = new List<GrammarCorrection>();
                if (review?.Corrections != null)
                    allIssues.AddRange(review.Corrections);

                // Fast (<2ms) offline dictionary spell-check on lowercase non-overlapping words
                EnglishDictionaryStore.AppendOfflineSpellingCorrections(trimmed, allIssues);

                IReadOnlyList<GrammarCorrection> merged = GrammarCorrectionValidator.KeepMatchingRanges(trimmed, allIssues);
                if (merged.Count == 0)
                    return;

                string corrected = GrammarCorrectionValidator.Apply(trimmed, merged);
                if (string.IsNullOrWhiteSpace(corrected) ||
                    string.Equals(corrected.Trim(), trimmed, StringComparison.Ordinal))
                    return;

                _suggestedCorrectedSource = corrected.Trim();
                bool spellingOnly = merged.All(c => c.Category == "拼写");
                string issueKindLabel = spellingOnly ? "拼写错误" : "常见语法/拼写错误";
                SourceGrammarTitleText.Text = merged.Count == 1
                    ? $"⚠️ 检测到英文原句存在 1 处{issueKindLabel}"
                    : $"⚠️ 检测到英文原句存在 {merged.Count} 处{issueKindLabel}";
                SourceGrammarCorrectedText.Text = "建议改为：" + _suggestedCorrectedSource;

                var details = merged.Take(3)
                    .Select(c => $"• [{c.Category}] 「{c.OriginalFragment}」→「{c.SuggestedFragment}」：{c.Explanation}");
                SourceGrammarExplanationText.Text = string.Join("\n", details);
                SourceGrammarHintCard.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Offline source grammar check in TranslationWindow failed.", ex);
            }
        }

        private void HideSourceGrammarHintCard()
        {
            _suggestedCorrectedSource = null;
            if (SourceGrammarHintCard != null)
                SourceGrammarHintCard.Visibility = Visibility.Collapsed;
        }

        private void ApplyGrammarCorrectionButton_Click(object sender, RoutedEventArgs e)
        {
            ApplySuggestedSourceCorrectionAndRetranslate();
        }

        internal bool ApplySuggestedSourceCorrectionAndRetranslate()
        {
            if (_closing || _isVoiceRecording || string.IsNullOrWhiteSpace(_suggestedCorrectedSource))
                return false;

            string corrected = _suggestedCorrectedSource;
            _debounceTimer.Stop();
            InvalidateCurrentTranslation();
            HideSourceGrammarHintCard();
            _suppressTextChanged = true;
            InputText.Text = corrected;
            InputText.CaretIndex = InputText.Text.Length;
            _suppressTextChanged = false;
            _turnId = Guid.NewGuid();
            _ = TranslateCurrentAsync(triggerAutoSpeak: false);
            return true;
        }

        internal bool PinActiveDictionaryWordAsFlashcard()
        {
            if (_activeDictionaryEntry == null || _services.InsertWordFlashcard == null) return false;
            var data = new WordFlashcardData
            {
                Word = _activeDictionaryEntry.Word,
                Phonetic = EnglishDictionaryStore.NormalizePhoneticToIpa(_activeDictionaryEntry.Phonetic),
                Translation = _activeDictionaryEntry.Translation,
                Definition = _activeDictionaryEntry.Definition,
                ShowingBack = false
            };
            _services.InsertWordFlashcard(data);
            StatusText.Text = $"🃏 已生成「{data.Word}」可翻面单词闪卡到白板！";
            return true;
        }

        private void PinDictFlashcardButton_Click(object sender, RoutedEventArgs e)
        {
            PinActiveDictionaryWordAsFlashcard();
        }

        private static string ExtractSingleEnglishWord(string text)
        {
            string cleaned = (text ?? string.Empty).Trim().Trim('.', '!', '?', ',', ';', ':', '"', '\'', '(', ')');
            if (cleaned.Length == 0 || cleaned.Contains(' ') || cleaned.Contains('\n'))
                return string.Empty;
            return EnglishDictionaryStore.IsValidQuery(cleaned) ? cleaned : string.Empty;
        }

        private void SpeakDictWordButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_activeDictionaryWord) || !_services.CanSpeak) return;
            _ = SpeakSpecificTextAsync(_activeDictionaryWord);
        }

        internal int HistoryCount => _historyItems.Count;

        private void RecordTranslationHistory(string source, string translated, TranslationDirection direction)
        {
            string s = (source ?? string.Empty).Trim();
            string t = (translated ?? string.Empty).Trim();
            if (s.Length == 0 || t.Length == 0) return;

            _historyItems.RemoveAll(item =>
                string.Equals(item.Source, s, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Translated, t, StringComparison.OrdinalIgnoreCase));
            _historyItems.Insert(0, new TranslationHistoryItem(s, t, direction));
            while (_historyItems.Count > 12)
                _historyItems.RemoveAt(_historyItems.Count - 1);

            RenderTranslationHistoryStrip();
        }

        private void RenderTranslationHistoryStrip()
        {
            if (TranslationHistoryPanel == null || TranslationHistoryBar == null) return;
            TranslationHistoryPanel.Children.Clear();
            if (_historyItems.Count == 0)
            {
                TranslationHistoryBar.Visibility = Visibility.Collapsed;
                return;
            }

            var btnStyle = (Style)FindResource("SoftActionButton");
            foreach (TranslationHistoryItem item in _historyItems)
            {
                string shortSrc = item.Source.Length > 14 ? item.Source.Substring(0, 13) + "…" : item.Source;
                string shortDst = item.Translated.Length > 18 ? item.Translated.Substring(0, 17) + "…" : item.Translated;
                var pill = new Button
                {
                    Content = $"{shortSrc} → {shortDst}",
                    Style = btnStyle,
                    Height = 28,
                    FontSize = 11.5,
                    Padding = new Thickness(9, 0, 9, 0),
                    Margin = new Thickness(0, 0, 6, 0),
                    ToolTip = $"原文：{item.Source}\n译文：{item.Translated}\n（点击快速回填）"
                };
                TranslationHistoryItem captured = item;
                pill.Click += (s, e) => RestoreHistoryItem(captured);
                TranslationHistoryPanel.Children.Add(pill);
            }
            TranslationHistoryBar.Visibility = Visibility.Visible;
        }

        private void RestoreHistoryItem(TranslationHistoryItem item)
        {
            if (item == null || _closing || _isVoiceRecording) return;
            _debounceTimer.Stop();
            InvalidateCurrentTranslation();
            _suppressTextChanged = true;
            InputText.Text = item.Source;
            InputText.CaretIndex = InputText.Text.Length;
            _suppressTextChanged = false;
            _lastAppliedDirection = item.Direction;
            TranslationText.Text = item.Translated;
            TranslationStatusText.Text = "历史记录回填";
            StatusText.Text = "已恢复历史翻译，可朗读或插入白板";
            UpdateWordDictionaryCard(item.Source, item.Translated);
            UpdateSourceGrammarHintCard(item.Source, item.Direction);
            UpdateActionButtonsState();
        }

        internal CompanionDockMode DockMode => _dockMode;

        internal void SetDockMode(CompanionDockMode mode)
        {
            _dockMode = mode;
            if (mode == CompanionDockMode.MinimizedToOrb)
            {
                Hide();
                _services.OnMinimizedToOrb?.Invoke();
                return;
            }

            _suppressDockToggle = true;
            try
            {
                if (DockRightToggleButton != null)
                    DockRightToggleButton.IsChecked = mode == CompanionDockMode.DockedRight;
            }
            finally
            {
                _suppressDockToggle = false;
            }

            if (mode == CompanionDockMode.DockedRight)
                WindowDockLayoutHelper.ApplyDockedRight(this, Owner, widthRatio: 0.42);
            else
                WindowDockLayoutHelper.ApplyFloatingCenter(this, Owner, 780, 720);
        }

        private void DockRightToggleButton_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressDockToggle || _closing) return;
            SetDockMode(DockRightToggleButton.IsChecked == true
                ? CompanionDockMode.DockedRight
                : CompanionDockMode.FloatingCenter);
        }

        private void MinimizeToOrbButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            SetDockMode(CompanionDockMode.MinimizedToOrb);
        }

        private void SwitchToTutorButton_Click(object sender, RoutedEventArgs e)
        {
            _services.OpenTutorWindow?.Invoke();
        }

        private void SendToTutorPracticeButton_Click(object sender, RoutedEventArgs e)
        {
            SendCurrentEnglishToTutorPractice();
        }

        internal bool SendCurrentEnglishToTutorPractice()
        {
            if (_services.SendToTutorPractice == null) return false;
            bool usedCorrected = !string.IsNullOrWhiteSpace(_suggestedCorrectedSource) &&
                                 ContainsAsciiLetters(_suggestedCorrectedSource);
            string english = usedCorrected ? _suggestedCorrectedSource : ResolveBestEnglishSentenceForPractice();
            if (string.IsNullOrEmpty(english)) return false;
            _services.SendToTutorPractice(english);
            StatusText.Text = usedCorrected
                ? "🎯 已自动按改正句送入 AI 英语外教跟读打分"
                : "🎯 已送入 AI 英语外教跟读打分";
            return true;
        }

        private string ResolveBestEnglishSentenceForPractice()
        {
            string translated = (TranslationText?.Text ?? string.Empty).Trim();
            string source = (InputText?.Text ?? string.Empty).Trim();
            if (ContainsAsciiLetters(translated)) return translated;
            if (ContainsAsciiLetters(source)) return source;
            return string.Empty;
        }

        private static bool ContainsAsciiLetters(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
            }
            return false;
        }

        private void UpdateActionButtonsState()
        {
            bool hasTranslation = !string.IsNullOrWhiteSpace(TranslationText?.Text);
            if (SpeakTranslationButton != null)
                SpeakTranslationButton.IsEnabled = _isSpeakingTranslation || (hasTranslation && _services.CanSpeak);
            if (InsertToBoardButton != null)
                InsertToBoardButton.IsEnabled = hasTranslation && _services.InsertToWhiteboard != null;
            if (SendToTutorPracticeButton != null)
                SendToTutorPracticeButton.IsEnabled = _services.SendToTutorPractice != null &&
                    !string.IsNullOrEmpty(ResolveBestEnglishSentenceForPractice());
            if (CopyButton != null)
                CopyButton.IsEnabled = hasTranslation;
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
            CancelVoiceIfActive();
            StopTranslationPlayback();
            _isImeComposing = false;
            _debounceTimer.Stop();
            InvalidateCurrentTranslation();
            _suppressTextChanged = true;
            InputText.Clear();
            _suppressTextChanged = false;
            _turnId = Guid.Empty;
            _lastAppliedDirection = TranslationDirection.Auto;
            TranslationText.Text = string.Empty;
            TranslationStatusText.Text = string.Empty;
            TranslationStatusText.ToolTip = null;
            HideDictionaryCard();
            HideSourceGrammarHintCard();
            StatusText.Text = "输入中文或英文，或点击下方麦克风实时翻译";
            UpdateActionButtonsState();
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
                if (_isVoiceRecording)
                {
                    CancelVoiceIfActive();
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
            IDisposable queueSubscription = _translationQueueSubscription;
            _translationQueueSubscription = null;
            try { queueSubscription?.Dispose(); } catch { }
            _cleanupTask ??= DisposeVoiceFeaturesAsync();
            TextCompositionManager.RemovePreviewTextInputStartHandler(InputText, InputText_PreviewTextInputStart);
            TextCompositionManager.RemovePreviewTextInputUpdateHandler(InputText, InputText_PreviewTextInputUpdate);
            TextCompositionManager.RemovePreviewTextInputHandler(InputText, InputText_PreviewTextInput);
        }
    }
}

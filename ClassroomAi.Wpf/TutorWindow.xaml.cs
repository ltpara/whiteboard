using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Safety;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.Sherpa;
using ClassroomAi.SystemSpeech;
using ClassroomAi.Windows;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClassroomAi.Wpf
{
    public partial class TutorWindow : Window
    {
        private static readonly Brush MicIdleBrush = Freeze(new SolidColorBrush(Color.FromRgb(37, 99, 235)));
        private static readonly Brush MicRecordingBrush = Freeze(new SolidColorBrush(Color.FromRgb(239, 68, 68)));
        private static readonly Brush MicSpeakingBrush = Freeze(new SolidColorBrush(Color.FromRgb(249, 115, 22)));
        private static readonly Brush MicBusyBrush = Freeze(new SolidColorBrush(Color.FromRgb(100, 116, 139)));
        private static readonly Brush PulseBlueBrush = Freeze(new SolidColorBrush(Color.FromArgb(44, 37, 99, 235)));
        private static readonly Brush PulseRedBrush = Freeze(new SolidColorBrush(Color.FromArgb(56, 239, 68, 68)));
        private static readonly Brush WaveNormalBrush = Freeze(new SolidColorBrush(Color.FromRgb(37, 99, 235)));
        private static readonly Brush WaveClipBrush = Freeze(new SolidColorBrush(Color.FromRgb(239, 68, 68)));

        private static readonly Brush TutorBubbleBg = Freeze(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
        private static readonly Brush TutorBubbleBorder = Freeze(new SolidColorBrush(Color.FromRgb(226, 232, 240)));
        private static readonly Brush StudentBubbleBg = Freeze(new SolidColorBrush(Color.FromRgb(239, 246, 255)));
        private static readonly Brush StudentBubbleBorder = Freeze(new SolidColorBrush(Color.FromRgb(191, 219, 254)));
        private static readonly Brush TeacherBubbleBg = Freeze(new SolidColorBrush(Color.FromRgb(255, 247, 237)));
        private static readonly Brush TeacherBubbleBorder = Freeze(new SolidColorBrush(Color.FromRgb(254, 215, 170)));
        private static readonly Brush GrammarCardBg = Freeze(new SolidColorBrush(Color.FromRgb(255, 251, 235)));
        private static readonly Brush GrammarCardBorder = Freeze(new SolidColorBrush(Color.FromRgb(252, 211, 77)));
        private static readonly Brush GrammarTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(146, 64, 14)));
        private static readonly Brush ErrorCardBg = Freeze(new SolidColorBrush(Color.FromRgb(254, 242, 242)));
        private static readonly Brush ErrorCardBorder = Freeze(new SolidColorBrush(Color.FromRgb(248, 113, 113)));
        private static readonly Brush ErrorAccentBarBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 38, 38)));
        private static readonly Brush ErrorTitleBrush = Freeze(new SolidColorBrush(Color.FromRgb(185, 28, 28)));
        private static readonly Brush ErrorBodyBrush = Freeze(new SolidColorBrush(Color.FromRgb(127, 29, 29)));
        private static readonly Brush ErrorWrongBg = Freeze(new SolidColorBrush(Color.FromRgb(254, 226, 226)));
        private static readonly Brush ErrorFixBg = Freeze(new SolidColorBrush(Color.FromRgb(220, 252, 231)));
        private static readonly Brush SuccessBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(240, 253, 244)));
        private static readonly Brush SuccessBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(134, 239, 172)));
        private static readonly Brush SuccessTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(21, 128, 61)));
        private static readonly Brush MissBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 251, 235)));
        private static readonly Brush MissBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(251, 191, 36)));
        private static readonly Brush MissTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(180, 83, 9)));
        private static readonly Brush PrimaryTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(30, 41, 59)));
        private static readonly Brush SecondaryTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(100, 116, 139)));
        private static readonly Brush TranslationTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(29, 78, 216)));
        private static readonly Brush EditBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(147, 197, 253)));
        private static readonly Brush DividerBrush = Freeze(new SolidColorBrush(Color.FromRgb(226, 232, 240)));
        private static readonly Brush MicReadyGreen = Freeze(new SolidColorBrush(Color.FromRgb(34, 197, 94)));
        private static readonly Brush MicWarnAmber = Freeze(new SolidColorBrush(Color.FromRgb(245, 158, 11)));
        private static readonly Brush MicErrorRed = Freeze(new SolidColorBrush(Color.FromRgb(244, 63, 94)));
        private static readonly Brush DiffWrongBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 38, 38)));
        private static readonly Brush DiffFixBrush = Freeze(new SolidColorBrush(Color.FromRgb(21, 128, 61)));
        private static readonly Brush BadgePluralBg = Freeze(new SolidColorBrush(Color.FromRgb(219, 234, 254)));
        private static readonly Brush BadgePluralFg = Freeze(new SolidColorBrush(Color.FromRgb(29, 78, 216)));
        private static readonly Brush BadgeTenseBg = Freeze(new SolidColorBrush(Color.FromRgb(237, 233, 254)));
        private static readonly Brush BadgeTenseFg = Freeze(new SolidColorBrush(Color.FromRgb(109, 40, 217)));
        private static readonly Brush BadgePrepBg = Freeze(new SolidColorBrush(Color.FromRgb(255, 237, 213)));
        private static readonly Brush BadgePrepFg = Freeze(new SolidColorBrush(Color.FromRgb(194, 65, 12)));
        private static readonly Brush BadgeOtherBg = Freeze(new SolidColorBrush(Color.FromRgb(204, 251, 241)));
        private static readonly Brush BadgeOtherFg = Freeze(new SolidColorBrush(Color.FromRgb(15, 118, 110)));

        private static readonly double[] WaveBarWeights = { 0.45, 0.72, 0.95, 0.65, 1.0, 0.78, 0.88, 0.60, 0.42 };
        private const int RecordingSafetyLimitSeconds = 600;

        private readonly TutorWindowServices _services;
        private readonly RuleBasedGrammarFeedbackService _instantRuleGrammar =
            new RuleBasedGrammarFeedbackService(GrammarRuleMode.StrictHighPrecision);
        private readonly List<ConversationHistoryEntry> _history = new List<ConversationHistoryEntry>();
        private readonly List<MessageCard> _cards = new List<MessageCard>();
        private readonly List<Task> _backgroundTasks = new List<Task>();
        private readonly Border[] _waveBars;
        private readonly DispatcherTimer _previewTimer;
        private readonly DispatcherTimer _playbackTimer;
        private readonly DispatcherTimer _recordingLimitTimer;
        private readonly DispatcherTimer _recordingClockTimer;
        private ScenarioOption[] _scenarios;

        private IReadOnlyList<double> _speechLevels;
        private bool _processingTurn;
        private bool _isRestarting;
        private readonly CancellationTokenSource _windowCancellation = new CancellationTokenSource();
        private CancellationTokenSource _sessionCancellation = new CancellationTokenSource();
        private CancellationTokenSource _turnCancellation;
        private CancellationTokenSource _activeSpeechCancellation;
        private CancellationTokenSource _previewCancellation;
        private CancellationTokenSource _translationToggleCancellation;
        private CancellationTokenSource _replyHintCancellation;
        private MessageCard _activeTurnStudentCard;
        private PendingVoiceReview _pendingVoiceReview;
        private bool _turnCancelledByUser;
        private bool _playbackInterruptedByUser;
        private IAudioCaptureService _audioCapture;
        private Task _previewTask = Task.CompletedTask;
        private Guid _sessionId = Guid.NewGuid();
        private DateTime _recordingStartedUtc;
        private string _classroomTopic;
        private string _practiceReference;
        private long _practiceRevision;
        private string _recordingStudentName;
        private string _recordingPracticeReference;
        private long _recordingPracticeRevision;
        private Guid _recordingPkRoundId;
        private ClassroomRole _recordingRole;
        private SpeechLanguage _recordingLanguage;
        private SpeechLanguage _selectedLanguage = SpeechLanguage.English;
        private ClassroomRole _selectedRole = ClassroomRole.Student;
        private TutorDifficultyLevel _difficulty = TutorDifficultyLevel.Intermediate;
        private int _energyStars;
        private bool _largeTextMode;
        private bool _hintsExpanded = true;
        private string[] _latestHints = Array.Empty<string>();
        private string _activeTutorName = "Emma";
        private RecordButtonVisualState _recordButtonState = RecordButtonVisualState.Idle;
        private int _activeDeviceNumber = -1;
        private int _wavePhase;
        private bool _closing;
        private bool _isCalibrating;
        private bool _hasSenseVoiceModel;
        private bool _hasChineseSpeechModel;
        private bool _hasEnglishSpeechModel;
        private bool _hasTutorModel;
        private bool _tutorReplyInProgress;
        private bool _speechWarmupCompleted;
        private string _speechWarmupError;
        private bool _localTutorWarmupPending;
        private bool _localTutorWarmupReady;
        private string _lastSpeechEngineName;
        private bool _lastSpeechUsedFallback;
        private string _lastSpeechFallbackReason;
        private bool _holdPointerActive;

        internal bool IsTutorReplyInProgress => _tutorReplyInProgress || _processingTurn;
        private int? _capturedTouchDeviceId;
        private bool _ignoreNextRecordClick;
        private bool _suppressDeviceChanged;
        private bool _suppressOnlineModeChanged;
        private bool _isInitializing = true;

        public TutorWindow(TutorWindowServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            InitializeComponent();
            TutorDockLayoutHelper.FitOnFirstShow(this);

            _waveBars = new[]
            {
                WaveBar0, WaveBar1, WaveBar2, WaveBar3, WaveBar4,
                WaveBar5, WaveBar6, WaveBar7, WaveBar8
            };
            _classroomTopic = _services.ClassroomTopic ?? string.Empty;
            _scenarios = BuildScenarios(_classroomTopic, _difficulty);

            CheckOptionalModels();
            InitializeSelectors();
            InitializePronunciationSettingsSection();
            InitializeClassroomInteractionControls();
            RefreshMicrophones();
            if (_services.OpenTranslationSettings != null)
                TranslationSettingsButton.Visibility = Visibility.Visible;

            _previewTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(1300)
            };
            _previewTimer.Tick += PreviewTimer_Tick;

            _recordingLimitTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(RecordingSafetyLimitSeconds)
            };
            _recordingLimitTimer.Tick += RecordingLimitTimer_Tick;

            _recordingClockTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _recordingClockTimer.Tick += RecordingClockTimer_Tick;

            // 40 ms = 25 Hz, matching AudioWaveform.GetRmsEnvelope's 25 fps blocks so every
            // envelope sample reaches the avatar's lip sync without being skipped or held.
            _playbackTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(40)
            };
            _playbackTimer.Tick += PlaybackTimer_Tick;

            _isInitializing = false;
            ApplyCharacterForCurrentVoice();
            UpdateSceneDecoration();
            UpdateEnergyStarDisplay();
            SetWelcomeState();
            UpdateAudioQualityStatus();
            UpdateFeatureReadiness();
            ApplyRecordButtonVisual(RecordButtonVisualState.Idle);
            StartSpeechWarmupInBackground();
            StartLocalTutorWarmupInBackground();
        }

        private void StartLocalTutorWarmupInBackground()
        {
            if (!_hasTutorModel || _closing) return;
            if (_services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled()) return;
            if (_localTutorWarmupPending || _localTutorWarmupReady) return;

            if (_services.WarmUpLocalTutorAsync != null)
            {
                _localTutorWarmupPending = true;
                UpdateLocalTutorWarmupStatusIfIdle();
                CancellationToken token = _windowCancellation.Token;
                // Intentionally detached from _backgroundTasks so session resets ("新对话") never stall
                // waiting for cold GGUF loading; window shutdown cancels token and MainWindow disposal
                // cleanly shuts down the shared worker process.
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _services.WarmUpLocalTutorAsync(token).ConfigureAwait(false);
                        if (_closing || token.IsCancellationRequested) return;
                        _ = Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_closing || token.IsCancellationRequested) return;
                            _localTutorWarmupPending = false;
                            _localTutorWarmupReady = true;
                            UpdateLocalTutorWarmupStatusIfIdle();
                        }));
                    }
                    catch (OperationCanceledException)
                    {
                        _localTutorWarmupPending = false;
                    }
                    catch (ObjectDisposedException)
                    {
                        _localTutorWarmupPending = false;
                    }
                    catch (Exception exception)
                    {
                        ClassroomAiLog.Error("Background local tutor warm-up failed.", exception);
                        if (_closing || token.IsCancellationRequested) return;
                        _ = Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_closing || token.IsCancellationRequested) return;
                            _localTutorWarmupPending = false;
                            UpdateLocalTutorWarmupStatusIfIdle();
                        }));
                    }
                });
                return;
            }

            if (_services.WarmUpLocalTutor == null) return;
            try
            {
                _services.WarmUpLocalTutor();
            }
            catch (Exception exception)
            {
                ClassroomAiLog.Error("Background local tutor warm-up failed.", exception);
            }
        }

        private void UpdateLocalTutorWarmupStatusIfIdle()
        {
            if (_closing || _processingTurn || _tutorReplyInProgress || _isCalibrating || _isRestarting)
                return;
            if (_audioCapture != null && _audioCapture.IsRecording)
                return;
            if (_selectedRole != ClassroomRole.Student)
                return;
            if (_services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled())
                return;
            if (!HasAnySpeechModel || !HasEnglishAsr || !HasTutorEngine ||
                !_services.HasEnglishSpeechVoice || MicrophoneSelector.Items.Count == 0)
                return;

            SessionStatusText.Text = FormatIdleStudentReadyStatus();
        }

        private string FormatIdleStudentReadyStatus()
        {
            bool isOnline = _services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled();
            if (!isOnline && _localTutorWarmupPending)
                return "外教正在准备，可直接点击下方蓝色麦克风开始对话…";
            if (!isOnline && _localTutorWarmupReady)
                return $"外教已准备好，点击下方蓝色麦克风与 {_activeTutorName} 对话吧！";
            return $"点击下方蓝色麦克风，直接开口与 {_activeTutorName} 对话吧！";
        }

        private void StartSpeechWarmupInBackground()
        {
            if (!(_services.SpeechSynthesis is ISpeechSynthesisWarmup warmup)) return;
            CancellationToken token = _windowCancellation.Token;
            Task warmupTask = Task.Run(async () =>
            {
                try
                {
                    await warmup.WarmUpAsync(token).ConfigureAwait(false);
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_closing) return;
                        _speechWarmupCompleted = true;
                        UpdateSpeechEngineStatus();
                    });
                }
                catch (OperationCanceledException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception exception)
                {
                    ClassroomAiLog.Error("Background neural speech warm-up failed.", exception);
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_closing) return;
                        _speechWarmupError = exception.Message;
                        UpdateSpeechEngineStatus();
                    });
                }
            });
            _backgroundTasks.Add(warmupTask);
        }

        private static ScenarioOption[] BuildScenarios(string courseTitle, TutorDifficultyLevel difficulty = TutorDifficultyLevel.Intermediate)
        {
            string freeTopic = string.IsNullOrWhiteSpace(courseTitle)
                ? "everyday English conversation"
                : courseTitle.Trim();
            string freeLabel = string.IsNullOrWhiteSpace(courseTitle)
                ? "自由对话"
                : "当前课件 · " + (courseTitle.Length > 10 ? courseTitle.Substring(0, 10) + "…" : courseTitle);

            if (difficulty == TutorDifficultyLevel.Beginner)
            {
                return new[]
                {
                    new ScenarioOption(freeLabel, freeTopic, new[]
                    {
                        "Hello! Nice to meet you.",
                        "My name is Tom.",
                        "How are you today?",
                        "I like English!"
                    }),
                    new ScenarioOption("🌱 问候与自我介绍", "simple greetings, names, and age for young kids", new[]
                    {
                        "Hi! My name is Lily.",
                        "I am eight years old.",
                        "Good morning! How are you?",
                        "I am fine, thank you!"
                    }),
                    new ScenarioOption("🍎 颜色、数字与水果", "colors, numbers 1 to 10, and favorite fruits", new[]
                    {
                        "I like red apples!",
                        "I have three yellow bananas.",
                        "What color do you like?",
                        "My favorite fruit is orange."
                    }),
                    new ScenarioOption("🐼 动物与我的家人", "cute animals, pets, and family members", new[]
                    {
                        "I like cute pandas!",
                        "I have a little dog.",
                        "This is my mother and father.",
                        "Look at the big elephant!"
                    }),
                    new ScenarioOption("☀️ 天气与小校园", "simple weather and classroom objects", new[]
                    {
                        "It is sunny today!",
                        "This is my blue pencil.",
                        "I have a new schoolbag.",
                        "Let's read a book!"
                    })
                };
            }

            if (difficulty == TutorDifficultyLevel.HighSchool)
            {
                return new[]
                {
                    new ScenarioOption(freeLabel, freeTopic, new[]
                    {
                        "Let's discuss an engaging topic at a senior high school level.",
                        "Could you challenge me with an open-ended question?",
                        "I'd like to practice expressing opinions with clear reasons.",
                        "Let's simulate a Gaokao English speaking interview."
                    }),
                    new ScenarioOption("🎓 高考听说与观点阐述", "senior high school English oral exam and structured opinion speaking", new[]
                    {
                        "In my opinion, developing good study habits is more important than memorizing facts.",
                        "Could you ask me a typical high school oral exam question?",
                        "On the one hand it saves time, but on the other hand it has drawbacks.",
                        "What strategies help students speak more logically under exam pressure?"
                    }),
                    new ScenarioOption("🤖 人工智能与科技伦理", "artificial intelligence, digital life, and future technology ethics", new[]
                    {
                        "Artificial intelligence is transforming education, yet human teachers remain irreplaceable.",
                        "Do you think AI tools help students think deeper or become overly dependent?",
                        "How should teenagers protect their privacy in the digital era?",
                        "I believe technology works best when it amplifies human creativity."
                    }),
                    new ScenarioOption("🌿 可持续发展与社会议题", "climate change, sustainable cities, and social responsibility", new[]
                    {
                        "Addressing climate change requires both government policy and individual action.",
                        "What practical steps can high school students take to live more sustainably?",
                        "Volunteering in local communities helps us understand real social challenges.",
                        "How can cities balance rapid economic growth with environmental protection?"
                    }),
                    new ScenarioOption("🌐 跨文化交流与大学规划", "cross-cultural communication, global perspectives, and university major planning", new[]
                    {
                        "I'm interested in studying computer science because I enjoy solving real-world problems.",
                        "How can we introduce traditional Chinese culture clearly to international friends?",
                        "Learning a foreign language opens a window to different ways of thinking.",
                        "What skills matter most when preparing for university life?"
                    })
                };
            }

            if (difficulty == TutorDifficultyLevel.Advanced)
            {
                return new[]
                {
                    new ScenarioOption(freeLabel, freeTopic, new[]
                    {
                        "Let's have a junior-high English conversation.",
                        "Could you ask me a thought-provoking question?",
                        "What topic should we discuss today?",
                        "I want to practice speaking fluently."
                    }),
                    new ScenarioOption("🎯 中考情景交际模拟", "junior high school oral exam situational Q&A", new[]
                    {
                        "Excuse me, could you tell me how to get to the city library?",
                        "I would like to volunteer for the school English festival.",
                        "Could you give me some advice on improving my speaking?",
                        "What do you think is the best way to prepare for exams?"
                    }),
                    new ScenarioOption("🏫 校园生活与社团", "junior high school clubs, study habits, and teamwork", new[]
                    {
                        "I joined the science club because I love experiments.",
                        "How do you balance homework and hobbies?",
                        "Working in a team taught me how to communicate better.",
                        "My favorite teacher always encourages us to think independently."
                    }),
                    new ScenarioOption("🌍 环保、健康与科技", "environmental protection, healthy lifestyle, and AI technology", new[]
                    {
                        "We should recycle plastic bottles to protect the earth.",
                        "Getting enough sleep and exercise keeps us energetic.",
                        "How will artificial intelligence change future classrooms?",
                        "Going to school by bike helps reduce air pollution."
                    }),
                    new ScenarioOption("✈️ 文化旅行与未来梦想", "travel experiences, Chinese festivals, and future career dreams", new[]
                    {
                        "I visited Beijing last summer and climbed the Great Wall.",
                        "Spring Festival is my favorite traditional holiday in China.",
                        "In the future, I dream of becoming an engineer.",
                        "Have you ever tried traditional Chinese food?"
                    })
                };
            }

            return new[]
            {
                new ScenarioOption(freeLabel, freeTopic, new[]
                {
                    "Hello! Nice to meet you.",
                    "Can you ask me a simple English question?",
                    "Let's practice everyday conversation.",
                    "What's the weather like today?"
                }),
                new ScenarioOption("日常问候与介绍", "greetings and self-introduction", new[]
                {
                    "Hi! My name is Tom. What is your name?",
                    "Good morning! How are you today?",
                    "I am a student. I like learning English.",
                    "Nice to meet you! Where are you from?"
                }),
                new ScenarioOption("校园与课堂生活", "school life and favorite subjects", new[]
                {
                    "My favorite subject is English.",
                    "What classes do we have today?",
                    "I like reading books in the library.",
                    "Can we talk about school life?"
                }),
                new ScenarioOption("兴趣爱好与周末", "hobbies and weekend activities", new[]
                {
                    "I like playing basketball after school.",
                    "What do you like to do on weekends?",
                    "My favorite animal is the panda.",
                    "I went to the park yesterday."
                }),
                new ScenarioOption("点餐与购物情景", "ordering food at a restaurant or shopping", new[]
                {
                    "I would like an apple and some juice, please.",
                    "How much is this pencil?",
                    "What is your favorite food?",
                    "Can I see the menu, please?"
                }),
                new ScenarioOption("四季、节日与出行", "seasons, holidays, traveling and asking for directions", new[]
                {
                    "My favorite season is spring because it is warm.",
                    "Excuse me, where is the nearest subway station?",
                    "I want to visit London one day.",
                    "How do I get to the museum?"
                })
            };
        }

        private void InitializeSelectors()
        {
            ScenarioSelector.ItemsSource = _scenarios;
            ScenarioSelector.DisplayMemberPath = nameof(ScenarioOption.Label);
            ScenarioSelector.SelectedIndex = 0;

            StudentRoleRadio.IsChecked = true;
            _selectedRole = ClassroomRole.Student;

            bool supportsAuto = _hasSenseVoiceModel || (_hasChineseSpeechModel && _hasEnglishSpeechModel);
            bool supportsChinese = _hasSenseVoiceModel || _hasChineseSpeechModel;
            bool supportsEnglish = _hasSenseVoiceModel || _hasEnglishSpeechModel;

            LangAutoRadio.Visibility = supportsAuto ? Visibility.Visible : Visibility.Collapsed;
            LangEnglishRadio.Visibility = supportsEnglish ? Visibility.Visible : Visibility.Collapsed;
            LangChineseRadio.Visibility = supportsChinese ? Visibility.Visible : Visibility.Collapsed;

            if (supportsEnglish)
            {
                _selectedLanguage = SpeechLanguage.English;
                LangEnglishRadio.IsChecked = true;
            }
            else if (supportsChinese)
            {
                _selectedLanguage = SpeechLanguage.Chinese;
                LangChineseRadio.IsChecked = true;
            }
            else
            {
                _selectedLanguage = SpeechLanguage.Auto;
                LangAutoRadio.IsChecked = true;
            }

            PlacementSelector.ItemsSource = new[]
            {
                new PlacementOption("近讲 · 5–15 厘米", "近讲 · 5–15 厘米"),
                new PlacementOption("桌面 · 30–60 厘米", "桌面 · 30–60 厘米"),
                new PlacementOption("教室远距离", "教室远距离")
            };
            PlacementSelector.DisplayMemberPath = nameof(PlacementOption.Label);
            PlacementSelector.SelectedValuePath = nameof(PlacementOption.Value);
            PlacementSelector.SelectedIndex = 0;

            TutorVoicePreset[] chinesePresets = _services.HasDedicatedChineseSpeechModel
                ? TutorVoiceSettingsStore.KokoroV11ChinesePresets
                : TutorVoiceSettingsStore.KokoroChinesePresets;
            VoicePresetSelector.ItemsSource = TutorVoiceSettingsStore.KokoroPresets;
            ChineseVoicePresetSelector.ItemsSource = chinesePresets;
            if (_services.VoiceSettings != null)
            {
                TutorVoiceSettings currentVoice = _services.VoiceSettings.Load();
                TutorVoicePreset matchEn = TutorVoiceSettingsStore.KokoroPresets
                    .FirstOrDefault(p => p.SpeakerId == currentVoice.SpeakerId)
                    ?? TutorVoiceSettingsStore.KokoroPresets[0];
                TutorVoicePreset matchZh = chinesePresets
                    .FirstOrDefault(p => p.SpeakerId == currentVoice.ChineseSpeakerId);
                if (matchZh == null)
                {
                    matchZh = chinesePresets[0];
                    // Migrate saved Chinese speaker ID cleanly when switching between v1.0 and v1.1-zh.
                    try
                    {
                        _services.VoiceSettings.Save(new TutorVoiceSettings(matchEn.SpeakerId, currentVoice.Speed,
                            matchZh.SpeakerId, currentVoice.SilenceScale));
                    }
                    catch { }
                }
                VoicePresetSelector.SelectedItem = matchEn;
                ChineseVoicePresetSelector.SelectedItem = matchZh;
                VoiceSpeedSlider.Value = Math.Max(VoiceSpeedSlider.Minimum, Math.Min(VoiceSpeedSlider.Maximum, currentVoice.Speed));
                VoiceSpeedValueText.Text = $"{VoiceSpeedSlider.Value:0.00}x";
                VoiceSilenceSlider.Value = currentVoice.SilenceScale;
                VoiceSilenceValueText.Text = $"{VoiceSilenceSlider.Value:0.00}x";
            }
            else
            {
                VoicePresetSelector.SelectedIndex = 0;
                ChineseVoicePresetSelector.SelectedIndex = 0;
                VoiceSpeedSlider.Value = 0.95;
                VoiceSpeedValueText.Text = "0.95x";
            }
            NeuralVoiceControlsPanel.Visibility = _services.HasNeuralSpeechModel ? Visibility.Visible : Visibility.Collapsed;
            UpdateSpeechEngineStatus();
        }

        private void UpdateSpeechEngineStatus(SpeechSynthesisResult speech = null)
        {
            if (DrawerVoiceEngineBanner == null || DrawerVoiceEngineText == null || _closing) return;
            if (speech != null)
            {
                _lastSpeechEngineName = speech.EngineName;
                _lastSpeechUsedFallback = speech.UsedFallback;
                _lastSpeechFallbackReason = speech.FallbackReason;
                if (!speech.UsedFallback && !string.IsNullOrWhiteSpace(speech.EngineName))
                    _speechWarmupError = null;
            }

            DrawerVoiceEngineBanner.Visibility = Visibility.Visible;
            if (_lastSpeechUsedFallback)
                DrawerVoiceEngineText.Text = "本次朗读已降级为 Windows 系统语音，离线神经语音合成失败。";
            else if (!string.IsNullOrWhiteSpace(_lastSpeechEngineName))
                DrawerVoiceEngineText.Text = _lastSpeechEngineName == "Windows 系统语音"
                    ? "当前朗读使用 Windows 系统语音。"
                    : $"当前朗读使用 {_lastSpeechEngineName} 离线神经语音。";
            else if (!string.IsNullOrWhiteSpace(_speechWarmupError))
                DrawerVoiceEngineText.Text = "离线神经语音预热失败，朗读时将尝试恢复或使用系统语音。";
            else if (_services.HasNeuralSpeechModel)
                DrawerVoiceEngineText.Text = _speechWarmupCompleted
                    ? "离线神经语音已就绪，朗读无需联网。"
                    : "已检测到离线神经语音模型，正在准备。";
            else
                DrawerVoiceEngineText.Text = "未检测到离线神经语音模型，当前使用 Windows 系统语音。";
            DrawerVoiceEngineText.ToolTip = _lastSpeechUsedFallback ? _lastSpeechFallbackReason : _speechWarmupError;
        }

        private void RefreshMicrophones()
        {
            _suppressDeviceChanged = true;
            try
            {
                int? previousNumber = (MicrophoneSelector.SelectedItem as AudioInputDevice)?.DeviceNumber;
                IReadOnlyList<AudioInputDevice> devices = WindowsAudioCaptureService.GetInputDevices();
                MicrophoneSelector.ItemsSource = devices;
                if (devices.Count > 0)
                {
                    AudioInputDevice match = previousNumber.HasValue
                        ? devices.FirstOrDefault(d => d.DeviceNumber == previousNumber.Value)
                        : null;
                    MicrophoneSelector.SelectedItem = match ?? devices[0];
                }
            }
            catch (Exception exception)
            {
                SessionStatusText.Text = "无法读取麦克风列表。";
                ClassroomAiLog.Error("Unable to enumerate classroom microphones.", exception);
            }
            finally
            {
                _suppressDeviceChanged = false;
            }
            UpdateFeatureReadiness();
            UpdateAudioQualityStatus();
        }

        private void CheckOptionalModels()
        {
            string asrDirectory = System.IO.Path.Combine(_services.ModelDirectory, "ASR");
            _hasSenseVoiceModel = SenseVoiceSpeechRecognitionOptions.IsModelAvailable(
                System.IO.Path.Combine(asrDirectory, "sensevoice"));
            _hasChineseSpeechModel = HasVoskModel(System.IO.Path.Combine(asrDirectory, "zh"));
            _hasEnglishSpeechModel = HasVoskModel(System.IO.Path.Combine(asrDirectory, "en"));
            string tutorDirectory = System.IO.Path.Combine(_services.ModelDirectory, "Tutor");
            _hasTutorModel = TutorProcessService.HasTutorModelFile(tutorDirectory) ||
                TutorProcessService.HasTutorModelFile(_services.ModelDirectory);
            CheckPronunciationModel();
        }

        private static bool HasVoskModel(string directory)
        {
            return System.IO.File.Exists(System.IO.Path.Combine(directory, "manifest.json")) &&
                System.IO.File.Exists(System.IO.Path.Combine(directory, "am", "final.mdl")) &&
                System.IO.File.Exists(System.IO.Path.Combine(directory, "conf", "model.conf"));
        }

        private bool HasAnySpeechModel => _hasSenseVoiceModel || _hasChineseSpeechModel || _hasEnglishSpeechModel;
        private bool HasEnglishAsr => _hasSenseVoiceModel || _hasEnglishSpeechModel;
        private bool HasChineseAsr => _hasSenseVoiceModel || _hasChineseSpeechModel;
        private bool HasTutorEngine => _hasTutorModel || (_services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled());

        private string CurrentTopic =>
            (ScenarioSelector.SelectedItem as ScenarioOption)?.Topic ?? _classroomTopic;

        public void UpdateClassroomTopic(string topic)
        {
            if (_closing) return;
            string normalized = (topic ?? string.Empty).Trim();
            if (string.Equals(_classroomTopic ?? string.Empty, normalized, StringComparison.Ordinal))
                return;

            _classroomTopic = normalized;
            if (ScenarioSelector == null) return;

            bool prevInit = _isInitializing;
            _isInitializing = true;
            try
            {
                _scenarios = BuildScenarios(_classroomTopic, _difficulty);
                ScenarioSelector.ItemsSource = _scenarios;
                ScenarioSelector.SelectedIndex = 0;
                UpdateSceneDecoration();
                _replyHintCancellation?.Cancel();
                _replyHintCancellation = null;
                if (_cards.Count == 0)
                    SetWelcomeState();
            }
            finally
            {
                _isInitializing = prevInit;
            }
        }

        internal void RefreshTranslationBackendStatus()
        {
            if (_closing) return;
            UpdateFeatureReadiness();
        }

        private void UpdateFeatureReadiness()
        {
            bool hasMicrophone = MicrophoneSelector.Items.Count > 0;
            bool canRecord = hasMicrophone && HasAnySpeechModel;

            if (!_processingTurn && !_tutorReplyInProgress && !_isCalibrating && !_isRestarting &&
                (_audioCapture == null || !_audioCapture.IsRecording))
            {
                RecordButton.IsEnabled = canRecord;
                CalibrateButton.IsEnabled = hasMicrophone;
            }

            string translationDesc = _services.DescribeTranslationBackend != null
                ? _services.DescribeTranslationBackend()
                : string.Empty;
            string translationTag = TutorK12Helpers.FormatOnlineEngineTag(translationDesc);
            bool hasOnlineTranslation = !string.IsNullOrEmpty(translationTag);
            bool hasOnlinePronunciation = !string.IsNullOrEmpty(TutorK12Helpers.FormatOnlineEngineTag(GetPronunciationBackendDescription()));
            bool anyOnline = hasOnlineTranslation || hasOnlinePronunciation;

            EngineBadgeText.Text = anyOnline ? "online" : string.Empty;
            EngineBadgeText.Visibility = anyOnline ? Visibility.Visible : Visibility.Collapsed;
            EngineBadgeText.ToolTip = null;

            string translationDisplayTag = TutorK12Helpers.FormatEngineDisplayTag(translationDesc);
            DrawerTranslationBackendText.Text = translationDisplayTag;
            if (DrawerTranslationBackendBanner != null)
                DrawerTranslationBackendBanner.Visibility = string.IsNullOrEmpty(translationDisplayTag)
                    ? Visibility.Collapsed : Visibility.Visible;
            SyncOnlineModeControls(hasOnlineTranslation);
            UpdateCoursewareContextToggleState();
            UpdatePronunciationReadinessDisplay();

            var messages = new List<string>();
            if (!HasAnySpeechModel)
                messages.Add("离线语音识别模型未安装，可先用键盘输入");
            else if (!HasEnglishAsr)
                messages.Add("英语语音识别模型未安装");
            if (!HasTutorEngine)
                messages.Add("本地外教对话模型未安装，请安装后开始离线对话");
            if (!_services.HasEnglishSpeechVoice)
                messages.Add("无可用英语语音，回复将以字幕显示");
            if (!hasMicrophone)
                messages.Add("未检测到可用麦克风，请连接或启用录音设备，也可用键盘输入");

            if (messages.Count > 0)
            {
                SessionStatusText.Text = string.Join("；", messages) + "。";
                MicReadyDot.Fill = !hasMicrophone ? MicErrorRed : MicWarnAmber;
            }
            else
            {
                SessionStatusText.Text = _selectedRole == ClassroomRole.Student
                    ? FormatIdleStudentReadyStatus()
                    : "当前为教师记录模式，发言将作为后续对话的课堂上下文。";
                MicReadyDot.Fill = MicReadyGreen;
            }

            if (MicrophoneSelector.SelectedItem is AudioInputDevice device)
                MicQuickStatusText.Text = device.Name;
            else
                MicQuickStatusText.Text = "未检测到麦克风";
        }

        // ==================== Top Bar, Scenario & Drawer Handlers ====================

        private void ScenarioSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || _closing) return;
            UpdateSceneDecoration();
            if (_cards.Count == 0)
                SetWelcomeState();
            if (ScenarioSelector.SelectedItem is ScenarioOption scenario)
                SessionStatusText.Text = $"已切换场景「{scenario.Label}」，点击麦克风即可开始对话。";
        }

        private void DifficultyRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || _closing) return;
            float recommendedSpeed;
            if (DifficultyBeginnerRadio.IsChecked == true)
            {
                _difficulty = TutorDifficultyLevel.Beginner;
                _hintsExpanded = true;
                recommendedSpeed = 0.85f;
                if (ShowTranslationsCheckBox.IsChecked != true)
                    ShowTranslationsCheckBox.IsChecked = true;
                SessionStatusText.Text = "🌱 已切换「启蒙难度」：超短句回复 + 慢速 0.85x + 双语字幕 + 开口提示。";
            }
            else if (DifficultyHighSchoolRadio != null && DifficultyHighSchoolRadio.IsChecked == true)
            {
                _difficulty = TutorDifficultyLevel.HighSchool;
                _hintsExpanded = false;
                recommendedSpeed = 1.05f;
                SessionStatusText.Text = "🎓 已切换「高中难度」：B1-B2 思辨表达 + 1.05x 母语语速 + 高考口语严格评分，默认收起提示。";
            }
            else if (DifficultyAdvancedRadio.IsChecked == true)
            {
                _difficulty = TutorDifficultyLevel.Advanced;
                _hintsExpanded = false;
                recommendedSpeed = 1.00f;
                SessionStatusText.Text = "🚀 已切换「初中难度」：丰富地道表达 + 标准 1.00x 语速，默认隐藏提示锻炼独立口语。";
            }
            else
            {
                _difficulty = TutorDifficultyLevel.Intermediate;
                _hintsExpanded = true;
                recommendedSpeed = 0.95f;
                SessionStatusText.Text = "📘 已切换「进阶难度」：日常口语互动 + 0.95x 舒适语速 + 智能开口提示。";
            }
            ApplyRecommendedSpeedForDifficulty(recommendedSpeed);
            RefreshScenariosForDifficulty();
            RefreshHintChipsVisibility();
        }

        private void RefreshScenariosForDifficulty()
        {
            if (ScenarioSelector == null) return;
            bool prevInit = _isInitializing;
            _isInitializing = true;
            try
            {
                _scenarios = BuildScenarios(_classroomTopic, _difficulty);
                ScenarioSelector.ItemsSource = _scenarios;
                ScenarioSelector.SelectedIndex = 0;
                UpdateSceneDecoration();
                if (_cards.Count == 0)
                    SetWelcomeState();
            }
            finally
            {
                _isInitializing = prevInit;
            }
        }

        private void ApplyRecommendedSpeedForDifficulty(float speed)
        {
            if (VoiceSpeedSlider != null)
            {
                bool prevInit = _isInitializing;
                _isInitializing = true;
                try
                {
                    VoiceSpeedSlider.Value = speed;
                    if (VoiceSpeedValueText != null)
                        VoiceSpeedValueText.Text = $"{speed:F2}x";
                }
                finally
                {
                    _isInitializing = prevInit;
                }
            }
            if (_services.VoiceSettings != null)
            {
                TutorVoiceSettings current = _services.VoiceSettings.Load();
                _services.VoiceSettings.Save(new TutorVoiceSettings(current.SpeakerId, speed,
                    current.ChineseSpeakerId, current.SilenceScale));
            }
        }

        private void LargeText_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || _closing) return;
            _largeTextMode = LargeTextCheckBox.IsChecked == true;
            double tutorSize = _largeTextMode ? 21.0 : 17.0;
            double studentSize = _largeTextMode ? 19.5 : 15.5;
            double transSize = _largeTextMode ? 17.5 : 14.5;
            foreach (MessageCard card in _cards)
            {
                double mainSize = card.Role == ClassroomRole.Tutor ? tutorSize : studentSize;
                if (card.SourceTextBox != null) card.SourceTextBox.FontSize = mainSize;
                if (card.InteractiveEnglishBlock != null) card.InteractiveEnglishBlock.FontSize = mainSize;
                if (card.TranslationText != null) card.TranslationText.FontSize = transSize;
            }
            if (!string.IsNullOrWhiteSpace(_practiceReference) && PracticeBanner.Visibility == Visibility.Visible)
                RenderPracticeWordTiles(TutorK12Helpers.BuildInitialWordTiles(_practiceReference));
            if (LessonReaderBanner != null && LessonReaderBanner.Visibility == Visibility.Visible)
                UpdateLessonReaderDisplay();
            RefreshHintChipsFontSize();
            SessionStatusText.Text = _largeTextMode
                ? "🔍 已开启大字课堂模式，后排同学也能看清每句英文、音标与提示。"
                : "已恢复标准字号。";
        }

        private void RefreshHintChipsFontSize()
        {
            if (HintChipsPanel == null) return;
            double chipFont = _largeTextMode ? 15.5 : 13.0;
            foreach (UIElement child in HintChipsPanel.Children)
            {
                if (child is Border border && border.Child is Button btn)
                    btn.FontSize = chipFont;
                else if (child is Button directBtn)
                    directBtn.FontSize = chipFont;
            }
        }

        private void ToggleHintsVisibility_Click(object sender, RoutedEventArgs e)
        {
            _hintsExpanded = !_hintsExpanded;
            RefreshHintChipsVisibility();
        }

        private void ApplyCharacterForCurrentVoice()
        {
            int speakerId = (VoicePresetSelector.SelectedItem as TutorVoicePreset)?.SpeakerId
                ?? _services.VoiceSettings?.Load().SpeakerId ?? 21;
            TutorCharacterKind kind = TutorK12Helpers.ResolveCharacterForSpeaker(speakerId, out string name, out string subtitle);
            _activeTutorName = name;
            TutorAvatar.SetCharacter(kind);
            if (TutorNameText != null) TutorNameText.Text = name;
            if (TutorSubtitleText != null) TutorSubtitleText.Text = subtitle;
        }

        private void UpdateSceneDecoration()
        {
            if (SceneDecorationText == null) return;
            ScenarioOption scenario = ScenarioSelector.SelectedItem as ScenarioOption;
            string label = scenario?.Label ?? "自由对话";
            if (label.Length > 0 && char.IsSurrogate(label[0]))
            {
                SceneDecorationText.Text = label;
                return;
            }
            string icon = label.Contains("校园") ? "🏫"
                : label.Contains("点餐") ? "🍔"
                : label.Contains("旅行") ? "✈️"
                : label.Contains("兴趣") ? "⚽"
                : label.Contains("问候") ? "👋"
                : label.Contains("高考") ? "🎓"
                : label.Contains("科技") || label.Contains("智能") ? "🤖"
                : label.Contains("环保") || label.Contains("可持续") ? "🌿"
                : "🌈";
            SceneDecorationText.Text = $"{icon} {label}";
        }

        private void AwardEnergyStars(int delta, string reason)
        {
            if (delta <= 0) return;
            int previousMilestone = _energyStars / 5;
            _energyStars += delta;
            UpdateEnergyStarDisplay();
            int currentMilestone = _energyStars / 5;
            if (currentMilestone > previousMilestone)
            {
                MilestoneText.Text = $"🎉 太棒啦！已累计获得 {_energyStars} 颗能量星！";
                MilestoneBanner.Visibility = Visibility.Visible;
                TutorAvatar.TriggerCelebration(2400);
            }
            else if (!string.IsNullOrWhiteSpace(reason))
            {
                SessionStatusText.Text = reason;
            }
        }

        private void UpdateEnergyStarDisplay()
        {
            if (EnergyStarText == null) return;
            int nextGoal = ((_energyStars / 5) + 1) * 5;
            EnergyStarText.Text = $"{_energyStars} / {nextGoal}";
        }

        private void UpdateReplyHintChips(string tutorReply, string lastStudentText = null, bool deferDynamicHint = false)
        {
            _replyHintCancellation?.Cancel();
            _replyHintCancellation = null;

            ScenarioOption scenario = ScenarioSelector.SelectedItem as ScenarioOption;
            string[] fallbacks = scenario?.Starters?.ToArray() ?? Array.Empty<string>();

            bool canUseAiHints = !string.IsNullOrWhiteSpace(tutorReply) &&
                                 HasTutorEngine &&
                                 _services.Conversation is IReplyHintService;

            if (canUseAiHints && !deferDynamicHint)
            {
                ShowReplyHintLoadingState();
                StartDynamicReplyHints(tutorReply, lastStudentText, fallbacks);
                return;
            }

            if (canUseAiHints && deferDynamicHint)
            {
                // Avoid local CPU contention while Kokoro TTS is synthesizing; show loading strip and
                // generate contextual hints right after synthesis finishes in TryStartPostReplyBackgroundTasks.
                ShowReplyHintLoadingState();
                return;
            }

            RenderReplyHintChips(TutorK12Helpers.GenerateReplyHints(tutorReply, fallbacks, _difficulty));
        }

        private void StartDynamicReplyHints(string tutorReply, string lastStudentText, string[] fallbacks,
            CancellationToken turnToken = default(CancellationToken))
        {
            if (_closing || _sessionCancellation.IsCancellationRequested || turnToken.IsCancellationRequested ||
                string.IsNullOrWhiteSpace(tutorReply) || !(_services.Conversation is IReplyHintService hintService))
                return;

            _replyHintCancellation?.Cancel();
            var hintCts = LinkBackgroundTurnToSession(turnToken);
            _replyHintCancellation = hintCts;
            CancellationToken hintToken = hintCts.Token;
            Guid sessionId = _sessionId;
            IReadOnlyList<ConversationMessage> recentHistory = BuildConversationHistory();
            var request = new ReplyHintRequest(tutorReply, lastStudentText, CurrentTopic, _difficulty, recentHistory);

            StartOperation(async () =>
            {
                IReadOnlyList<string> dynamicHints = null;
                try
                {
                    try
                    {
                        dynamicHints = await hintService.SuggestRepliesAsync(request, hintToken);
                    }
                    catch (OperationCanceledException) when (hintToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (OperationCanceledException)
                    {
                        // The local tutor can preempt background hints for a new interactive request.
                        // Keep the local heuristic available when that internal token is canceled.
                    }
                    catch (Exception ex)
                    {
                        ClassroomAiLog.Error("Dynamic reply hint generation failed; falling back to local heuristic.", ex);
                    }

                    if (_closing || hintToken.IsCancellationRequested ||
                        !ReferenceEquals(_replyHintCancellation, hintCts) ||
                        !IsCurrentSession(sessionId))
                        return;

                    if (dynamicHints != null && dynamicHints.Count > 0)
                    {
                        RenderReplyHintChips(dynamicHints);
                    }
                    else
                    {
                        RenderReplyHintChips(TutorK12Helpers.GenerateReplyHints(tutorReply, fallbacks, _difficulty));
                    }
                }
                finally
                {
                    if (ReferenceEquals(_replyHintCancellation, hintCts))
                        _replyHintCancellation = null;
                    hintCts.Dispose();
                }
            });
        }

        private void ShowReplyHintLoadingState()
        {
            _latestHints = Array.Empty<string>();
            HintChipsPanel.Children.Clear();
            HintChipsPanel.Children.Add(new TextBlock
            {
                Text = "✨ 正在结合当前对话生成推荐回答…",
                FontSize = 12,
                Foreground = SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 4, 4, 4)
            });
            if (HintChipsBar != null && _practiceReference == null && _hintsExpanded)
                HintChipsBar.Visibility = Visibility.Visible;
        }

        private void RenderReplyHintChips(IReadOnlyList<string> hints)
        {
            _latestHints = hints != null
                ? hints.Where(h => !string.IsNullOrWhiteSpace(h) && !K12ContentGuard.ContainsSensitiveContent(h))
                    .Take(3)
                    .ToArray()
                : Array.Empty<string>();
            HintChipsPanel.Children.Clear();

            foreach (string hint in _latestHints)
            {
                var chipBorder = new Border
                {
                    Background = Brushes.White,
                    BorderBrush = GrammarCardBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(4, 2, 6, 2),
                    Margin = new Thickness(0, 0, 8, 6)
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                var listenBtn = new Button
                {
                    Content = "🔊",
                    Style = (Style)FindResource("BubbleActionButton"),
                    Height = 24,
                    Padding = new Thickness(6, 0, 6, 0),
                    Margin = new Thickness(0, 0, 4, 0),
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    ToolTip = "先听这句话怎么读",
                    Tag = hint
                };
                listenBtn.Click += HintPreviewSpeak_Click;

                var sendBtn = new Button
                {
                    Content = hint,
                    Style = (Style)FindResource("BubbleActionButton"),
                    Height = 26,
                    Padding = new Thickness(6, 0, 6, 0),
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    Foreground = PrimaryTextBrush,
                    FontSize = 12.5,
                    ToolTip = "点击直接发送这句话",
                    Tag = hint
                };
                sendBtn.Click += (s, args) =>
                {
                    if (s is Button b && b.Tag is string text)
                    {
                        _selectedRole = ClassroomRole.Student;
                        StudentRoleRadio.IsChecked = true;
                        SendTextMessage(text, ClassroomRole.Student);
                    }
                };

                row.Children.Add(listenBtn);
                row.Children.Add(sendBtn);
                chipBorder.Child = row;
                HintChipsPanel.Children.Add(chipBorder);
            }

            RefreshHintChipsVisibility();
        }

        private void RefreshHintChipsVisibility()
        {
            if (HintChipsBar == null || ShowHintsPillButton == null) return;
            bool hasHints = _latestHints != null && _latestHints.Length > 0 && _practiceReference == null;
            HintChipsBar.Visibility = hasHints && _hintsExpanded ? Visibility.Visible : Visibility.Collapsed;
            ShowHintsPillButton.Visibility = hasHints && !_hintsExpanded ? Visibility.Visible : Visibility.Collapsed;
        }

        private void HintPreviewSpeak_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is string text) || _closing ||
                _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            K12SafetyDecision safety = K12ContentGuard.CheckStudentInput(text, fromAsr: false);
            if (!safety.IsAllowed)
            {
                SessionStatusText.Text = safety.UserNotice;
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                return;
            }
            StartOperation(() => SpeakReplyAsync(text, _sessionId, _sessionCancellation.Token));
        }

        private void RoleRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || _closing) return;
            _selectedRole = TeacherRoleRadio.IsChecked == true ? ClassroomRole.Teacher : ClassroomRole.Student;
            SessionStatusText.Text = _selectedRole == ClassroomRole.Student
                ? $"学生模式：发言后 {_activeTutorName} 会给出英文回复与语法建议。"
                : "教师模式：发言会保留为课堂上下文，不触发外教回复。";
        }

        private void LangRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || _closing) return;
            if (LangEnglishRadio.IsChecked == true) _selectedLanguage = SpeechLanguage.English;
            else if (LangChineseRadio.IsChecked == true) _selectedLanguage = SpeechLanguage.Chinese;
            else _selectedLanguage = SpeechLanguage.Auto;
        }

        private void SettingsDrawerButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            UpdateFeatureReadiness();
            UpdateAudioQualityStatus();
            SettingsOverlay.Visibility = Visibility.Visible;
        }

        private void CloseSettingsDrawer_Click(object sender, RoutedEventArgs e)
        {
            SettingsOverlay.Visibility = Visibility.Collapsed;
        }

        private void SettingsBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            SettingsOverlay.Visibility = Visibility.Collapsed;
        }

        private void RefreshMicButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _isCalibrating || (_audioCapture != null && _audioCapture.IsRecording)) return;
            RefreshMicrophones();
        }

        private void SyncOnlineModeControls(bool isOnline)
        {
            bool canSwitch = _services.SetOnlineMode != null;
            _suppressOnlineModeChanged = true;
            try
            {
                if (OnlineModeToggle != null)
                {
                    OnlineModeToggle.Visibility = canSwitch ? Visibility.Visible : Visibility.Collapsed;
                    OnlineModeToggle.IsChecked = isOnline;
                    OnlineModeToggle.Content = isOnline ? "online" : "本地";
                }
                if (DrawerModeSwitchPanel != null)
                    DrawerModeSwitchPanel.Visibility = canSwitch ? Visibility.Visible : Visibility.Collapsed;
                if (DrawerOnlineModeRadio != null && DrawerLocalModeRadio != null)
                {
                    DrawerOnlineModeRadio.IsChecked = isOnline;
                    DrawerLocalModeRadio.IsChecked = !isOnline;
                }
            }
            finally
            {
                _suppressOnlineModeChanged = false;
            }
        }

        private void OnlineModeToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressOnlineModeChanged || _isInitializing || _closing || _services.SetOnlineMode == null) return;
            ApplyOnlineModeSwitch(OnlineModeToggle.IsChecked == true);
        }

        private void DrawerEngineModeRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressOnlineModeChanged || _isInitializing || _closing || _services.SetOnlineMode == null) return;
            ApplyOnlineModeSwitch(DrawerOnlineModeRadio != null && DrawerOnlineModeRadio.IsChecked == true);
        }

        private void ApplyOnlineModeSwitch(bool wantOnline)
        {
            bool actualOnline = _services.SetOnlineMode(wantOnline, this);
            SyncOnlineModeControls(actualOnline);
            if (!actualOnline)
                StartLocalTutorWarmupInBackground();
            SessionStatusText.Text = actualOnline
                ? "已切换为 online 在线模式（断网自动回退本地）。"
                : "已切换为本地模式（已保存的在线配置不会丢失，可随时切回）。";
        }

        private void TranslationSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            _services.OpenTranslationSettings?.Invoke(this);
            UpdateFeatureReadiness();
        }

        private void VoicePresetSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || _closing || _services.VoiceSettings == null) return;
            SaveVoiceSettingsFromDrawer();
            ApplyCharacterForCurrentVoice();
        }

        private void ChineseVoicePresetSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || _closing || _services.VoiceSettings == null) return;
            SaveVoiceSettingsFromDrawer();
        }

        private void VoiceSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (VoiceSpeedValueText != null)
                VoiceSpeedValueText.Text = $"{e.NewValue:0.00}x";
            if (_isInitializing || _closing || _services.VoiceSettings == null) return;
            SaveVoiceSettingsFromDrawer();
        }

        private void VoiceSilenceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (VoiceSilenceValueText != null)
                VoiceSilenceValueText.Text = $"{e.NewValue:0.00}x";
            if (_isInitializing || _closing || _services.VoiceSettings == null) return;
            SaveVoiceSettingsFromDrawer();
        }

        private void SaveVoiceSettingsFromDrawer()
        {
            if (_services.VoiceSettings == null) return;
            int defaultZh = _services.HasDedicatedChineseSpeechModel ? 4 : 47;
            int speakerId = (VoicePresetSelector.SelectedItem as TutorVoicePreset)?.SpeakerId ?? 21;
            int chineseSpeakerId = (ChineseVoicePresetSelector.SelectedItem as TutorVoicePreset)?.SpeakerId ?? defaultZh;
            float speed = (float)Math.Round(VoiceSpeedSlider.Value, 2);
            float silenceScale = (float)Math.Round(VoiceSilenceSlider.Value, 2);
            try
            {
                _services.VoiceSettings.Save(new TutorVoiceSettings(speakerId, speed, chineseSpeakerId, silenceScale));
            }
            catch (Exception ex)
            {
                ClassroomAiLog.Error("Failed to save tutor voice settings.", ex);
            }
        }

        private void AuditionVoiceButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            Guid session = _sessionId;
            CancellationToken token = _sessionCancellation.Token;
            string sample = "Hi! I'm Emma, your English tutor. Let's practice speaking together today!";
            StartOperation(() => SpeakReplyAsync(sample, session, token));
        }

        private void AuditionChineseVoiceButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            Guid session = _sessionId;
            CancellationToken token = _sessionCancellation.Token;
            string sample = "你好！这是中文译文点读声音，听起来自然清晰吗？";
            StartOperation(() => SpeakReplyAsync(sample, session, token));
        }

        private void MicrophoneSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressDeviceChanged || _closing) return;
            if (_audioCapture != null && _audioCapture.IsRecording)
            {
                _suppressDeviceChanged = true;
                MicrophoneSelector.SelectedItem = MicrophoneSelector.Items
                    .OfType<AudioInputDevice>().FirstOrDefault(device => device.DeviceNumber == _activeDeviceNumber);
                _suppressDeviceChanged = false;
                SessionStatusText.Text = "录音结束后才能切换麦克风。";
                return;
            }
            UpdateAudioQualityStatus();
            UpdateFeatureReadiness();
        }

        private void PlacementSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_closing) UpdateAudioQualityStatus();
        }

        private void HoldToTalk_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || _closing) return;
            if (_recordButtonState == RecordButtonVisualState.Idle)
                ApplyRecordButtonVisual(RecordButtonVisualState.Idle);
        }

        private void SwitchToKeyboardButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_audioCapture != null && _audioCapture.IsRecording)
            {
                SessionStatusText.Text = "请先停止当前录音，再切换键盘输入。";
                return;
            }
            VoiceDockPanel.Visibility = Visibility.Collapsed;
            KeyboardDockPanel.Visibility = Visibility.Visible;
            ManualInputText.Focus();
        }

        private void SwitchToVoiceButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            KeyboardDockPanel.Visibility = Visibility.Collapsed;
            VoiceDockPanel.Visibility = Visibility.Visible;
        }

        private void ManualInputText_TextChanged(object sender, TextChangedEventArgs e)
        {
            ManualInputPlaceholder.Visibility = string.IsNullOrEmpty(ManualInputText.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void StageStopSpeakButton_Click(object sender, RoutedEventArgs e)
        {
            StopTutorPlayback();
        }

        private void ExitPracticeButton_Click(object sender, RoutedEventArgs e)
        {
            ExitPracticeMode();
        }

        private void ExitPracticeMode()
        {
            _practiceRevision++;
            ExitPkMode();
            _practiceReference = null;
            PracticeReferenceText.Text = string.Empty;
            PracticeWordTilesPanel.Children.Clear();
            PracticeBanner.Visibility = Visibility.Collapsed;
            if (_recordButtonState == RecordButtonVisualState.Idle)
                ApplyRecordButtonVisual(RecordButtonVisualState.Idle);
            RefreshHintChipsVisibility();
            SessionStatusText.Text = "已退出跟读模式，可继续自由对话。";
        }

        private void PracticeSlowListen_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_practiceReference) || _closing ||
                _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            StartOperation(() => SpeakReplyAsync(_practiceReference, _sessionId, _sessionCancellation.Token, speedOverride: 0.78f));
        }

        private void EnterPracticeMode(string reference)
        {
            if (string.IsNullOrWhiteSpace(reference) || _closing) return;
            string nextReference = reference.Trim();
            if (!string.Equals(_practiceReference, nextReference, StringComparison.Ordinal))
            {
                _practiceRevision++;
                ExitPkMode();
            }
            _practiceReference = nextReference;
            PracticeReferenceText.Text = _practiceReference;
            PracticeMatchSummaryText.Text = "· 点击任意单词可听发音，按下方麦克风跟读整句";
            RenderPracticeWordTiles(TutorK12Helpers.BuildInitialWordTiles(_practiceReference));
            PracticeBanner.Visibility = Visibility.Visible;
            RefreshHintChipsVisibility();

            if (HasEnglishAsr)
            {
                _selectedLanguage = SpeechLanguage.English;
                LangEnglishRadio.IsChecked = true;
            }
            _selectedRole = ClassroomRole.Student;
            StudentRoleRadio.IsChecked = true;
            KeyboardDockPanel.Visibility = Visibility.Collapsed;
            VoiceDockPanel.Visibility = Visibility.Visible;
            ApplyRecordButtonVisual(RecordButtonVisualState.Idle);
            SessionStatusText.Text = "🎯 已进入跟读小挑战！点任意单词听读音，按麦克风跟读整句。";
        }

        private void RenderPracticeWordTiles(IReadOnlyList<FollowAlongWordItem> items)
        {
            PracticeWordTilesPanel.Children.Clear();
            if (items == null) return;
            var chipStyle = (Style)FindResource("BubbleActionButton");
            int searchIndex = 0;
            foreach (FollowAlongWordItem item in items)
            {
                int wordStartIndex = (_practiceReference ?? string.Empty).IndexOf(item.Display, searchIndex, StringComparison.OrdinalIgnoreCase);
                if (wordStartIndex >= 0) searchIndex = wordStartIndex + item.Display.Length;
                string label = item.IsMatched == true ? item.Display + " ✓" : item.Display;
                var tile = new Button
                {
                    Content = label,
                    Style = chipStyle,
                    Height = 32,
                    FontSize = _largeTextMode ? 16 : 14,
                    Padding = new Thickness(11, 0, 11, 0),
                    Margin = new Thickness(0, 0, 6, 6),
                    Tag = new ClickableWordContext
                    {
                        Word = string.IsNullOrEmpty(item.CleanWord) ? item.Display : item.CleanWord,
                        SourceText = _practiceReference,
                        StartIndex = wordStartIndex
                    },
                    ToolTip = "点击单独听这个单词的发音"
                };
                if (item.IsMatched == true)
                {
                    tile.Background = SuccessBgBrush;
                    tile.BorderBrush = SuccessBorderBrush;
                    tile.Foreground = SuccessTextBrush;
                }
                else if (item.IsMatched == false)
                {
                    tile.Background = MissBgBrush;
                    tile.BorderBrush = MissBorderBrush;
                    tile.Foreground = MissTextBrush;
                }
                else
                {
                    tile.Background = Brushes.White;
                    tile.BorderBrush = TutorBubbleBorder;
                    tile.Foreground = PrimaryTextBrush;
                }

                tile.Click += ClickableWord_Click;
                PracticeWordTilesPanel.Children.Add(tile);
            }
        }

        // ==================== Bilingual Subtitle Toggle ====================

        private void ShowTranslations_Checked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || _closing || _cards.Count == 0) return;
            _translationToggleCancellation?.Cancel();
            var toggleCts = CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token);
            _translationToggleCancellation = toggleCts;
            Guid session = _sessionId;
            CancellationToken token = toggleCts.Token;

            StartOperation(async () =>
            {
                try
                {
                    foreach (MessageCard card in _cards.ToArray())
                    {
                        if (token.IsCancellationRequested || !IsCurrentSession(session) ||
                            ShowTranslationsCheckBox.IsChecked != true)
                            break;
                        if (!_cards.Contains(card) || card.IsGenerating) continue;
                        card.TranslationExpanded = true;
                        if (!string.IsNullOrWhiteSpace(card.TranslationText.Text))
                        {
                            card.TranslationPanel.Visibility = Visibility.Visible;
                            continue;
                        }
                        await TranslateCardSafelyAsync(card, session, token, card.Language);
                    }
                }
                finally
                {
                    if (ReferenceEquals(_translationToggleCancellation, toggleCts))
                        _translationToggleCancellation = null;
                    toggleCts.Dispose();
                }
            });
        }

        private void ShowTranslations_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            _translationToggleCancellation?.Cancel();
            foreach (MessageCard card in _cards)
            {
                card.TranslationExpanded = false;
                card.TranslationCancellation?.Cancel();
                card.TranslationPanel.Visibility = Visibility.Collapsed;
            }
        }

        // ==================== Recording & Hold-to-Talk ====================

        private void ApplyRecordButtonVisual(RecordButtonVisualState state)
        {
            _recordButtonState = state;
            switch (state)
            {
                case RecordButtonVisualState.Recording:
                    RecordButton.Background = MicRecordingBrush;
                    MicIconPath.Visibility = Visibility.Collapsed;
                    StopSquareIcon.Visibility = Visibility.Visible;
                    MicPulseRing.Fill = PulseRedBrush;
                    MicPulseRing.Opacity = 0.65;
                    RecordButtonHintText.Text = HoldToTalkCheckBox.IsChecked == true
                        ? "松开结束并识别…"
                        : "正在聆听，点击结束";
                    StageStopSpeakButton.Visibility = Visibility.Collapsed;
                    break;

                case RecordButtonVisualState.TutorSpeaking:
                    RecordButton.Background = MicSpeakingBrush;
                    MicIconPath.Visibility = Visibility.Collapsed;
                    StopSquareIcon.Visibility = Visibility.Visible;
                    MicPulseRing.Opacity = 0;
                    RecordButtonHintText.Text = "外教朗读中 · 点击打断";
                    StageStopSpeakButton.Visibility = Visibility.Visible;
                    break;

                case RecordButtonVisualState.Busy:
                    RecordButton.Background = MicBusyBrush;
                    MicIconPath.Visibility = Visibility.Visible;
                    StopSquareIcon.Visibility = Visibility.Collapsed;
                    MicPulseRing.Opacity = 0;
                    RecordButtonHintText.Text = "处理中…";
                    StageStopSpeakButton.Visibility = Visibility.Collapsed;
                    break;

                case RecordButtonVisualState.EchoGuard:
                    RecordButton.Background = MicBusyBrush;
                    MicIconPath.Visibility = Visibility.Visible;
                    StopSquareIcon.Visibility = Visibility.Collapsed;
                    MicPulseRing.Opacity = 0;
                    RecordButtonHintText.Text = "回声保护中…";
                    StageStopSpeakButton.Visibility = Visibility.Collapsed;
                    break;

                default:
                    RecordButton.Background = MicIdleBrush;
                    MicIconPath.Visibility = Visibility.Visible;
                    StopSquareIcon.Visibility = Visibility.Collapsed;
                    MicPulseRing.Fill = PulseBlueBrush;
                    MicPulseRing.Opacity = 0;
                    MicPulseScale.ScaleX = 0.95;
                    MicPulseScale.ScaleY = 0.95;
                    if (_practiceReference != null)
                        RecordButtonHintText.Text = HoldToTalkCheckBox.IsChecked == true ? "按住开始跟读" : "点击开始跟读";
                    else
                        RecordButtonHintText.Text = HoldToTalkCheckBox.IsChecked == true ? "按住说话" : "点击开始说话";
                    StageStopSpeakButton.Visibility = Visibility.Collapsed;
                    break;
            }
        }

        private void RecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (_ignoreNextRecordClick)
            {
                _ignoreNextRecordClick = false;
                return;
            }
            if (_isCalibrating || _closing || _isRestarting) return;
            if (HoldToTalkCheckBox.IsChecked == true && !_services.AudioPlayback.IsPlaying && !_tutorReplyInProgress)
                return;
            StartOperation(ToggleRecordingAsync);
        }

        private void RecordButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing || _isCalibrating || _isRestarting || _processingTurn ||
                _services.AudioPlayback.IsPlaying || _tutorReplyInProgress ||
                HoldToTalkCheckBox.IsChecked != true)
                return;
            if (_audioCapture != null && _audioCapture.IsRecording) return;
            if (!Mouse.Capture(RecordButton)) return;
            _holdPointerActive = true;
            SuppressPromotedRecordClick();
            e.Handled = true;
            StartOperation(StartRecordingAsync);
        }

        private void RecordButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_holdPointerActive) return;
            _holdPointerActive = false;
            SuppressPromotedRecordClick();
            e.Handled = true;
            if (Mouse.Captured == RecordButton) Mouse.Capture(null);
            if (_audioCapture != null && _audioCapture.IsRecording)
                StartOperation(FinishRecordingAsync);
        }

        private void RecordButton_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_holdPointerActive) return;
            _holdPointerActive = false;
            SuppressPromotedRecordClick();
            StartOperation(CancelRecordingAfterCaptureLossAsync);
        }

        private void RecordButton_PreviewTouchDown(object sender, TouchEventArgs e)
        {
            if (_closing || _isCalibrating || _isRestarting || _processingTurn ||
                _services.AudioPlayback.IsPlaying || _tutorReplyInProgress ||
                HoldToTalkCheckBox.IsChecked != true ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            if (!e.TouchDevice.Capture(RecordButton)) return;
            _holdPointerActive = true;
            _capturedTouchDeviceId = e.TouchDevice.Id;
            SuppressPromotedRecordClick();
            e.Handled = true;
            StartOperation(StartRecordingAsync);
        }

        private void RecordButton_PreviewTouchUp(object sender, TouchEventArgs e)
        {
            if (!_holdPointerActive || (_capturedTouchDeviceId.HasValue && e.TouchDevice.Id != _capturedTouchDeviceId.Value))
                return;
            _holdPointerActive = false;
            _capturedTouchDeviceId = null;
            SuppressPromotedRecordClick();
            e.Handled = true;
            RecordButton.ReleaseTouchCapture(e.TouchDevice);
            if (_audioCapture != null && _audioCapture.IsRecording)
                StartOperation(FinishRecordingAsync);
        }

        private void RecordButton_LostTouchCapture(object sender, TouchEventArgs e)
        {
            if (!_holdPointerActive || (_capturedTouchDeviceId.HasValue && e.TouchDevice.Id != _capturedTouchDeviceId.Value))
                return;
            _holdPointerActive = false;
            _capturedTouchDeviceId = null;
            SuppressPromotedRecordClick();
            StartOperation(CancelRecordingAfterCaptureLossAsync);
        }

        private void SuppressPromotedRecordClick()
        {
            _ignoreNextRecordClick = true;
            Dispatcher.BeginInvoke(new Action(() => _ignoreNextRecordClick = false), DispatcherPriority.ContextIdle);
        }

        private void ReleaseHoldPointerCapture()
        {
            _holdPointerActive = false;
            _capturedTouchDeviceId = null;
            if (Mouse.Captured == RecordButton) Mouse.Capture(null);
            RecordButton.ReleaseAllTouchCaptures();
        }

        private void CancelRecordingButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing) return;
            if (_audioCapture != null && _audioCapture.IsRecording)
            {
                ReleaseHoldPointerCapture();
                StartOperation(() => CancelRecordingWithMessageAsync("已取消本次录音，点击麦克风重新开始。"));
            }
        }

        private Task CancelRecordingAfterCaptureLossAsync()
        {
            return CancelRecordingWithMessageAsync("录音被中断，请重新开始说话。");
        }

        private async Task CancelRecordingWithMessageAsync(string statusMessage)
        {
            _previewTimer.Stop();
            _recordingLimitTimer.Stop();
            _recordingClockTimer.Stop();
            _previewCancellation?.Cancel();
            _audioCapture?.CancelRecording();
            await StopCaptureAndDiscardAsync();
            if (_previewTask != null)
            {
                try { await _previewTask; }
                catch (OperationCanceledException) { }
                catch (ObjectDisposedException) { }
            }
            if (_closing) return;
            ResetWaveformBars();
            LiveVoiceStrip.Visibility = Visibility.Collapsed;
            RestoreRecordControls();
            SessionStatusText.Text = statusMessage;
            TutorAvatar.SetState(TutorAvatarState.Idle);
        }

        private void CancelTurnButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || !_processingTurn) return;
            _turnCancelledByUser = true;
            _turnCancellation?.Cancel();
            _activeSpeechCancellation?.Cancel();
            CancelCardGrammarReview(_activeTurnStudentCard);
            _replyHintCancellation?.Cancel();
            _services.AudioPlayback.Stop();
            _playbackTimer.Stop();
            CancelTurnButton.Visibility = Visibility.Collapsed;
            SessionStatusText.Text = "正在取消本次识别并撤回…";
        }

        private void SendReviewedVoiceButton_Click(object sender, RoutedEventArgs e)
        {
            CommitPendingVoiceReview();
        }

        private void RecognitionReviewTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
            {
                e.Handled = true;
                CommitPendingVoiceReview();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                DismissPendingVoiceReview("已取消刚才的识别结果，点击麦克风重新说吧。");
            }
        }

        private void RetryReviewedVoiceButton_Click(object sender, RoutedEventArgs e)
        {
            DismissPendingVoiceReview("请重新说话…");
            StartOperation(StartRecordingAsync);
        }

        private void CancelReviewedVoiceButton_Click(object sender, RoutedEventArgs e)
        {
            DismissPendingVoiceReview("已取消刚才的识别结果，点击麦克风重新说吧。");
        }

        private void DismissPendingVoiceReview(string message)
        {
            _pendingVoiceReview = null;
            RecognitionReviewTextBox.Text = string.Empty;
            RecognitionReviewStrip.Visibility = Visibility.Collapsed;
            if (!string.IsNullOrEmpty(message))
                SessionStatusText.Text = message;
        }

        private void CommitPendingVoiceReview()
        {
            if (_closing || _pendingVoiceReview == null || _processingTurn || _tutorReplyInProgress) return;
            string edited = RecognitionReviewTextBox.Text.Trim();
            PendingVoiceReview review = _pendingVoiceReview;
            _pendingVoiceReview = null;
            RecognitionReviewTextBox.Text = string.Empty;
            RecognitionReviewStrip.Visibility = Visibility.Collapsed;

            if (edited.Length == 0)
            {
                SessionStatusText.Text = "识别内容为空，已取消发送。";
                return;
            }
            if (!IsCurrentSession(review.SessionId)) return;

            K12SafetyDecision safety = K12ContentGuard.CheckStudentInput(edited, fromAsr: false);
            if (!safety.IsAllowed)
            {
                SessionStatusText.Text = safety.UserNotice;
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                return;
            }

            MessageCard card = AddMessageCardWithStudent(review.Role, edited, editable: true,
                rawTranscript: review.RawTranscript, review.Language, review.StudentName);
            card.TurnId = review.TurnId;
            bool textUnchanged = string.Equals(
                (review.RawTranscript ?? string.Empty).Trim(), edited, StringComparison.OrdinalIgnoreCase);
            if (review.Audio != null && textUnchanged)
            {
                card.RecordedPracticeAudio = review.Audio;
                card.RecordedAudioQuality = review.Quality;
                TrimOldPracticeAudioClips();
            }
            StartOperation(() => ProcessIncomingAsync(card, review.Language, review.SessionId));
        }

        private void StopTutorPlayback()
        {
            if (!_services.AudioPlayback.IsPlaying && !_tutorReplyInProgress) return;
            _playbackInterruptedByUser = true;
            CancelContinuousAutoListen();
            _activeSpeechCancellation?.Cancel();
            _services.AudioPlayback.Stop();
            _playbackTimer.Stop();
            TutorAvatar.SetState(TutorAvatarState.Idle);
            ApplyRecordButtonVisual(RecordButtonVisualState.EchoGuard);
            RecordButton.IsEnabled = false;
            SessionStatusText.Text = "外教语音已停止，等待教室回声消退…";
        }

        private Task ToggleRecordingAsync()
        {
            if (_services.AudioPlayback.IsPlaying)
            {
                StopTutorPlayback();
                return Task.CompletedTask;
            }
            if (_tutorReplyInProgress || _processingTurn)
            {
                SessionStatusText.Text = "当前回复处理完成后即可继续说话。";
                return Task.CompletedTask;
            }
            if (_audioCapture != null && (_audioCapture.IsRecording || _recordButtonState == RecordButtonVisualState.Recording))
                return FinishRecordingAsync();
            return StartRecordingAsync();
        }

        private async Task StartRecordingAsync()
        {
            if (_closing || _isCalibrating || _isRestarting)
            {
                ReleaseHoldPointerCapture();
                return;
            }
            if (_tutorReplyInProgress || _processingTurn)
            {
                ReleaseHoldPointerCapture();
                SessionStatusText.Text = "外教语音或思考完成前，暂不可录音。";
                return;
            }
            if (SelectedLanguage == SpeechLanguage.Auto && (!HasChineseAsr || !HasEnglishAsr) ||
                SelectedLanguage == SpeechLanguage.Chinese && !HasChineseAsr ||
                SelectedLanguage == SpeechLanguage.English && !HasEnglishAsr)
            {
                ReleaseHoldPointerCapture();
                SessionStatusText.Text = "当前选择的语言识别模型未安装。";
                return;
            }
            if (_services.AudioPlayback.IsPlaying)
            {
                ReleaseHoldPointerCapture();
                SessionStatusText.Text = "外教语音播放期间请先停止播放。";
                return;
            }
            if (!(MicrophoneSelector.SelectedItem is AudioInputDevice device))
            {
                ReleaseHoldPointerCapture();
                SessionStatusText.Text = "没有可用麦克风，请在右上角「⚙ 收音与翻译」检查设备或切换键盘输入。";
                return;
            }

            try
            {
                EnsureCaptureDevice(device);
                _previewCancellation?.Dispose();
                _previewCancellation = CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token);
                DismissPendingVoiceReview(null);
                _recordingRole = SelectedRole;
                _recordingLanguage = SelectedLanguage;
                _practiceReference = PracticeBanner.Visibility == Visibility.Visible ? _practiceReference : null;
                _recordingStudentName = GetActiveStudentDisplayName();
                _recordingPracticeReference = _practiceReference;
                _recordingPracticeRevision = _practiceRevision;
                _recordingPkRoundId = _pkRoundId;

                _audioCapture.StartRecording();
                _recordingStartedUtc = DateTime.UtcNow;
                AudioQualityProfile activeProfile = null;
                try { activeProfile = FindCurrentProfile(); } catch { }
                ResetContinuousSilenceTracking(activeProfile);
                SetCaptureControlsEnabled(false);
                _previewTimer.Start();
                _recordingLimitTimer.Stop();
                _recordingLimitTimer.Start();
                _recordingClockTimer.Start();

                ApplyRecordButtonVisual(RecordButtonVisualState.Recording);
                RecordButton.IsEnabled = true;
                CalibrateButton.IsEnabled = false;
                LiveVoiceStrip.Visibility = Visibility.Visible;
                TranscriptPreviewText.Text = "正在聆听，请直接说话…";
                RecordingTimerText.Text = "00:00";
                SessionStatusText.Text = _practiceReference == null
                    ? "正在收音，说完点击红色按钮即可识别。"
                    : "请朗读上方跟读目标句，读完点击停止。";
                TutorAvatar.SetState(TutorAvatarState.Listening);
            }
            catch (Exception exception)
            {
                ReleaseHoldPointerCapture();
                SessionStatusText.Text = "无法开始录音，请检查麦克风权限和连接。";
                AudioQualityStatusText.Text = exception.Message;
                ClassroomAiLog.Error("Unable to start classroom microphone capture.", exception);
                await StopCaptureAndDiscardAsync();
                LiveVoiceStrip.Visibility = Visibility.Collapsed;
                RestoreRecordControls();
            }
        }

        private void EnsureCaptureDevice(AudioInputDevice device)
        {
            if (_audioCapture != null && _activeDeviceNumber == device.DeviceNumber) return;
            if (_audioCapture != null)
            {
                _audioCapture.LevelChanged -= AudioCapture_LevelChanged;
                _audioCapture.Dispose();
            }
            _audioCapture = _services.CreateAudioCapture(device.DeviceNumber);
            _audioCapture.LevelChanged += AudioCapture_LevelChanged;
            _activeDeviceNumber = device.DeviceNumber;
        }

        private void AudioCapture_LevelChanged(object sender, AudioLevelChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closing || !IsVisible || _audioCapture == null || !_audioCapture.IsRecording) return;
                // Gentle logarithmic/boosted mapping so quiet USB microphones still animate clearly.
                double visualLevel = Math.Min(1.0, Math.Pow(Math.Max(0, e.RootMeanSquare * 14.0), 0.72));
                bool clipped = e.Peak > 0.985;
                _wavePhase++;
                Brush barBrush = clipped ? WaveClipBrush : WaveNormalBrush;
                for (int i = 0; i < _waveBars.Length; i++)
                {
                    double ripple = 0.65 + 0.35 * Math.Sin(_wavePhase * 0.65 + i * 0.85);
                    double height = 5.0 + visualLevel * 20.0 * WaveBarWeights[i] * ripple;
                    _waveBars[i].Height = Math.Max(4.0, Math.Min(26.0, height));
                    _waveBars[i].Background = barBrush;
                }

                MicPulseScale.ScaleX = 0.96 + visualLevel * 0.24;
                MicPulseScale.ScaleY = 0.96 + visualLevel * 0.24;
                MicPulseRing.Opacity = 0.35 + visualLevel * 0.55;
                TutorAvatar.SetListeningLevel(visualLevel);
                OnContinuousDialogueLevelChanged(e.RootMeanSquare, e.Peak);
            }), DispatcherPriority.Background);
        }

        private void ResetWaveformBars()
        {
            for (int i = 0; i < _waveBars.Length; i++)
            {
                _waveBars[i].Height = 6;
                _waveBars[i].Background = WaveNormalBrush;
            }
            RecordingTimerText.Text = string.Empty;
        }

        private void RecordingClockTimer_Tick(object sender, EventArgs e)
        {
            if (_closing || _audioCapture == null || !_audioCapture.IsRecording)
            {
                _recordingClockTimer.Stop();
                return;
            }
            TimeSpan elapsed = DateTime.UtcNow - _recordingStartedUtc;
            int totalSeconds = Math.Min(RecordingSafetyLimitSeconds, Math.Max(0, (int)elapsed.TotalSeconds));
            RecordingTimerText.Text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
        }

        private async Task FinishRecordingAsync()
        {
            Guid sessionId = _sessionId;
            CancellationToken sessionToken = _sessionCancellation.Token;
            IAudioCaptureService capture = _audioCapture;
            Task previewTask = _previewTask;
            string studentName = _recordingStudentName;
            string practiceReference = _recordingPracticeReference;
            long practiceRevision = _recordingPracticeRevision;
            Guid pkRoundId = _recordingPkRoundId;
            ClassroomRole recordingRole = _recordingRole;
            SpeechLanguage recordingLanguage = _recordingLanguage;
            if (!IsCurrentSession(sessionId) || capture == null) return;
            ReleaseHoldPointerCapture();
            _previewTimer.Stop();
            _recordingLimitTimer.Stop();
            _recordingClockTimer.Stop();
            _previewCancellation?.Cancel();

            ApplyRecordButtonVisual(RecordButtonVisualState.Busy);
            SessionStatusText.Text = "正在识别语音…";
            RecordButton.IsEnabled = false;
            CalibrateButton.IsEnabled = false;
            ResetWaveformBars();
            TutorAvatar.SetState(TutorAvatarState.Thinking);

            AudioClip audio;
            try
            {
                audio = await capture.StopRecordingAsync(sessionToken);
                if (!IsCurrentSession(sessionId)) return;
                if (previewTask != null)
                {
                    try { await previewTask; }
                    catch (OperationCanceledException) { }
                    catch (ObjectDisposedException) { }
                }
            }
            catch (Exception exception)
            {
                if (IsCurrentSession(sessionId))
                {
                    SessionStatusText.Text = "录音未能正常结束，请重试。";
                    AudioQualityStatusText.Text = exception.Message;
                    ClassroomAiLog.Error("Classroom microphone capture failed while stopping.", exception);
                    LiveVoiceStrip.Visibility = Visibility.Collapsed;
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                    RestoreRecordControls();
                }
                return;
            }

            if (!IsCurrentSession(sessionId)) return;

            bool keepPracticeMode = false;
            try
            {
                AudioQualityProfile profile = null;
                try
                {
                    profile = FindCurrentProfile();
                }
                catch (Exception exception)
                {
                    AudioQualityStatusText.Text = "收音配置无法读取，将使用默认收音阈值继续评测。";
                    ClassroomAiLog.Error("Unable to load an audio profile for the current recording.", exception);
                }

                AudioQualityReport quality = AudioQualityAnalyzer.Analyze(audio, profile);
                UpdateQualityAfterRecording(quality);
                // Force dedicated English ASR during English follow-along practice so isolated words
                // like "thing" do not fall back to multilingual auto-detect hallucinations.
                SpeechLanguage effectiveLanguage = !string.IsNullOrWhiteSpace(practiceReference) &&
                    ContainsEnglishWord(practiceReference) && HasEnglishAsr
                    ? SpeechLanguage.English
                    : recordingLanguage;
                var request = new SpeechRecognitionRequest(audio, effectiveLanguage, sessionId, Guid.NewGuid(), 1);
                SpeechRecognitionResult result = await _services.SpeechRecognition.TranscribeAsync(
                    request, sessionToken);
                if (!IsCurrentSession(request.SessionId)) return;

                if (string.IsNullOrWhiteSpace(result.Text))
                {
                    keepPracticeMode = _practiceReference != null;
                    TranscriptPreviewText.Text = "未识别到清晰语音，请靠近麦克风重试。";
                    if (_continuousDialogueMode && _practiceReference == null)
                    {
                        SessionStatusText.Text = "未识别到清晰语音，连续对话已自动继续聆听…";
                        ScheduleContinuousAutoListenIfEnabled(request.SessionId);
                    }
                    else
                    {
                        SessionStatusText.Text = "未识别到语音，请再试一次。";
                    }
                    return;
                }

                K12SafetyDecision voiceSafety = K12ContentGuard.CheckStudentInput(result.Text, fromAsr: true);
                if (!voiceSafety.IsAllowed)
                {
                    keepPracticeMode = _practiceReference != null;
                    TranscriptPreviewText.Text = voiceSafety.UserNotice;
                    SessionStatusText.Text = voiceSafety.UserNotice;
                    TutorAvatar.SetState(TutorAvatarState.Encouraging);
                    return;
                }

                LiveVoiceStrip.Visibility = Visibility.Collapsed;
                if (practiceReference != null)
                {
                    if (practiceRevision != _practiceRevision) return;
                    bool passed = await ProcessRecordedPracticeAsync(result.Text, audio, quality,
                        practiceReference, request, practiceRevision, studentName, pkRoundId);
                    keepPracticeMode = !passed;
                }
                else if (ConfirmBeforeSendCheckBox.IsChecked == true)
                {
                    _pendingVoiceReview = new PendingVoiceReview(
                        recordingRole, result.DetectedLanguage, request.TurnId, sessionId,
                        result.Text, audio, quality, studentName);
                    RecognitionReviewTextBox.Text = result.Text;
                    RecognitionReviewStrip.Visibility = Visibility.Visible;
                    RecognitionReviewTextBox.Focus();
                    RecognitionReviewTextBox.CaretIndex = RecognitionReviewTextBox.Text.Length;
                    SessionStatusText.Text = "识别完成：请核对文字后点击「✓ 发送」，或点「🎤 重录 / ✕ 取消」。";
                }
                else
                {
                    ClassroomRole role = recordingRole;
                    SpeechLanguage detectedLanguage = result.DetectedLanguage;
                    Guid turnId = request.TurnId;
                    AudioClip spokenAudio = audio;
                    AudioQualityReport spokenQuality = quality;
                    audio = null;
                    request = null;
                    MessageCard card = AddMessageCardWithStudent(role, result.Text, editable: true,
                        rawTranscript: result.Text, detectedLanguage, studentName);
                    card.TurnId = turnId;
                    if (spokenAudio != null)
                    {
                        card.RecordedPracticeAudio = spokenAudio;
                        card.RecordedAudioQuality = spokenQuality;
                        TrimOldPracticeAudioClips();
                    }
                    await ProcessIncomingAsync(card, detectedLanguage, sessionId);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                if (!IsCurrentSession(sessionId) || practiceRevision != _practiceRevision) return;
                keepPracticeMode = _practiceReference != null;
                LiveVoiceStrip.Visibility = Visibility.Collapsed;
                SessionStatusText.Text = "语音识别失败，可重新录音或切换键盘输入。";
                AudioQualityStatusText.Text = exception.Message;
                ClassroomAiLog.Error("Classroom speech recognition failed.", exception);
            }
            finally
            {
                if (IsCurrentSession(sessionId))
                {
                    if (!keepPracticeMode && practiceReference != null && practiceRevision == _practiceRevision &&
                        pkRoundId == _pkRoundId && _practiceReference != null)
                        ExitPracticeMode();
                    RestoreRecordControls();
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                }
            }
        }

        private void RestoreRecordControls()
        {
            SetCaptureControlsEnabled(true);
            RecordButton.IsEnabled = MicrophoneSelector.Items.Count > 0 && HasAnySpeechModel;
            CalibrateButton.IsEnabled = MicrophoneSelector.Items.Count > 0 && !_isCalibrating;
            ApplyRecordButtonVisual(RecordButtonVisualState.Idle);
        }

        private bool IsCaptureOrRecognitionBusy() =>
            _recordButtonState != RecordButtonVisualState.Idle || _audioCapture?.IsRecording == true;

        private void SetCaptureControlsEnabled(bool enabled)
        {
            StudentRoleRadio.IsEnabled = enabled;
            TeacherRoleRadio.IsEnabled = enabled;
            LangAutoRadio.IsEnabled = enabled;
            LangEnglishRadio.IsEnabled = enabled;
            LangChineseRadio.IsEnabled = enabled;
            ScenarioSelector.IsEnabled = enabled;
            MicrophoneSelector.IsEnabled = enabled;
            PlacementSelector.IsEnabled = enabled;
            HoldToTalkCheckBox.IsEnabled = enabled;
            SendTextButton.IsEnabled = enabled;
            SwitchToKeyboardButton.IsEnabled = enabled;
            SwitchToVoiceButton.IsEnabled = enabled;
        }

        private void PreviewTimer_Tick(object sender, EventArgs e)
        {
            if (_closing || _audioCapture == null || !_audioCapture.IsRecording ||
                (_previewTask != null && !_previewTask.IsCompleted))
                return;
            Guid sessionId = _sessionId;
            _previewTask = UpdateTranscriptPreviewAsync(sessionId, _previewCancellation?.Token ?? CancellationToken.None);
            TrackBackgroundTask(_previewTask);
        }

        private void RecordingLimitTimer_Tick(object sender, EventArgs e)
        {
            _recordingLimitTimer.Stop();
            if (_audioCapture == null || _recordButtonState != RecordButtonVisualState.Recording) return;
            SessionStatusText.Text = "单次录音已达 10 分钟安全上限，正在自动识别…";
            StartOperation(FinishRecordingAsync);
        }

        private async Task UpdateTranscriptPreviewAsync(Guid sessionId, CancellationToken cancellationToken)
        {
            try
            {
                AudioClip snapshot = await _audioCapture.GetSnapshotAsync(cancellationToken);
                if (snapshot.Duration < TimeSpan.FromSeconds(1)) return;
                var request = new SpeechRecognitionRequest(snapshot, _recordingLanguage, sessionId,
                    Guid.NewGuid(), revision: 0);
                SpeechRecognitionResult result = await _services.SpeechRecognition.TranscribeAsync(request, cancellationToken);
                if (cancellationToken.IsCancellationRequested || !IsCurrentSession(sessionId) ||
                    _audioCapture == null || !_audioCapture.IsRecording ||
                    string.IsNullOrWhiteSpace(result.Text))
                    return;
                TranscriptPreviewText.Text = result.Text;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                if (!IsCurrentSession(sessionId) || _audioCapture == null || !_audioCapture.IsRecording) return;
                _previewTimer.Stop();
                TranscriptPreviewText.Text = "实时预览暂不可用，停止录音后仍会完整识别。";
                ClassroomAiLog.Error("Classroom speech preview failed.", exception);
            }
        }

        // ==================== Conversation & AI Pipeline ====================

        private async Task ProcessIncomingAsync(MessageCard card, SpeechLanguage language, Guid sessionId)
        {
            using (var turnCts = CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token))
            {
                _turnCancellation = turnCts;
                _activeTurnStudentCard = card;
                _turnCancelledByUser = false;
                CancellationToken token = turnCts.Token;
                _processingTurn = true;
                SetCaptureControlsEnabled(false);
                ExitCardEditMode(card, restoreText: false);
                RecordButton.IsEnabled = false;
                ApplyRecordButtonVisual(RecordButtonVisualState.Busy);
                CalibrateButton.IsEnabled = false;
                CancelTurnButton.Visibility = Visibility.Visible;

                try
                {
                    string text = card.SourceTextBox.Text.Trim();
                    if (text.Length == 0 || !IsCurrentSession(sessionId)) return;
                    card.StatusText.Text = "处理中…";

                    bool deferStudentTranslation = card.Role == ClassroomRole.Student && HasTutorEngine;
                    if (!deferStudentTranslation && ShowTranslationsCheckBox.IsChecked == true)
                    {
                        card.TranslationExpanded = true;
                        StartOperation(() => TranslateCardSafelyAsync(card, sessionId, token, language));
                    }
                    if (!IsCurrentSession(sessionId)) return;

                    if (card.Role == ClassroomRole.Student)
                    {
                        CancelAllGrammarReviews();
                        _replyHintCancellation?.Cancel();
                        IReadOnlyList<ConversationMessage> previousMessages = BuildConversationHistory();
                        AddHistoryEntry(card.TurnId, ClassroomRole.Student, text);
                        // Instant (<1ms) offline K12 rule pre-check: surface obvious errors immediately
                        // before waiting for tutor reply, TTS playback, or background LLM review.
                        TryApplyInstantRuleGrammarPreview(card, sessionId);
                        if (!HasTutorEngine)
                        {
                            SessionStatusText.Text = "已保留发言，请安装本地外教模型包并重新打开窗口。";
                            StartOperation(() => ReviewInBackgroundAsync(card, sessionId, token));
                            if (card.RecordedPracticeAudio != null)
                                StartOperation(() => ScoreSpokenConversationCardAsync(card, sessionId, token));
                            return;
                        }

                        TutorAvatar.SetState(TutorAvatarState.Thinking);
                        SessionStatusText.Text = $"{_activeTutorName} 正在思考回复…（识别有误可点左下「✕ 取消重说」）";
                        if (string.IsNullOrEmpty(card.GrammarStatusLabel))
                            card.StatusText.Text = "已发送";

                        bool onlineApiActive = _services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled();
                        bool onlinePronunciationActive = !string.IsNullOrEmpty(
                            TutorK12Helpers.FormatOnlineEngineTag(GetPronunciationBackendDescription()));
                        int grammarReviewStarted = 0;
                        int pronunciationScoreStarted = 0;
                        void TryStartGrammarReviewNow()
                        {
                            if (token.IsCancellationRequested || _closing || !IsCurrentSession(sessionId)) return;
                            if (Interlocked.Exchange(ref grammarReviewStarted, 1) != 0) return;
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (_closing || !IsCurrentSession(sessionId) || token.IsCancellationRequested) return;
                                StartOperation(() => ReviewInBackgroundAsync(card, sessionId, token));
                            }));
                        }
                        void TryStartPronunciationScoreNow()
                        {
                            if (card.RecordedPracticeAudio == null || token.IsCancellationRequested ||
                                _closing || !IsCurrentSession(sessionId)) return;
                            if (Interlocked.Exchange(ref pronunciationScoreStarted, 1) != 0) return;
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (_closing || !IsCurrentSession(sessionId) || token.IsCancellationRequested) return;
                                StartOperation(() => ScoreSpokenConversationCardAsync(card, sessionId, token));
                            }));
                        }

                        // Surface listen-and-compare controls immediately on the student's spoken card.
                        if (card.RecordedPracticeAudio != null)
                        {
                            bool scoreImmediately = onlineApiActive || onlinePronunciationActive;
                            PreparePendingSpokenCardActionBar(card, scoreImmediately);
                            if (scoreImmediately)
                                TryStartPronunciationScoreNow();
                        }

                        // Online APIs handle concurrent requests cleanly: run full LLM grammar review
                        // in true parallel with the tutor's reply instead of waiting until after speech ends.
                        if (onlineApiActive)
                            TryStartGrammarReviewNow();

                        string coursewareReference = null;
                        if (_coursewareContextEnabled && _services.GetCoursewareContext != null)
                        {
                            try
                            {
                                CoursewareContextResult cwResult = _services.GetCoursewareContext(text, onlineApiActive);
                                if (cwResult != null && !string.IsNullOrWhiteSpace(cwResult.ContextText))
                                {
                                    coursewareReference = cwResult.ContextText;
                                    string cwHint = cwResult.IsOnlineFullDeck
                                        ? $"📖 已附带全课件 {cwResult.TotalPageCount} 页（当前第 {cwResult.ActivePageNumber} 页）"
                                        : $"📖 已读取第 {string.Join("、", cwResult.IncludedPageNumbers)} 页" +
                                          (cwResult.IncludedOutline ? " + 全目录" : string.Empty);
                                    SessionStatusText.Text = $"{_activeTutorName} 正在结合课件思考回复…（{cwHint}）";
                                }
                            }
                            catch (Exception cwError)
                            {
                                ClassroomAiLog.Error("Failed to extract live whiteboard courseware context.", cwError);
                            }
                        }

                        var request = new TutorRequest(
                            text, CurrentTopic, previousMessages, sessionId, card.TurnId,
                            _difficulty, _activeTutorName, coursewareReference);
                        MessageCard tutorCard = AddMessageCard(ClassroomRole.Tutor, string.Empty, editable: false, rawTranscript: null, SpeechLanguage.English);
                        tutorCard.TurnId = card.TurnId;
                        tutorCard.IsGenerating = true;
                        tutorCard.StatusText.Text = "正在生成回复…";

                        var streamSafetyBuffer = new K12ContentGuard.SafeStreamBuffer();
                        bool streamedAnySentence = false;
                        bool streamBlockedBySafety = false;
                        int postTasksTriggered = 0;
                        int tutorTranslationStarted = 0;
                        var postReplySync = new object();
                        bool replyFinished = false;
                        bool synthesisFinished = false;
                        bool IsReplyFinished() { lock (postReplySync) return replyFinished; }
                        void MarkReplyFinished() { lock (postReplySync) replyFinished = true; }
                        void MarkSynthesisFinished() { lock (postReplySync) synthesisFinished = true; }
                        Task tutorTranslationTask = Task.CompletedTask;
                        void EnsureTutorTranslationStartedOnUiThread()
                        {
                            if (!IsReplyFinished() || token.IsCancellationRequested || _closing || !IsCurrentSession(sessionId)) return;
                            if (Interlocked.Exchange(ref tutorTranslationStarted, 1) != 0) return;
                            if (ShowTranslationsCheckBox.IsChecked == true)
                            {
                                tutorCard.TranslationExpanded = true;
                                tutorTranslationTask = TranslateCardSafelyAsync(tutorCard, sessionId, token, SpeechLanguage.English);
                                TrackBackgroundTask(tutorTranslationTask);
                            }
                        }
                        void TryStartTutorTranslationNow()
                        {
                            if (!IsReplyFinished() || token.IsCancellationRequested || _closing || !IsCurrentSession(sessionId)) return;
                            if (Volatile.Read(ref tutorTranslationStarted) != 0) return;
                            Dispatcher.BeginInvoke(new Action(EnsureTutorTranslationStartedOnUiThread));
                        }
                        void TryStartPostReplyBackgroundTasks()
                        {
                            bool bothFinished;
                            lock (postReplySync)
                                bothFinished = replyFinished && synthesisFinished;
                            if (!bothFinished || token.IsCancellationRequested) return;
                            if (Interlocked.Exchange(ref postTasksTriggered, 1) != 0) return;
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (_closing || !IsCurrentSession(sessionId) || token.IsCancellationRequested) return;
                                EnsureTutorTranslationStartedOnUiThread();
                                TryStartPronunciationScoreNow();

                                if (onlineApiActive)
                                {
                                    TryStartGrammarReviewNow();
                                    if (ShowTranslationsCheckBox.IsChecked == true)
                                    {
                                        card.TranslationExpanded = true;
                                        StartOperation(() => TranslateCardSafelyAsync(card, sessionId, token, language));
                                    }
                                    return;
                                }

                                // Offline local LLM shares one worker queue: serialize post-reply work by user visibility
                                // (tutor subtitle -> student grammar -> student subtitle -> low-priority reply hints) so
                                // background hints never stall visible translations or inflate translation latency.
                                StartOperation(async () =>
                                {
                                    try { await tutorTranslationTask; } catch { }
                                    if (!IsCurrentSession(sessionId) || token.IsCancellationRequested || !_cards.Contains(card)) return;

                                    if (Interlocked.Exchange(ref grammarReviewStarted, 1) == 0)
                                    {
                                        try { await ReviewInBackgroundAsync(card, sessionId, token); } catch { }
                                    }
                                    if (!IsCurrentSession(sessionId) || token.IsCancellationRequested || !_cards.Contains(card)) return;

                                    if (ShowTranslationsCheckBox.IsChecked == true)
                                    {
                                        card.TranslationExpanded = true;
                                        await TranslateCardSafelyAsync(card, sessionId, token, language);
                                    }
                                    if (!IsCurrentSession(sessionId) || token.IsCancellationRequested || !_cards.Contains(tutorCard)) return;

                                    if (!string.IsNullOrWhiteSpace(tutorCard.SourceTextBox.Text))
                                    {
                                        ScenarioOption sc = ScenarioSelector.SelectedItem as ScenarioOption;
                                        StartDynamicReplyHints(tutorCard.SourceTextBox.Text, text,
                                            sc?.Starters?.ToArray() ?? Array.Empty<string>(), token);
                                    }
                                });
                            }));
                        }

                        using (var speechCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                        using (var speechStream = new SpeechStreamSession(_services.SpeechSynthesis, speechCts.Token, () =>
                        {
                            MarkSynthesisFinished();
                            TryStartPostReplyBackgroundTasks();
                        }))
                        {
                            _activeSpeechCancellation = speechCts;
                            Task playbackTask = PlaySpeechStreamAsync(speechStream, sessionId, speechCts.Token,
                                isStreamingWithLlm: true, onFirstClipPlaying: TryStartPronunciationScoreNow);
                            bool playbackAwaited = false;
                            var streamGate = new object();
                            bool streamAcceptingChunks = true;
                            try
                            {
                                // Use synchronous IProgress<string> so every streamed chunk reaches
                                // streamSafetyBuffer and speechStream BEFORE ReplyAsync can return.
                                // Standard Progress<T> posts asynchronously to WPF Dispatcher, which
                                // allowed await ReplyAsync / IsGenerating=false / CompleteInput() to
                                // race ahead of trailing chunks and silently drop the last sentence(s).
                                IProgress<string> progress = new SynchronousProgress<string>(chunk =>
                                {
                                    if (string.IsNullOrEmpty(chunk)) return;
                                    IReadOnlyList<string> safeSentences = null;
                                    bool newlyBlocked = false;
                                    lock (streamGate)
                                    {
                                        if (!streamAcceptingChunks || !IsCurrentSession(sessionId) ||
                                            token.IsCancellationRequested || streamBlockedBySafety)
                                            return;
                                        safeSentences = streamSafetyBuffer.Push(chunk);
                                        if (streamSafetyBuffer.IsBlocked)
                                        {
                                            streamBlockedBySafety = true;
                                            newlyBlocked = true;
                                        }
                                        else
                                        {
                                            foreach (string safeSegment in safeSentences)
                                            {
                                                string safeSpeech = K12ContentGuard.SanitizeStreamSentenceForSpeech(safeSegment);
                                                if (!string.IsNullOrEmpty(safeSpeech))
                                                {
                                                    streamedAnySentence = true;
                                                    speechStream.EnqueueSentence(safeSpeech);
                                                }
                                            }
                                        }
                                    }

                                    if (newlyBlocked)
                                    {
                                        string redirect = K12ContentGuard.BuildSafeRedirect(CurrentTopic);
                                        Dispatcher.BeginInvoke(new Action(() =>
                                        {
                                            if (_closing || !IsCurrentSession(sessionId) || !tutorCard.IsGenerating || token.IsCancellationRequested)
                                                return;
                                            tutorCard.SourceTextBox.Text = redirect;
                                            ConversationScrollViewer.ScrollToEnd();
                                        }));
                                        return;
                                    }

                                    if (safeSentences != null && safeSentences.Count > 0)
                                    {
                                        string displayAppend = string.Concat(safeSentences);
                                        Dispatcher.BeginInvoke(new Action(() =>
                                        {
                                            if (_closing || !IsCurrentSession(sessionId) || !tutorCard.IsGenerating || token.IsCancellationRequested)
                                                return;
                                            tutorCard.SourceTextBox.AppendText(displayAppend);
                                            ConversationScrollViewer.ScrollToEnd();
                                        }));
                                    }
                                });

                                TutorReply reply;
                                try
                                {
                                    reply = await _services.Conversation.ReplyAsync(request, progress, token);
                                }
                                catch (OperationCanceledException)
                                {
                                    throw;
                                }
                                catch (Exception exception)
                                {
                                    _cards.Remove(tutorCard);
                                    ConversationPanel.Children.Remove(tutorCard.Container);
                                    card.StatusText.Text = "回复失败，可点「订正」或「撤回重说」";
                                    SessionStatusText.Text = "无法生成外教回复，请检查本地模型包。";
                                    AudioQualityStatusText.Text = exception.Message;
                                    ClassroomAiLog.Error("The local English tutor could not generate a reply.", exception);
                                    return;
                                }
                                finally
                                {
                                    lock (streamGate) { streamAcceptingChunks = false; }
                                    tutorCard.IsGenerating = false;
                                }

                                if (!IsCurrentSession(sessionId) || token.IsCancellationRequested)
                                {
                                    return;
                                }

                                AddHistoryEntry(reply.TurnId, ClassroomRole.Tutor, reply.Text);
                                tutorCard.SourceTextBox.Text = reply.Text;
                                PopulateClickableEnglishWords(tutorCard, reply.Text);
                                tutorCard.StatusText.Text = $"{reply.Elapsed.TotalMilliseconds:F0} ms";
                                bool deferOfflineHints = !(_services.IsOnlineApiEnabled != null && _services.IsOnlineApiEnabled());
                                UpdateReplyHintChips(reply.Text, text, deferDynamicHint: deferOfflineHints);

                                bool needFullFallbackEnqueue;
                                lock (streamGate)
                                {
                                    if (string.Equals(reply.Text, K12ContentGuard.BuildSafeRedirect(CurrentTopic), StringComparison.Ordinal))
                                        streamBlockedBySafety = true;

                                    if (streamedAnySentence && !streamBlockedBySafety)
                                    {
                                        string safeTailSegment = streamSafetyBuffer.Flush();
                                        if (streamSafetyBuffer.IsBlocked)
                                        {
                                            streamBlockedBySafety = true;
                                        }
                                        else
                                        {
                                            string tail = K12ContentGuard.SanitizeStreamSentenceForSpeech(safeTailSegment);
                                            if (!string.IsNullOrEmpty(tail))
                                                speechStream.EnqueueSentence(tail);
                                        }
                                    }
                                    needFullFallbackEnqueue = !streamedAnySentence || streamBlockedBySafety;
                                }
                                if (needFullFallbackEnqueue)
                                {
                                    foreach (string sentence in SpeechSentenceSplitter.SplitIntoSentences(reply.Text))
                                    {
                                        string safeSpeech = K12ContentGuard.SanitizeStreamSentenceForSpeech(sentence);
                                        if (!string.IsNullOrEmpty(safeSpeech))
                                            speechStream.EnqueueSentence(safeSpeech);
                                    }
                                }

                                MarkReplyFinished();
                                speechStream.CompleteInput();
                                // Kick off pronunciation scoring as soon as reply generation completes
                                // (or earlier when the first clip starts playing) instead of waiting for all TTS chunks.
                                TryStartPronunciationScoreNow();
                                // Prioritize tutor subtitle translation IMMEDIATELY once reply text is ready (without waiting
                                // for TTS synthesis or sitting behind slow LLM grammar review — instant rule grammar already ran at t=0!),
                                // so Chinese subtitles appear WHILE the tutor is still reading aloud instead of after audio ends.
                                TryStartTutorTranslationNow();
                                TryStartGrammarReviewNow();
                                UpdateStageSubtitle($"🤖 {_activeTutorName}", reply.Text, string.Empty);
                                TryStartPostReplyBackgroundTasks();
                                await playbackTask;
                                playbackAwaited = true;
                                if (!_playbackInterruptedByUser && !_turnCancelledByUser)
                                    ScheduleContinuousAutoListenIfEnabled(sessionId);
                            }
                            finally
                            {
                                if (!playbackAwaited)
                                {
                                    speechCts.Cancel();
                                    speechStream.CompleteInput();
                                    try { await playbackTask; }
                                    catch (OperationCanceledException) { }
                                    catch (Exception playbackError)
                                    {
                                        ClassroomAiLog.Error("Tutor speech playback cleanup failed.", playbackError);
                                    }
                                }
                                if (ReferenceEquals(_activeSpeechCancellation, speechCts))
                                    _activeSpeechCancellation = null;
                            }
                        }
                    }
                    else
                    {
                        AddHistoryEntry(card.TurnId, ClassroomRole.Teacher, text);
                        card.StatusText.Text = "已记入上下文";
                        SessionStatusText.Text = $"教师发言已记录，切换「学生对话」即可与 {_activeTutorName} 交流。";
                    }
                }
                catch (OperationCanceledException) when (_turnCancelledByUser && IsCurrentSession(sessionId))
                {
                    RemoveTurnCompletely(card.TurnId);
                    SessionStatusText.Text = "已取消刚才的识别发言，点击蓝色麦克风重新说吧！";
                }
                finally
                {
                    _processingTurn = false;
                    CancelTurnButton.Visibility = Visibility.Collapsed;
                    if (ReferenceEquals(_turnCancellation, turnCts))
                        _turnCancellation = null;
                    if (ReferenceEquals(_activeTurnStudentCard, card))
                        _activeTurnStudentCard = null;
                    if (_turnCancelledByUser && IsCurrentSession(sessionId))
                    {
                        RemoveTurnCompletely(card.TurnId);
                        SessionStatusText.Text = "已取消刚才的识别发言，点击蓝色麦克风重新说吧！";
                    }
                    _turnCancelledByUser = false;
                    if (IsCurrentSession(sessionId))
                    {
                        RestoreRecordControls();
                        bool hasGrammarErrors = card.GrammarResult != null && card.GrammarResult.Corrections.Count > 0;
                        TutorAvatar.SetState(hasGrammarErrors ? TutorAvatarState.Encouraging : TutorAvatarState.Idle);
                    }
                }
            }
        }

        private static void CancelCardGrammarReview(MessageCard card)
        {
            if (card == null) return;
            try { card.GrammarCancellation?.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        private void CancelAllGrammarReviews()
        {
            foreach (MessageCard card in _cards)
                CancelCardGrammarReview(card);
            CancelCardGrammarReview(_activeTurnStudentCard);
        }

        private async Task ReviewInBackgroundAsync(MessageCard card, Guid sessionId, CancellationToken token)
        {
            if (card == null || !IsCurrentSession(sessionId) || token.IsCancellationRequested) return;
            CancelCardGrammarReview(card);
            using (var cancellation = LinkBackgroundTurnToSession(token))
            {
                card.GrammarCancellation = cancellation;
                try { await ReviewGrammarAsync(card, sessionId, cancellation.Token); }
                finally
                {
                    if (ReferenceEquals(card.GrammarCancellation, cancellation))
                        card.GrammarCancellation = null;
                }
            }
        }

        // Background work can outlive ProcessIncomingAsync and its using-scoped turnCts.
        // On .NET Framework 4.8, CreateLinkedTokenSource throws ObjectDisposedException if
        // a source token has already been disposed, whereas IsCancellationRequested is safe.
        internal CancellationTokenSource LinkBackgroundTurnToSession(CancellationToken token)
        {
            if (!token.CanBeCanceled)
                return CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token);
            if (token.IsCancellationRequested)
            {
                var canceled = CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token);
                canceled.Cancel();
                return canceled;
            }
            try
            {
                return CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token, token);
            }
            catch (ObjectDisposedException)
            {
                return CancellationTokenSource.CreateLinkedTokenSource(_sessionCancellation.Token);
            }
        }

        private async Task TranslateCardAsync(MessageCard card, Guid sessionId, CancellationToken token,
            SpeechLanguage? language = null)
        {
            if (!IsCurrentSession(sessionId) || token.IsCancellationRequested || card == null || !_cards.Contains(card)) return;
            string text = card.SourceTextBox.Text.Trim();
            if (text.Length == 0) return;
            long revision = ++card.Revision;
            TranslationDirection direction = GetTranslationDirection(card.Role, language, text);
            var request = new TranslationRequest(text, direction, sessionId, card.TurnId, revision);
            CancellationTokenSource previousCancellation = card.TranslationCancellation;
            previousCancellation?.Cancel();
            var translationCancellation = LinkBackgroundTurnToSession(token);
            card.TranslationCancellation = translationCancellation;

            card.TranslationStatusText.Text = "正在翻译…";
            if (card.ReadTranslationButton != null)
                card.ReadTranslationButton.Visibility = Visibility.Collapsed;
            card.TranslationPanel.Visibility = Visibility.Visible;
            try
            {
                TranslationResult result = await _services.Translation.TranslateAsync(request, translationCancellation.Token);
                if (_closing || !IsCurrentSession(sessionId) || !_cards.Contains(card) ||
                    translationCancellation.IsCancellationRequested ||
                    !ReferenceEquals(card.TranslationCancellation, translationCancellation) ||
                    card.Revision != revision || card.SourceTextBox.Text.Trim() != text ||
                    result == null || result.TurnId != card.TurnId || result.Revision != revision)
                    return;
                card.TranslationText.Text = result.TranslatedText;
                if (ReferenceEquals(card, _cards.LastOrDefault()))
                {
                    string spk = card.Role == ClassroomRole.Tutor ? $"🤖 {_activeTutorName}"
                        : (card.Role == ClassroomRole.Teacher ? "👩‍🏫 教师"
                            : (string.IsNullOrWhiteSpace(card.StudentName) ? "👤 学生" : $"👤 {card.StudentName}"));
                    UpdateStageSubtitle(spk, card.SourceTextBox.Text.Trim(), result.TranslatedText,
                        card.PronunciationSummary?.OverallScore);
                }
                if (card.ReadTranslationButton != null)
                {
                    bool hasText = !string.IsNullOrWhiteSpace(result.TranslatedText);
                    string readLabel = ContainsChineseCharacters(result.TranslatedText)
                        ? "读中文"
                        : "读英文";
                    card.ReadTranslationButton.Content = TutorActionIcons.BuildButtonContent(
                        TutorActionIconKind.Speaker, readLabel, withBadge: false, iconSize: 13.5);
                    card.ReadTranslationButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
                }
                string engineTag = TutorK12Helpers.FormatEngineDisplayTag(result.ProviderName);
                card.TranslationStatusText.Text = result.Status == TranslationStatus.PhraseMatched
                    ? "课堂短语"
                    : result.Status == TranslationStatus.DirectionRequired
                        ? "方向不明确"
                        : result.Status == TranslationStatus.Unchanged
                            ? "原样保留"
                            : (string.IsNullOrEmpty(engineTag)
                                ? $"{result.Elapsed.TotalMilliseconds:F0} ms"
                                : $"{engineTag} · {result.Elapsed.TotalMilliseconds:F0} ms");
                card.TranslationPanel.Visibility = card.TranslationExpanded
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                ConversationScrollViewer.ScrollToEnd();
            }
            finally
            {
                if (ReferenceEquals(card.TranslationCancellation, translationCancellation))
                    card.TranslationCancellation = null;
                translationCancellation.Dispose();
            }
        }

        private TranslationDirection GetTranslationDirection(ClassroomRole role, SpeechLanguage? language, string sourceText)
        {
            TranslationDirection detected = LanguageDirectionDetector.Detect(sourceText);
            if (role == ClassroomRole.Tutor)
            {
                return detected == TranslationDirection.ChineseToEnglish
                    ? TranslationDirection.ChineseToEnglish
                    : TranslationDirection.EnglishToChinese;
            }
            // Prefer actual script detection over ASR language tag so a mis-tagged Chinese sentence
            // is never routed to EnglishToChinese (or vice versa).
            if (detected == TranslationDirection.EnglishToChinese || detected == TranslationDirection.ChineseToEnglish)
                return detected;
            SpeechLanguage effectiveLanguage = language ?? SelectedLanguage;
            if (effectiveLanguage == SpeechLanguage.English) return TranslationDirection.EnglishToChinese;
            if (effectiveLanguage == SpeechLanguage.Chinese) return TranslationDirection.ChineseToEnglish;
            return TranslationDirection.Auto;
        }

        private IReadOnlyList<GrammarCorrection> TryApplyInstantRuleGrammarPreview(MessageCard card, Guid sessionId)
        {
            if (card == null || card.Role != ClassroomRole.Student || !IsCurrentSession(sessionId))
                return Array.Empty<GrammarCorrection>();
            string source = card.SourceTextBox.Text.Trim();
            if (!ContainsEnglishWord(source))
                return Array.Empty<GrammarCorrection>();

            var ruleReq = new GrammarFeedbackRequest(source, string.Empty, sessionId, card.TurnId);
            GrammarFeedbackResult ruleResult = _instantRuleGrammar.ReviewAsync(ruleReq, CancellationToken.None)
                .GetAwaiter().GetResult();
            var combined = new List<GrammarCorrection>();
            if (ruleResult?.Corrections != null)
                combined.AddRange(ruleResult.Corrections);
            try { _services.DictionaryProvider?.AppendOfflineSpellingCorrections(source, combined); }
            catch { }
            IReadOnlyList<GrammarCorrection> ruleValid = GrammarCorrectionValidator.KeepMatchingRanges(
                source, combined);
            if (ruleValid.Count > 0)
                RenderGrammarFeedbackCard(card, source, ruleReq, ruleValid, ruleResult?.Elapsed ?? TimeSpan.Zero);
            return ruleValid;
        }

        private static bool AreSameGrammarCorrections(
            IReadOnlyList<GrammarCorrection> left,
            IReadOnlyList<GrammarCorrection> right)
        {
            if (left == null || right == null) return false;
            if (left.Count != right.Count) return false;
            for (int i = 0; i < left.Count; i++)
            {
                if (left[i].StartIndex != right[i].StartIndex ||
                    left[i].Length != right[i].Length ||
                    !string.Equals(left[i].SuggestedFragment, right[i].SuggestedFragment, StringComparison.Ordinal) ||
                    !string.Equals(left[i].Explanation, right[i].Explanation, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private async Task ReviewGrammarAsync(MessageCard card, Guid sessionId, CancellationToken token)
        {
            if (card == null || !_cards.Contains(card)) return;
            string source = card.SourceTextBox.Text.Trim();
            if (!ContainsEnglishWord(source))
            {
                card.GrammarResult = null;
                card.FeedbackPanel.Children.Clear();
                card.GrammarStatusLabel = "中文提问";
                RefreshStudentCardStatusText(card);
                return;
            }

            // Ensure edits ("订正") also get instant <1ms rule feedback while the full LLM review runs
            IReadOnlyList<GrammarCorrection> ruleValid = Array.Empty<GrammarCorrection>();
            if (card.GrammarResult == null || !string.Equals(card.GrammarResult.OriginalText, source, StringComparison.Ordinal))
                ruleValid = TryApplyInstantRuleGrammarPreview(card, sessionId);
            else
            {
                var quickReq = new GrammarFeedbackRequest(source, string.Empty, sessionId, card.TurnId);
                GrammarFeedbackResult quickRes = _instantRuleGrammar.ReviewAsync(quickReq, CancellationToken.None).GetAwaiter().GetResult();
                var quickCombined = new List<GrammarCorrection>();
                if (quickRes?.Corrections != null)
                    quickCombined.AddRange(quickRes.Corrections);
                try { _services.DictionaryProvider?.AppendOfflineSpellingCorrections(source, quickCombined); }
                catch { }
                ruleValid = GrammarCorrectionValidator.KeepMatchingRanges(source, quickCombined);
            }

            var request = new GrammarFeedbackRequest(source, BuildContextString(card.TurnId), sessionId, card.TurnId);
            GrammarFeedbackResult result;
            try
            {
                result = await _services.GrammarFeedback.ReviewAsync(request, token);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                if (ruleValid.Count == 0 && !_closing && IsCurrentSession(sessionId) && _cards.Contains(card))
                    card.StatusText.Text = "语法分析暂不可用";
                ClassroomAiLog.Error("Local grammar feedback failed.", exception);
                return;
            }

            if (token.IsCancellationRequested || !IsCurrentSession(sessionId) || !_cards.Contains(card) ||
                card.TurnId != request.TurnId ||
                source != card.SourceTextBox.Text.Trim())
                return;

            IReadOnlyList<GrammarCorrection> modelValid = GrammarCorrectionValidator.KeepMatchingRanges(
                source, result.Corrections);
            // The completed review may contain interdependent edits. A preview must not replace half of them.
            IReadOnlyList<GrammarCorrection> merged = ruleValid.Count > 0
                ? GrammarCorrectionValidator.Merge(source, modelValid, ruleValid)
                : modelValid;

            // Avoid unnecessary UI redraw / flicker if the instant rule preview already displayed identical results
            if (merged.Count > 0 && card.GrammarResult != null &&
                string.Equals(card.GrammarResult.OriginalText, source, StringComparison.Ordinal) &&
                AreSameGrammarCorrections(card.GrammarResult.Corrections, merged))
            {
                return;
            }

            RenderGrammarFeedbackCard(card, source, request, merged, result.Elapsed);
        }

        private void RenderGrammarFeedbackCard(
            MessageCard card,
            string source,
            GrammarFeedbackRequest request,
            IReadOnlyList<GrammarCorrection> valid,
            TimeSpan elapsed)
        {
            if (_closing || card == null || !_cards.Contains(card)) return;
            card.GrammarResult = valid.Count > 0
                ? new GrammarFeedbackResult(request, valid, BuildPolishedSentence(source, valid), elapsed)
                : null;
            card.FeedbackPanel.Children.Clear();
            if (valid.Count == 0)
            {
                card.GrammarStatusLabel = "✓ 未发现语法错误";
                RefreshStudentCardStatusText(card);
                return;
            }

            string polishedSentence = BuildPolishedSentence(source, valid);
            var feedbackCard = new Border
            {
                Background = ErrorCardBg,
                BorderBrush = ErrorCardBorder,
                BorderThickness = new Thickness(3, 1, 1, 1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 8, 0, 0)
            };
            var stack = new StackPanel();

            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 6)
            };
            headerRow.Children.Add(new Border
            {
                Background = ErrorAccentBarBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "语法错误",
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                }
            });
            headerRow.Children.Add(new TextBlock
            {
                Text = $"发现 {valid.Count} 处错误 · 请按下方红绿对照改正",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = ErrorTitleBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(headerRow);

            // Explicit inline error comparison: red highlight + strikethrough for mistake, green highlight + bold for fix
            var diffBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = ErrorCardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 0, 7)
            };
            var diffBlock = new TextBlock
            {
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                Foreground = PrimaryTextBrush
            };
            int cursor = 0;
            foreach (GrammarCorrection correction in valid)
            {
                if (correction.StartIndex > cursor)
                    diffBlock.Inlines.Add(new Run(source.Substring(cursor, correction.StartIndex - cursor)));

                var wrongRun = new Run(" " + correction.OriginalFragment + " ")
                {
                    Background = ErrorWrongBg,
                    Foreground = DiffWrongBrush,
                    FontWeight = FontWeights.Bold,
                    TextDecorations = TextDecorations.Strikethrough
                };
                diffBlock.Inlines.Add(wrongRun);
                diffBlock.Inlines.Add(new Run(" → ") { Foreground = ErrorTitleBrush, FontWeight = FontWeights.Bold });
                diffBlock.Inlines.Add(new Run(" " + correction.SuggestedFragment + " ")
                {
                    Background = ErrorFixBg,
                    Foreground = DiffFixBrush,
                    FontWeight = FontWeights.Bold
                });
                cursor = correction.StartIndex + correction.Length;
            }
            if (cursor < source.Length)
                diffBlock.Inlines.Add(new Run(source.Substring(cursor)));
            diffBorder.Child = diffBlock;
            stack.Children.Add(diffBorder);

            foreach (GrammarCorrection correction in valid)
            {
                string cat = GrammarCorrectionValidator.NormalizeCategory(correction.Category);
                Tuple<Brush, Brush> badgeColors = GetGrammarCategoryBadgeColors(cat);

                var row = new DockPanel
                {
                    LastChildFill = true,
                    Margin = new Thickness(0, 2, 0, 3)
                };
                var badge = new Border
                {
                    Background = badgeColors.Item1,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 1.5, 6, 1.5),
                    Margin = new Thickness(0, 1, 7, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock
                    {
                        Text = cat,
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = badgeColors.Item2
                    }
                };
                DockPanel.SetDock(badge, Dock.Left);
                row.Children.Add(badge);

                var detailBlock = new TextBlock
                {
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = ErrorBodyBrush,
                    LineHeight = 19
                };
                detailBlock.Inlines.Add(new Run("错在：") { FontWeight = FontWeights.Bold, Foreground = ErrorTitleBrush });
                detailBlock.Inlines.Add(new Run($"「{correction.OriginalFragment}」") { FontWeight = FontWeights.Bold, Foreground = DiffWrongBrush });
                detailBlock.Inlines.Add(new Run("，应改为：") { Foreground = ErrorBodyBrush });
                detailBlock.Inlines.Add(new Run($"「{correction.SuggestedFragment}」") { FontWeight = FontWeights.Bold, Foreground = DiffFixBrush });
                if (!string.IsNullOrWhiteSpace(correction.Explanation))
                {
                    detailBlock.Inlines.Add(new Run("（" + correction.Explanation.Trim() + "）")
                    {
                        Foreground = PrimaryTextBrush
                    });
                }
                row.Children.Add(detailBlock);
                stack.Children.Add(row);
            }

            if (!string.IsNullOrWhiteSpace(polishedSentence))
            {
                var correctBox = new Border
                {
                    Background = SuccessBgBrush,
                    BorderBrush = SuccessBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 4, 0, 0)
                };
                var correctText = new TextBlock
                {
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = SuccessTextBrush
                };
                correctText.Inlines.Add(new Run("✅ 正确说法：") { FontWeight = FontWeights.Bold });
                correctText.Inlines.Add(new Run(polishedSentence) { FontWeight = FontWeights.SemiBold, Foreground = PrimaryTextBrush });
                correctBox.Child = correctText;
                stack.Children.Add(correctBox);

                var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
                var chipStyle = (Style)FindResource("BubbleActionButton");
                var listenBetterBtn = new Button
                {
                    Content = "🔊 听正确读法",
                    Style = chipStyle,
                    Height = 27,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 6, 0),
                    Background = Brushes.White,
                    BorderBrush = ErrorCardBorder,
                    Foreground = ErrorTitleBrush,
                    Tag = polishedSentence
                };
                listenBetterBtn.Click += HintPreviewSpeak_Click;

                var practiceBetterBtn = new Button
                {
                    Content = "🎤 照着改读一遍",
                    Style = chipStyle,
                    Height = 27,
                    FontSize = 11.5,
                    Background = Brushes.White,
                    BorderBrush = SuccessBorderBrush,
                    Foreground = SuccessTextBrush,
                    Tag = polishedSentence
                };
                practiceBetterBtn.Click += (s, args) =>
                {
                    if (s is Button b && b.Tag is string sentence)
                        EnterPracticeMode(sentence);
                };

                actionRow.Children.Add(listenBetterBtn);
                actionRow.Children.Add(practiceBetterBtn);
                stack.Children.Add(actionRow);
            }

            feedbackCard.Child = stack;
            card.FeedbackPanel.Children.Add(feedbackCard);
            card.GrammarStatusLabel = $"❌ 发现 {valid.Count} 处语法错误";
            RefreshStudentCardStatusText(card);
            card.StatusText.Foreground = ErrorTitleBrush;
            if (!_services.AudioPlayback.IsPlaying && !_tutorReplyInProgress)
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
            ConversationScrollViewer.ScrollToEnd();
        }

        private static Tuple<Brush, Brush> GetGrammarCategoryBadgeColors(string category)
        {
            switch (category)
            {
                case "单复数":
                    return Tuple.Create(BadgePluralBg, BadgePluralFg);
                case "时态":
                case "主谓一致":
                    return Tuple.Create(BadgeTenseBg, BadgeTenseFg);
                case "介词":
                    return Tuple.Create(BadgePrepBg, BadgePrepFg);
                default:
                    return Tuple.Create(BadgeOtherBg, BadgeOtherFg);
            }
        }

        private static string BuildPolishedSentence(string source, IReadOnlyList<GrammarCorrection> corrections)
        {
            if (string.IsNullOrWhiteSpace(source) || corrections == null || corrections.Count == 0)
                return source;
            try
            {
                var ordered = corrections.OrderByDescending(c => c.StartIndex).ToList();
                string result = source;
                foreach (GrammarCorrection c in ordered)
                {
                    if (c.StartIndex >= 0 && c.Length >= 0 && c.StartIndex + c.Length <= result.Length)
                        result = result.Substring(0, c.StartIndex) + c.SuggestedFragment + result.Substring(c.StartIndex + c.Length);
                }
                return result.Trim();
            }
            catch
            {
                return source;
            }
        }

        private static bool ContainsChineseCharacters(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
                    return true;
            }
            return false;
        }

        private static bool ContainsEnglishWord(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            int asciiLetters = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    asciiLetters++;
                    if (asciiLetters >= 2) return true;
                }
            }
            return false;
        }

        private async Task SpeakReplyAsync(string text, Guid sessionId, CancellationToken token, float? speedOverride = null)
        {
            IReadOnlyList<string> sentences = SpeechSentenceSplitter.SplitIntoSentences(text);
            if (sentences.Count == 0) return;

            if (speedOverride.HasValue)
                _services.VoiceSettings?.SetTemporarySpeedOverride(speedOverride);

            using (var speechCts = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var speechStream = new SpeechStreamSession(_services.SpeechSynthesis, speechCts.Token, null))
            {
                _activeSpeechCancellation = speechCts;
                try
                {
                    foreach (string sentence in sentences)
                        speechStream.EnqueueSentence(sentence);
                    speechStream.CompleteInput();
                    await PlaySpeechStreamAsync(speechStream, sessionId, speechCts.Token, isStreamingWithLlm: false);
                }
                finally
                {
                    if (speedOverride.HasValue)
                        _services.VoiceSettings?.SetTemporarySpeedOverride(null);
                    if (ReferenceEquals(_activeSpeechCancellation, speechCts))
                        _activeSpeechCancellation = null;
                }
            }
        }

        private async Task PlaySpeechStreamAsync(SpeechStreamSession speechStream, Guid sessionId,
            CancellationToken token, bool isStreamingWithLlm, Action onFirstClipPlaying = null)
        {
            _tutorReplyInProgress = true;
            _playbackInterruptedByUser = false;
            if (!isStreamingWithLlm)
            {
                SetCaptureControlsEnabled(false);
                ApplyRecordButtonVisual(RecordButtonVisualState.Busy);
                RecordButton.IsEnabled = false;
                SessionStatusText.Text = "正在合成语音…";
            }

            bool spokeAnyClip = false;
            try
            {
                while (true)
                {
                    SpeechSynthesisResult speech = await speechStream.DequeueAudioAsync(token);
                    if (speech == null) break;
                    if (_closing || !IsCurrentSession(sessionId)) return;

                    UpdateSpeechEngineStatus(speech);

                    _speechLevels = speech.Audio.BitsPerSample == 16
                        ? AudioWaveform.GetRmsEnvelope(speech.Audio, speech.Audio.SampleRate * speech.Audio.Channels / 25)
                        : null;

                    if (!spokeAnyClip)
                    {
                        spokeAnyClip = true;
                        TutorAvatar.SetState(TutorAvatarState.Speaking);
                        ApplyRecordButtonVisual(RecordButtonVisualState.TutorSpeaking);
                        RecordButton.IsEnabled = true;
                        SessionStatusText.Text = $"{_activeTutorName} 正在朗读，点击按钮可随时打断。";
                        _playbackTimer.Start();
                        try { onFirstClipPlaying?.Invoke(); } catch { }
                    }

                    await _services.AudioPlayback.PlayAsync(speech.Audio, token);
                    if (_closing || !IsCurrentSession(sessionId)) return;
                }

                if (spokeAnyClip && !_closing && IsCurrentSession(sessionId))
                {
                    ApplyRecordButtonVisual(RecordButtonVisualState.EchoGuard);
                    RecordButton.IsEnabled = false;
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                    await Task.Delay(TimeSpan.FromMilliseconds(650), token);
                    SessionStatusText.Text = "轮到你啦！点击下方蓝色麦克风继续对话。";
                }
            }
            catch (OperationCanceledException)
            {
                if (spokeAnyClip && !_closing && IsCurrentSession(sessionId))
                {
                    try
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(450), _sessionCancellation.Token);
                    }
                    catch (OperationCanceledException) { }
                }
            }
            catch (SpeechSynthesisUnavailableException exception)
            {
                if (_closing) return;
                SessionStatusText.Text = "外教回复已显示字幕（本机暂无可用英语语音）。";
                AudioQualityStatusText.Text = exception.Message;
            }
            catch (Exception exception)
            {
                if (_closing) return;
                SessionStatusText.Text = "外教回复已显示字幕（语音播放暂不可用）。";
                AudioQualityStatusText.Text = exception.Message;
                ClassroomAiLog.Error("Local English tutor speech output failed.", exception);
            }
            finally
            {
                _playbackTimer.Stop();
                _speechLevels = null;
                _tutorReplyInProgress = false;
                if (!_closing)
                {
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                    if (!_processingTurn)
                        RestoreRecordControls();
                }
            }
        }

        private sealed class SynchronousProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;

            public SynchronousProgress(Action<T> handler)
            {
                _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            }

            public void Report(T value) => _handler(value);
        }

        private sealed class SpeechStreamSession : IDisposable
        {
            private readonly ILocalSpeechSynthesisService _speechService;
            private readonly CancellationToken _token;
            private readonly Action _onAllSynthesized;
            private readonly object _gate = new object();
            private readonly Queue<string> _pendingSentences = new Queue<string>();
            private readonly Queue<SpeechSynthesisResult> _readyClips = new Queue<SpeechSynthesisResult>();
            private readonly SemaphoreSlim _sentenceSignal = new SemaphoreSlim(0);
            private readonly SemaphoreSlim _clipSignal = new SemaphoreSlim(0);
            private readonly Task _workerTask;
            private bool _inputCompleted;
            private bool _synthesisCompleted;
            private Exception _synthesisError;
            private bool _disposed;

            public SpeechStreamSession(ILocalSpeechSynthesisService speechService, CancellationToken token,
                Action onAllSynthesized)
            {
                _speechService = speechService;
                _token = token;
                _onAllSynthesized = onAllSynthesized;
                _workerTask = Task.Run(RunSynthesisLoopAsync);
            }

            public void EnqueueSentence(string sentence)
            {
                if (string.IsNullOrWhiteSpace(sentence)) return;
                lock (_gate)
                {
                    if (_inputCompleted || _disposed) return;
                    _pendingSentences.Enqueue(sentence.Trim());
                }
                SafeRelease(_sentenceSignal);
            }

            public void CompleteInput()
            {
                lock (_gate)
                {
                    if (_inputCompleted || _disposed) return;
                    _inputCompleted = true;
                }
                SafeRelease(_sentenceSignal);
            }

            private static void SafeRelease(SemaphoreSlim signal)
            {
                try { signal.Release(); }
                catch (ObjectDisposedException) { }
            }

            public async Task<SpeechSynthesisResult> DequeueAudioAsync(CancellationToken cancellationToken)
            {
                while (true)
                {
                    lock (_gate)
                    {
                        if (_readyClips.Count > 0)
                            return _readyClips.Dequeue();
                        if (_synthesisCompleted)
                        {
                            if (_synthesisError != null)
                                throw _synthesisError;
                            return null;
                        }
                    }

                    await _clipSignal.WaitAsync(cancellationToken);
                }
            }

            private async Task RunSynthesisLoopAsync()
            {
                try
                {
                    while (true)
                    {
                        string nextSentence = null;
                        bool done = false;
                        lock (_gate)
                        {
                            if (_pendingSentences.Count > 0)
                                nextSentence = _pendingSentences.Dequeue();
                            else if (_inputCompleted)
                                done = true;
                        }

                        if (done) break;
                        if (nextSentence == null)
                        {
                            await _sentenceSignal.WaitAsync(_token).ConfigureAwait(false);
                            continue;
                        }

                        SpeechSynthesisResult result = await _speechService
                            .SynthesizeAsync(nextSentence, _token)
                            .ConfigureAwait(false);

                        lock (_gate)
                        {
                            _readyClips.Enqueue(result);
                        }
                        SafeRelease(_clipSignal);
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    lock (_gate)
                    {
                        _synthesisError = ex;
                    }
                }
                finally
                {
                    lock (_gate)
                    {
                        _synthesisCompleted = true;
                    }
                    SafeRelease(_clipSignal);
                    try { _onAllSynthesized?.Invoke(); }
                    catch { }
                }
            }

            public void Dispose()
            {
                lock (_gate)
                {
                    if (_disposed) return;
                    _disposed = true;
                    _inputCompleted = true;
                }
                try { _sentenceSignal.Release(); } catch { }
                // Wait briefly only if already done; never block UI thread.
                _ = _workerTask.ContinueWith(_ =>
                {
                    _sentenceSignal.Dispose();
                    _clipSignal.Dispose();
                }, TaskScheduler.Default);
            }
        }

        private void PlaybackTimer_Tick(object sender, EventArgs e)
        {
            if (!_services.AudioPlayback.IsPlaying)
            {
                TutorAvatar.SetSpeakingLevel(0);
                return;
            }
            TimeSpan position = _services.AudioPlayback.PlaybackPosition;
            int index = (int)(position.TotalSeconds * 25);
            TutorAvatar.SetSpeakingLevel(_speechLevels != null && index >= 0 && index < _speechLevels.Count
                ? _speechLevels[index] * 8 : 0);
        }

        // ==================== Follow-Along Practice ====================

        // ProcessPracticeAsync and K12 pronunciation score card UI live in TutorWindow.Practice.cs

        // ==================== Manual Input & Bubble Actions ====================

        private void SendTextButton_Click(object sender, RoutedEventArgs e)
        {
            SendManualText();
        }

        private void ManualInputText_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
            {
                SendManualText();
                e.Handled = true;
            }
        }

        private void SendManualText()
        {
            if (_closing || _processingTurn || _tutorReplyInProgress || _isRestarting ||
                !SendTextButton.IsEnabled || string.IsNullOrWhiteSpace(ManualInputText.Text))
                return;
            if (_isCalibrating)
            {
                SessionStatusText.Text = "收音校准期间请等待完成后再发送文字。";
                return;
            }
            if (_audioCapture != null && _audioCapture.IsRecording)
            {
                SessionStatusText.Text = "请先停止录音，再发送文字。";
                return;
            }
            string text = ManualInputText.Text.Trim();
            ManualInputText.Clear();
            SendTextMessage(text, SelectedRole);
        }

        private void SendTextMessage(string text, ClassroomRole role)
        {
            if (string.IsNullOrWhiteSpace(text) || _closing || _processingTurn || _tutorReplyInProgress || _isRestarting)
                return;
            K12SafetyDecision safety = K12ContentGuard.CheckStudentInput(text, fromAsr: false);
            if (!safety.IsAllowed)
            {
                SessionStatusText.Text = safety.UserNotice;
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                return;
            }
            MessageCard card = AddMessageCard(role, text, editable: true, rawTranscript: null, SpeechLanguage.Auto);
            StartOperation(() => ProcessIncomingAsync(card, SpeechLanguage.Auto, _sessionId));
        }

        private void EditCard_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing ||
                _processingTurn || _tutorReplyInProgress || (_audioCapture != null && _audioCapture.IsRecording))
                return;
            card.OriginalTextBeforeEdit = card.SourceTextBox.Text;
            card.SourceTextBox.IsReadOnly = false;
            card.SourceTextBox.Background = Brushes.White;
            card.SourceTextBox.BorderBrush = EditBorderBrush;
            card.SourceTextBox.BorderThickness = new Thickness(1);
            card.SourceTextBox.Padding = new Thickness(8, 5, 8, 5);
            card.NormalActionsPanel.Visibility = Visibility.Collapsed;
            card.EditActionsPanel.Visibility = Visibility.Visible;
            card.SourceTextBox.Focus();
            card.SourceTextBox.CaretIndex = card.SourceTextBox.Text.Length;
        }

        private void CancelEditCard_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card)) return;
            ExitCardEditMode(card, restoreText: true);
        }

        private void ExitCardEditMode(MessageCard card, bool restoreText)
        {
            if (card == null) return;
            if (restoreText && card.OriginalTextBeforeEdit != null)
                card.SourceTextBox.Text = card.OriginalTextBeforeEdit;
            card.SourceTextBox.IsReadOnly = true;
            card.SourceTextBox.Background = Brushes.Transparent;
            card.SourceTextBox.BorderBrush = Brushes.Transparent;
            card.SourceTextBox.BorderThickness = new Thickness(0);
            card.SourceTextBox.Padding = new Thickness(0);
            if (card.NormalActionsPanel != null) card.NormalActionsPanel.Visibility = Visibility.Visible;
            if (card.EditActionsPanel != null) card.EditActionsPanel.Visibility = Visibility.Collapsed;
        }

        private void ApplyCorrection_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing ||
                _processingTurn || _tutorReplyInProgress || _isCalibrating ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            string edited = (card.SourceTextBox.Text ?? string.Empty).Trim();
            if (edited.Length == 0) return;

            K12SafetyDecision safety = K12ContentGuard.CheckStudentInput(edited, fromAsr: false);
            if (!safety.IsAllowed)
            {
                ExitCardEditMode(card, restoreText: true);
                SessionStatusText.Text = safety.UserNotice;
                TutorAvatar.SetState(TutorAvatarState.Encouraging);
                return;
            }

            bool textChanged = !string.Equals(
                (card.OriginalTextBeforeEdit ?? string.Empty).Trim(), edited, StringComparison.OrdinalIgnoreCase);
            ExitCardEditMode(card, restoreText: false);
            RemoveHistoryFromTurn(card.TurnId, card);
            card.TurnId = Guid.NewGuid();
            card.TranslationCancellation?.Cancel();
            CancelCardGrammarReview(card);
            card.FeedbackPanel.Children.Clear();
            card.PronunciationPanel?.Children.Clear();
            card.PronunciationSummary = null;
            if (textChanged)
            {
                card.RecordedPracticeAudio = null;
                card.RecordedAudioQuality = null;
            }
            card.GrammarStatusLabel = null;
            card.TranslationText.Text = string.Empty;
            card.StatusText.Text = "已修订，重新处理…";
            StartOperation(() => ProcessIncomingAsync(card, card.Language, _sessionId));
        }

        private void ReadTranslation_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing ||
                _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            string text = card.TranslationText?.Text?.Trim();
            if (string.IsNullOrEmpty(text)) return;

            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            Guid session = _sessionId;
            CancellationToken token = _sessionCancellation.Token;
            StartOperation(() => SpeakReplyAsync(text, session, token));
        }

        private void ReplayTutor_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing ||
                _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            string text = card.SourceTextBox.Text.Trim();
            if (text.Length == 0) return;

            if (_services.AudioPlayback.IsPlaying)
            {
                StopTutorPlayback();
                return;
            }
            if (_tutorReplyInProgress) return;
            Guid session = _sessionId;
            CancellationToken token = _sessionCancellation.Token;
            StartOperation(() => SpeakReplyAsync(text, session, token));
        }

        private void ToggleCardTranslation_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing || card.IsGenerating)
                return;

            if (card.TranslationPanel.Visibility == Visibility.Visible)
            {
                card.TranslationExpanded = false;
                card.TranslationCancellation?.Cancel();
                card.TranslationPanel.Visibility = Visibility.Collapsed;
                return;
            }

            card.TranslationExpanded = true;
            if (!string.IsNullOrWhiteSpace(card.TranslationText.Text))
            {
                card.TranslationPanel.Visibility = Visibility.Visible;
                return;
            }

            Guid session = _sessionId;
            CancellationToken token = _sessionCancellation.Token;
            StartOperation(() => TranslateCardSafelyAsync(card, session, token, card.Language));
        }

        private void CopyCardText_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card)) return;
            string text = card.SourceTextBox.Text.Trim();
            if (text.Length == 0) return;
            try
            {
                Clipboard.SetText(text);
                SessionStatusText.Text = "已复制到剪贴板。";
            }
            catch
            {
            }
        }

        private void SlowReplayTutor_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing ||
                _processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            string text = card.SourceTextBox.Text.Trim();
            if (text.Length == 0) return;

            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            StartOperation(() => SpeakReplyAsync(text, _sessionId, _sessionCancellation.Token, speedOverride: 0.78f));
        }

        private WordFlashcardData _spotlightWordData;

        private sealed class ClickableWordContext
        {
            public string Word { get; set; }
            public string SourceText { get; set; }
            public int StartIndex { get; set; }
        }

        private void ClickableWord_Click(object sender, RoutedEventArgs e)
        {
            string word = null;
            string sourceText = null;
            int wordStartIndex = -1;
            object tag = sender is Button btn ? btn.Tag : (sender as Hyperlink)?.Tag;
            if (tag is ClickableWordContext context)
            {
                word = context.Word;
                sourceText = context.SourceText;
                wordStartIndex = context.StartIndex;
            }
            else if (tag is string tagWord) word = tagWord;
            if (string.IsNullOrWhiteSpace(word) || _closing)
                return;

            ShowWordSpotlight(word.Trim(), sourceText, wordStartIndex);

            if (_processingTurn || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            SessionStatusText.Text = $"🔊 单词点读：{word}";
            StartOperation(() => SpeakReplyAsync(word, _sessionId, _sessionCancellation.Token, speedOverride: 0.85f));
        }

        internal void ShowWordSpotlight(string rawWord, string exampleSentence = null, int wordStartIndex = -1)
        {
            string cleaned = (rawWord ?? string.Empty).Trim().Trim('.', '!', '?', ',', ';', ':', '"', '\'', '(', ')');
            if (string.IsNullOrWhiteSpace(cleaned)) return;

            TutorDictionaryEntry entry = null;
            try
            {
                entry = _services.DictionaryProvider is IContextualTutorDictionaryProvider contextual
                    ? contextual.LookupWord(cleaned, exampleSentence, wordStartIndex)
                    : _services.DictionaryProvider?.LookupWord(cleaned);
            }
            catch
            {
            }

            _spotlightWordData = new WordFlashcardData
            {
                Word = !string.IsNullOrWhiteSpace(entry?.Word) ? entry.Word : cleaned,
                Phonetic = entry?.Phonetic ?? string.Empty,
                Translation = entry?.Translation ?? string.Empty,
                Definition = entry?.Definition ?? string.Empty,
                ExampleSentence = (exampleSentence ?? string.Empty).Trim(),
                ShowingBack = false
            };

            if (WordSpotlightBanner == null) return;
            SpotlightWordText.Text = _spotlightWordData.Word;
            SpotlightPhoneticText.Text = string.IsNullOrWhiteSpace(_spotlightWordData.Phonetic)
                ? string.Empty
                : $"/{_spotlightWordData.Phonetic.Trim('/')}/";
            SpotlightMeaningText.Text = string.IsNullOrWhiteSpace(_spotlightWordData.Translation)
                ? "点击「🃏 生成闪卡到白板」可将此词贴到白板供全班认读"
                : _spotlightWordData.Translation;
            if (SpotlightPinFlashcardButton != null)
                SpotlightPinFlashcardButton.Visibility = _services.InsertWordFlashcard != null
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            WordSpotlightBanner.Visibility = Visibility.Visible;
        }

        private void SpotlightSpeakWord_Click(object sender, RoutedEventArgs e)
        {
            if (_spotlightWordData == null || _closing || _processingTurn || _isCalibrating || _isRestarting)
                return;
            if (_services.AudioPlayback.IsPlaying || _tutorReplyInProgress)
            {
                StopTutorPlayback();
                return;
            }
            SessionStatusText.Text = $"🔊 慢速点读单词：{_spotlightWordData.Word}";
            StartOperation(() => SpeakReplyAsync(_spotlightWordData.Word, _sessionId, _sessionCancellation.Token, speedOverride: 0.80f));
        }

        private void SpotlightPinFlashcard_Click(object sender, RoutedEventArgs e)
        {
            if (_spotlightWordData == null || _services.InsertWordFlashcard == null) return;
            _services.InsertWordFlashcard(_spotlightWordData.Clone());
            SessionStatusText.Text = $"🃏 已将单词「{_spotlightWordData.Word}」生成可翻面闪卡插入白板！";
        }

        private void CloseWordSpotlight_Click(object sender, RoutedEventArgs e)
        {
            _spotlightWordData = null;
            if (WordSpotlightBanner != null)
                WordSpotlightBanner.Visibility = Visibility.Collapsed;
        }

        private void PopulateClickableEnglishWords(MessageCard card, string text)
        {
            if (card == null || card.InteractiveEnglishBlock == null || card.Role != ClassroomRole.Tutor)
                return;
            card.InteractiveEnglishBlock.Inlines.Clear();
            int startIndex = 0;
            foreach (var part in TutorK12Helpers.SplitForClickableWords(text))
            {
                int wordStartIndex = startIndex;
                startIndex += part.Text.Length;
                if (!part.IsWord)
                {
                    card.InteractiveEnglishBlock.Inlines.Add(new Run(part.Text));
                    continue;
                }
                var link = new Hyperlink(new Run(part.Text))
                {
                    Foreground = PrimaryTextBrush,
                    TextDecorations = null,
                    Tag = new ClickableWordContext { Word = part.Text, SourceText = text, StartIndex = wordStartIndex },
                    Cursor = Cursors.Hand,
                    ToolTip = $"点击朗读单词 \"{part.Text}\""
                };
                link.MouseEnter += (s, args) =>
                {
                    if (s is Hyperlink h)
                    {
                        h.Foreground = TranslationTextBrush;
                        h.TextDecorations = TextDecorations.Underline;
                    }
                };
                link.MouseLeave += (s, args) =>
                {
                    if (s is Hyperlink h)
                    {
                        h.Foreground = PrimaryTextBrush;
                        h.TextDecorations = null;
                    }
                };
                link.Click += ClickableWord_Click;
                card.InteractiveEnglishBlock.Inlines.Add(link);
            }
            card.SourceTextBox.Visibility = Visibility.Collapsed;
            card.InteractiveEnglishBlock.Visibility = Visibility.Visible;
        }

        private void FollowAlong_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing) return;
            if (_processingTurn || _tutorReplyInProgress || _isCalibrating ||
                (_audioCapture != null && _audioCapture.IsRecording))
            {
                SessionStatusText.Text = "请等当前对话或语音播报结束后再开始跟读。";
                return;
            }
            string reference = card.SourceTextBox.Text.Trim();
            if (reference.Length == 0) return;

            EnterPracticeMode(reference);
        }

        // ==================== Microphone Calibration ====================

        private void CalibrateButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _isCalibrating || _processingTurn || _tutorReplyInProgress ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;
            StartOperation(CalibrateMicrophoneAsync);
        }

        private async Task CalibrateMicrophoneAsync()
        {
            if (!(MicrophoneSelector.SelectedItem is AudioInputDevice device))
            {
                SessionStatusText.Text = "请先选择麦克风。";
                return;
            }
            if (PlacementSelector.SelectedValue == null) return;

            var answer = MessageBox.Show(this,
                "请将麦克风放在准备使用的位置，保持教室环境原样。点击“确定”后会录制 2 秒环境底噪。",
                "校准环境噪声", MessageBoxButton.OKCancel, MessageBoxImage.Information);
            if (answer != MessageBoxResult.OK) return;

            _isCalibrating = true;
            CalibrateButton.IsEnabled = false;
            RecordButton.IsEnabled = false;
            SetCaptureControlsEnabled(false);
            try
            {
                EnsureCaptureDevice(device);
                SessionStatusText.Text = "正在记录 2 秒环境底噪…";
                AudioQualityStatusText.Text = "正在记录 2 秒环境底噪…";
                TutorAvatar.SetState(TutorAvatarState.Listening);
                AudioClip ambience = await CaptureCalibrationSampleAsync(TimeSpan.FromSeconds(2));
                TutorAvatar.SetState(TutorAvatarState.Idle);
                if (_closing || ambience == null) return;

                answer = MessageBox.Show(this,
                    "现在请用课堂中正常的音量清楚读出：\n\nThe quick brown fox jumps over the lazy dog.\n\n点击“确定”后开始录制 5 秒。",
                    "校准说话音量", MessageBoxButton.OKCancel, MessageBoxImage.Information);
                if (answer != MessageBoxResult.OK)
                {
                    UpdateAudioQualityStatus();
                    SessionStatusText.Text = "已取消收音校准。";
                    return;
                }

                SessionStatusText.Text = "请用正常音量读出校准句（5 秒）…";
                AudioQualityStatusText.Text = "正在录制 5 秒说话样本…";
                TutorAvatar.SetState(TutorAvatarState.Listening);
                AudioClip spokenPhrase = await CaptureCalibrationSampleAsync(TimeSpan.FromSeconds(5));
                if (_closing || spokenPhrase == null) return;

                var profile = AudioQualityCalibration.CreateProfile(CreateDeviceId(device), device.Name,
                    (string)PlacementSelector.SelectedValue, ambience, spokenPhrase);
                _services.AudioProfiles.SaveProfile(profile);
                UpdateAudioQualityStatus();
                SessionStatusText.Text = "收音校准已保存！";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                if (!_closing)
                {
                    SessionStatusText.Text = "收音校准未完成，请检查设备和音量后重试。";
                    AudioQualityStatusText.Text = exception.Message;
                    ClassroomAiLog.Error("Classroom microphone calibration failed.", exception);
                }
            }
            finally
            {
                _isCalibrating = false;
                if (!_closing)
                {
                    RestoreRecordControls();
                    TutorAvatar.SetState(TutorAvatarState.Idle);
                }
            }
        }

        private async Task<AudioClip> CaptureCalibrationSampleAsync(TimeSpan duration)
        {
            _audioCapture.StartRecording();
            try
            {
                await Task.Delay(duration, _sessionCancellation.Token);
                return await _audioCapture.StopRecordingAsync(CancellationToken.None);
            }
            catch
            {
                _audioCapture?.CancelRecording();
                await StopCaptureAndDiscardAsync();
                throw;
            }
        }

        private AudioQualityProfile FindCurrentProfile()
        {
            if (!(MicrophoneSelector.SelectedItem is AudioInputDevice device) || PlacementSelector.SelectedValue == null)
                return null;
            string deviceId = CreateDeviceId(device);
            return _services.AudioProfiles.LoadProfiles().FirstOrDefault(profile =>
                string.Equals(profile.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.Placement, (string)PlacementSelector.SelectedValue, StringComparison.OrdinalIgnoreCase));
        }

        private void UpdateAudioQualityStatus()
        {
            if (_closing) return;
            try
            {
                AudioQualityProfile profile = FindCurrentProfile();
                AudioQualityStatusText.Text = profile == null
                    ? "当前设备未校准（可直接进行对话；若需跟读对齐建议校准）。"
                    : $"已校准 · {profile.DeviceName} · {profile.Placement}（{profile.CalibratedAt.LocalDateTime:g}）";
            }
            catch (Exception exception)
            {
                AudioQualityStatusText.Text = "收音配置无法读取。";
                ClassroomAiLog.Error("Unable to load a microphone quality profile.", exception);
            }
        }

        private void UpdateQualityAfterRecording(AudioQualityReport quality)
        {
            string lowLevelHint = quality.OverallRms > 0 && quality.OverallRms < 0.008
                ? "（输入音量偏低，已自动增益；建议调高系统麦克风音量）"
                : string.Empty;
            if (quality.Status == AudioQualityStatus.Usable)
            {
                AudioQualityStatusText.Text = $"收音正常 · 电平 {quality.OverallRms:P1} · 削波 {quality.ClippedSampleRatio:P2}{lowLevelHint}";
                return;
            }
            if (quality.Status == AudioQualityStatus.Uncalibrated)
            {
                AudioQualityStatusText.Text = "本次录音用于当前对话。" + lowLevelHint;
                return;
            }
            AudioQualityStatusText.Text = "录音质量提示：" + DescribeQualityIssues(quality.Issues) + lowLevelHint;
        }

        private static string DescribeQualityIssues(IReadOnlyList<AudioQualityIssue> issues)
        {
            return string.Join("、", issues.Select(issue => issue switch
            {
                AudioQualityIssue.EmptyRecording => "录音为空",
                AudioQualityIssue.TooShort => "录音过短",
                AudioQualityIssue.NoSpeechDetected => "未检测到足够语音",
                AudioQualityIssue.LowInputLevel => "输入音量过低",
                AudioQualityIssue.Clipping => "录音削波",
                AudioQualityIssue.ExcessNoise => "背景噪声偏高",
                AudioQualityIssue.OverlappingSpeakers => "检测到多人重叠",
                AudioQualityIssue.UnsupportedAudioFormat => "音频格式不支持",
                AudioQualityIssue.ProfileNotCalibrated => "未校准",
                _ => "音频质量不可用"
            }));
        }

        private async Task StopCaptureAndDiscardAsync()
        {
            if (_audioCapture == null) return;
            try
            {
                if (_audioCapture.IsRecording) _audioCapture.CancelRecording();
                await _audioCapture.StopRecordingAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (InvalidOperationException) { }
            catch (Exception exception)
            {
                ClassroomAiLog.Error("Unable to finish discarded microphone audio.", exception);
            }
        }

        // ==================== Session Restart & Shutdown ====================

        private void NewSession_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _isRestarting) return;
            _isRestarting = true;
            Task selfTask = null;
            selfTask = RunGuardedAsync(() => RestartSessionAsync(() => selfTask));
            TrackBackgroundTask(selfTask);
        }

        private async Task RestartSessionAsync(Func<Task> getSelfTask)
        {
            try
            {
                CancellationTokenSource previousCancellation = _sessionCancellation;
                RestartButton.IsEnabled = false;
                SessionStatusText.Text = "正在开启新对话…";
                SetCaptureControlsEnabled(false);
                RecordButton.IsEnabled = false;
                CalibrateButton.IsEnabled = false;
                ReleaseHoldPointerCapture();

                previousCancellation.Cancel();
                CancelContinuousAutoListen();
                _turnCancellation?.Cancel();
                _previewTimer.Stop();
                _recordingLimitTimer.Stop();
                _recordingClockTimer.Stop();
                _playbackTimer.Stop();
                _previewCancellation?.Cancel();
                _translationToggleCancellation?.Cancel();
                _replyHintCancellation?.Cancel();
                _services.AudioPlayback.Stop();

                if (_audioCapture != null)
                {
                    _audioCapture.CancelRecording();
                    await StopCaptureAndDiscardAsync();
                }

                Task currentTask = getSelfTask?.Invoke();
                Task[] pending = _backgroundTasks.Where(task => !task.IsCompleted &&
                    !ReferenceEquals(task, currentTask)).ToArray();
                if (pending.Length > 0)
                {
                    try { await Task.WhenAll(pending); }
                    catch (OperationCanceledException) { }
                    catch (Exception exception) { ClassroomAiLog.Error("A classroom AI operation stopped during session reset.", exception); }
                }
                if (_closing) return;

                _sessionCancellation = new CancellationTokenSource();
                previousCancellation.Dispose();
                _previewCancellation?.Dispose();
                _previewCancellation = null;
                _translationToggleCancellation?.Dispose();
                _translationToggleCancellation = null;
                _replyHintCancellation = null;
                _sessionId = Guid.NewGuid();
                _previewTask = Task.CompletedTask;
                _history.Clear();
                _cards.Clear();
                ConversationPanel.Children.Clear();
                _practiceReference = null;
                PracticeReferenceText.Text = string.Empty;
                PracticeBanner.Visibility = Visibility.Collapsed;
                PracticeWordTilesPanel.Children.Clear();
                ExitPkMode();
                HintChipsBar.Visibility = Visibility.Collapsed;
                ShowHintsPillButton.Visibility = Visibility.Collapsed;
                _latestHints = Array.Empty<string>();
                LiveVoiceStrip.Visibility = Visibility.Collapsed;
                CancelTurnButton.Visibility = Visibility.Collapsed;
                DismissPendingVoiceReview(null);
                ResetWaveformBars();
                SetWelcomeState();
                if (_stageSubtitleMode)
                    RefreshStageSubtitleFromLatestCard();
                RestoreRecordControls();
                RestartButton.IsEnabled = true;
                TutorAvatar.SetState(TutorAvatarState.Idle);
                SessionStatusText.Text = "新对话已就绪，点击麦克风开始交流吧！";
                UpdateAudioQualityStatus();
            }
            finally
            {
                _isRestarting = false;
                if (!_closing) RestartButton.IsEnabled = true;
            }
        }

        private void StartOperation(Func<Task> operation)
        {
            if (_closing || _sessionCancellation.IsCancellationRequested) return;
            Task task = RunGuardedAsync(operation);
            TrackBackgroundTask(task);
        }

        private async Task RunGuardedAsync(Func<Task> operation)
        {
            try
            {
                await operation();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                if (_closing) return;
                SessionStatusText.Text = "操作出现异常，可重试。";
                AudioQualityStatusText.Text = exception.Message;
                ClassroomAiLog.Error("A classroom AI operation failed.", exception);
            }
        }

        private void TrackBackgroundTask(Task task)
        {
            _backgroundTasks.RemoveAll(existing => existing.IsCompleted);
            _backgroundTasks.Add(task);
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (SettingsOverlay.Visibility == Visibility.Visible)
                {
                    SettingsOverlay.Visibility = Visibility.Collapsed;
                    e.Handled = true;
                    return;
                }
                if (_audioCapture != null && _audioCapture.IsRecording)
                {
                    ReleaseHoldPointerCapture();
                    StartOperation(() => CancelRecordingWithMessageAsync("已按 Esc 取消本次录音，点击麦克风重新开始。"));
                    e.Handled = true;
                    return;
                }
                if (RecognitionReviewStrip.Visibility == Visibility.Visible)
                {
                    DismissPendingVoiceReview("已取消刚才的识别结果，点击麦克风重新说吧。");
                    e.Handled = true;
                    return;
                }
                if (_processingTurn)
                {
                    CancelTurnButton_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    return;
                }
                if (ScenarioSelector.IsDropDownOpen)
                {
                    ScenarioSelector.IsDropDownOpen = false;
                    e.Handled = true;
                    return;
                }
                Close();
                e.Handled = true;
            }
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_closing || LeftStageColumn == null || TutorAvatar == null) return;
            double width = ActualWidth;
            double height = ActualHeight;

            // Left card inner width = column width - 2(BorderThickness) - 28(Padding 14x2).
            // TutorAvatarControl's design canvas is 244x260 with the circular medallion only
            // 178 wide, so a shrunken control (e.g. 148x160) renders a ~108 DIP medallion that
            // looks tiny against the 20px bold name and full-width cards. In the compact
            // breakpoints let the control fill the card's inner width (height keeps the
            // 244:260 design aspect) so the medallion stays proportionate.
            if (width < 860)
            {
                LeftStageColumn.Width = new GridLength(210);
                if (StageGapColumn != null) StageGapColumn.Width = new GridLength(10);
                if (MainStageGrid != null) MainStageGrid.Margin = new Thickness(10, 8, 10, 10);
                if (HeaderBrandTitle != null) HeaderBrandTitle.Visibility = Visibility.Collapsed;
                // inner width 180 -> medallion ~131 DIP (was 108 at 148x160)
                TutorAvatar.Width = 180;
                TutorAvatar.Height = 192;
            }
            else if (width < 1040)
            {
                LeftStageColumn.Width = new GridLength(246);
                if (StageGapColumn != null) StageGapColumn.Width = new GridLength(12);
                if (MainStageGrid != null) MainStageGrid.Margin = new Thickness(12, 10, 12, 12);
                if (HeaderBrandTitle != null) HeaderBrandTitle.Visibility = Visibility.Visible;
                // inner width 216 -> medallion ~158 DIP tall / ~143 DIP short (was 133 / 114)
                TutorAvatar.Width = height < 680 ? 196 : 216;
                TutorAvatar.Height = height < 680 ? 209 : 230;
            }
            else
            {
                LeftStageColumn.Width = new GridLength(286);
                if (StageGapColumn != null) StageGapColumn.Width = new GridLength(14);
                if (MainStageGrid != null) MainStageGrid.Margin = new Thickness(16, 12, 16, 14);
                if (HeaderBrandTitle != null) HeaderBrandTitle.Visibility = Visibility.Visible;
                // inner width 256 -> medallion ~159 DIP tall / ~146 DIP short (was 159 / 120)
                TutorAvatar.Width = height < 680 ? 200 : 218;
                TutorAvatar.Height = height < 680 ? 213 : 234;
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void MinimizeWindowButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void MaximizeRestoreButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }

        private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                MaximizeRestoreButton_Click(sender, e);
                return;
            }
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            bool isMax = WindowState == WindowState.Maximized;
            if (RootWindowBorder != null)
            {
                RootWindowBorder.Padding = isMax ? new Thickness(7) : new Thickness(0);
                RootWindowBorder.BorderThickness = isMax ? new Thickness(0) : new Thickness(1);
            }
            if (MaximizeIconPath != null)
            {
                MaximizeIconPath.Data = Geometry.Parse(isMax
                    ? "M 2.5,0.5 L 9.5,0.5 L 9.5,7.5 M 0.5,2.5 L 7.5,2.5 L 7.5,9.5 L 0.5,9.5 Z"
                    : "M 0.5,0.5 L 9.5,0.5 L 9.5,9.5 L 0.5,9.5 Z");
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            CancelContinuousAutoListen();
            _closing = true;
            _windowCancellation.Cancel();
            _activeSpeechCancellation?.Cancel();
            _turnCancellation?.Cancel();
            _sessionCancellation.Cancel();
            _previewCancellation?.Cancel();
            _translationToggleCancellation?.Cancel();
            _replyHintCancellation?.Cancel();
            _services.AudioPlayback.Stop();
            base.OnClosing(e);
        }

        private Task _cleanupTask;
        public Task ShutdownCleanupTask => _cleanupTask ?? Task.CompletedTask;

        private void Window_Closed(object sender, EventArgs e)
        {
            _cleanupTask ??= CleanupAsync();
        }

        private async Task CleanupAsync()
        {
            try
            {
                _previewTimer.Stop();
                _previewTimer.Tick -= PreviewTimer_Tick;
                _playbackTimer.Stop();
                _playbackTimer.Tick -= PlaybackTimer_Tick;
                _recordingLimitTimer.Stop();
                _recordingLimitTimer.Tick -= RecordingLimitTimer_Tick;
                _recordingClockTimer.Stop();
                _recordingClockTimer.Tick -= RecordingClockTimer_Tick;

                _windowCancellation.Cancel();
                _activeSpeechCancellation?.Cancel();
                _turnCancellation?.Cancel();
                _sessionCancellation.Cancel();
                _previewCancellation?.Cancel();
                _translationToggleCancellation?.Cancel();
                _replyHintCancellation?.Cancel();
                foreach (MessageCard card in _cards)
                {
                    card.TranslationCancellation?.Cancel();
                    CancelCardGrammarReview(card);
                }
                CancelCardGrammarReview(_activeTurnStudentCard);
                _services.AudioPlayback.Stop();
                _audioCapture?.CancelRecording();

                Task[] pending = _backgroundTasks.Where(task => !task.IsCompleted).ToArray();
                if (pending.Length > 0)
                {
                    try { await Task.WhenAll(pending).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                    catch (Exception exception) { ClassroomAiLog.Error("A classroom AI task failed during shutdown.", exception); }
                }

                if (_audioCapture != null)
                {
                    await StopCaptureAndDiscardAsync().ConfigureAwait(false);
                    _audioCapture.LevelChanged -= AudioCapture_LevelChanged;
                    _audioCapture.Dispose();
                    _audioCapture = null;
                }

                try { await _services.DisposeAsync().ConfigureAwait(false); }
                catch (Exception exception) { ClassroomAiLog.Error("Unable to release the classroom AI session.", exception); }
            }
            catch (Exception exception)
            {
                ClassroomAiLog.Error("Classroom tutor window cleanup encountered an error.", exception);
            }
            finally
            {
                _previewCancellation?.Dispose();
                _translationToggleCancellation?.Dispose();
                _replyHintCancellation = null;
                _sessionCancellation.Dispose();
                _windowCancellation.Dispose();
            }
        }

        // ==================== Welcome State & Bubble Construction ====================

        private void SetWelcomeState()
        {
            ConversationPanel.Children.Clear();
            ScenarioOption scenario = ScenarioSelector.SelectedItem as ScenarioOption ?? _scenarios[0];

            var welcomeCard = new Border
            {
                Background = TutorBubbleBg,
                BorderBrush = TutorBubbleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4, 18, 18, 18),
                Padding = new Thickness(18, 16, 18, 14),
                Margin = new Thickness(0, 6, 48, 14),
                HorizontalAlignment = HorizontalAlignment.Left,
                Tag = "WelcomePlaceholder"
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = $"{_activeTutorName} · AI 英语外教",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = TranslationTextBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"Hi! I'm {_activeTutorName}, your AI English tutor. Ready to practice speaking together?",
                FontSize = 16.5,
                FontWeight = FontWeights.Medium,
                Foreground = PrimaryTextBrush,
                TextWrapping = TextWrapping.Wrap
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"嗨！我是你的 AI 英语外教 {_activeTutorName}。点击下方麦克风直接开口，或者点击下面的推荐开场白开始：",
                FontSize = 13.5,
                Foreground = SecondaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 12)
            });

            var chipsWrap = new WrapPanel();
            foreach (string starter in scenario.Starters)
            {
                var chip = new Button
                {
                    Content = "💬 " + starter,
                    Style = (Style)FindResource("StarterChipButton"),
                    Tag = starter
                };
                chip.Click += (s, args) =>
                {
                    if (s is Button b && b.Tag is string prompt)
                    {
                        _selectedRole = ClassroomRole.Student;
                        StudentRoleRadio.IsChecked = true;
                        SendTextMessage(prompt, ClassroomRole.Student);
                    }
                };
                chipsWrap.Children.Add(chip);
            }
            stack.Children.Add(chipsWrap);
            welcomeCard.Child = stack;
            ConversationPanel.Children.Add(welcomeCard);
        }

        private MessageCard AddMessageCard(ClassroomRole role, string text, bool editable, string rawTranscript,
            SpeechLanguage language = SpeechLanguage.Auto)
        {
            return AddMessageCardWithStudent(role, text, editable, rawTranscript, language, null);
        }

        private MessageCard AddMessageCardWithStudent(ClassroomRole role, string text, bool editable, string rawTranscript,
            SpeechLanguage language, string studentName)
        {
            if (ConversationPanel.Children.Count == 1 &&
                ConversationPanel.Children[0] is FrameworkElement first &&
                string.Equals(first.Tag as string, "WelcomePlaceholder", StringComparison.Ordinal))
            {
                ConversationPanel.Children.RemoveAt(0);
            }

            bool isTutor = role == ClassroomRole.Tutor;
            var card = new MessageCard(role, Guid.NewGuid(), language);
            if (role == ClassroomRole.Student)
                card.StudentName = studentName ?? GetActiveStudentDisplayName();

            var bubble = new Border
            {
                Background = isTutor ? TutorBubbleBg : role == ClassroomRole.Student ? StudentBubbleBg : TeacherBubbleBg,
                BorderBrush = isTutor ? TutorBubbleBorder : role == ClassroomRole.Student ? StudentBubbleBorder : TeacherBubbleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = isTutor ? new CornerRadius(4, 16, 16, 16) : new CornerRadius(16, 4, 16, 16),
                Padding = new Thickness(15, 11, 15, 11),
                Margin = isTutor ? new Thickness(0, 0, 64, 10) : new Thickness(64, 0, 0, 10),
                HorizontalAlignment = isTutor ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                MinWidth = 240
            };

            var content = new StackPanel();

            // Bubble Header
            var header = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string headerLabel = role == ClassroomRole.Student && !string.IsNullOrWhiteSpace(card.StudentName)
                ? $"👤 {card.StudentName}"
                : RoleLabel(role);
            var roleText = new TextBlock
            {
                Text = headerLabel,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = RoleBrush(role)
            };
            Grid.SetColumn(roleText, 0);
            header.Children.Add(roleText);

            card.StatusText = new TextBlock
            {
                Text = string.Empty,
                FontSize = 11.5,
                Foreground = SecondaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(12, 0, 0, 0)
            };
            Grid.SetColumn(card.StatusText, 1);
            header.Children.Add(card.StatusText);
            content.Children.Add(header);

            if (!string.IsNullOrWhiteSpace(rawTranscript))
            {
                card.RawTranscriptText = new TextBlock
                {
                    Text = "原识别稿：" + rawTranscript,
                    Visibility = Visibility.Collapsed,
                    FontSize = 11.5,
                    Foreground = SecondaryTextBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                content.Children.Add(card.RawTranscriptText);
            }

            // Message Text (always clean read-only look until user clicks "订正")
            double mainFontSize = isTutor ? (_largeTextMode ? 21.0 : 17.0) : (_largeTextMode ? 19.5 : 15.5);
            card.SourceTextBox = new TextBox
            {
                Text = text ?? string.Empty,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                FontSize = mainFontSize,
                Foreground = PrimaryTextBrush,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 160
            };
            content.Children.Add(card.SourceTextBox);

            if (isTutor)
            {
                card.InteractiveEnglishBlock = new TextBlock
                {
                    FontSize = mainFontSize,
                    Foreground = PrimaryTextBrush,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = mainFontSize * 1.48,
                    Visibility = Visibility.Collapsed
                };
                content.Children.Add(card.InteractiveEnglishBlock);
                if (!string.IsNullOrWhiteSpace(text))
                    PopulateClickableEnglishWords(card, text);
            }

            if (card.RawTranscriptText != null)
            {
                card.SourceTextBox.TextChanged += (sender, args) => card.RawTranscriptText.Visibility =
                    card.SourceTextBox.Text == rawTranscript ? Visibility.Collapsed : Visibility.Visible;
            }

            // Bilingual Translation Section
            card.TranslationPanel = new StackPanel
            {
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            card.TranslationPanel.Children.Add(new Border
            {
                Height = 1,
                Background = DividerBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });
            card.TranslationText = new TextBlock
            {
                Text = string.Empty,
                FontSize = _largeTextMode ? 17.5 : 14.5,
                Foreground = TranslationTextBrush,
                TextWrapping = TextWrapping.Wrap
            };
            var chipStyle = (Style)FindResource("BubbleActionButton");
            card.TranslationStatusText = new TextBlock
            {
                Text = string.Empty,
                FontSize = 11,
                Foreground = SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            card.ReadTranslationButton = new Button
            {
                Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Speaker, "读中文", withBadge: false, iconSize: 13.5),
                Style = chipStyle,
                Tag = card,
                Height = 25,
                FontSize = 11.5,
                Padding = new Thickness(8, 0, 9, 0),
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            card.ReadTranslationButton.Click += ReadTranslation_Click;

            var translationFooter = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            translationFooter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            translationFooter.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(card.TranslationStatusText, 0);
            Grid.SetColumn(card.ReadTranslationButton, 1);
            translationFooter.Children.Add(card.TranslationStatusText);
            translationFooter.Children.Add(card.ReadTranslationButton);

            card.TranslationPanel.Children.Add(card.TranslationText);
            card.TranslationPanel.Children.Add(translationFooter);
            content.Children.Add(card.TranslationPanel);

            // Dedicated Pronunciation Score Panel (placed above grammar error alert so grammar corrections
            // stay pinned at the bottom of the student bubble right above the tutor reply and never scroll out of view)
            card.PronunciationPanel = new StackPanel();
            content.Children.Add(card.PronunciationPanel);

            // Grammar / Practice Feedback Area (high-visibility error alert stays immediately visible)
            card.FeedbackPanel = new StackPanel();
            content.Children.Add(card.FeedbackPanel);

            // Compact Action Chip Bar
            card.NormalActionsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = isTutor ? HorizontalAlignment.Left : HorizontalAlignment.Right
            };

            if (isTutor)
            {
                var replayBtn = new Button
                {
                    Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Speaker, "朗读", withBadge: false, iconSize: 14),
                    Style = chipStyle,
                    Tag = card,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                replayBtn.Click += ReplayTutor_Click;
                card.NormalActionsPanel.Children.Add(replayBtn);

                var slowReplayBtn = new Button
                {
                    Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.SlowSpeed, "慢速", withBadge: false, iconSize: 14),
                    Style = chipStyle,
                    Tag = card,
                    Margin = new Thickness(0, 0, 6, 0),
                    ToolTip = "0.78x 清晰慢速朗读，方便听清每个音节"
                };
                slowReplayBtn.Click += SlowReplayTutor_Click;
                card.NormalActionsPanel.Children.Add(slowReplayBtn);

                var transBtn = new Button
                {
                    Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Translate, "译文", withBadge: false, iconSize: 14),
                    Style = chipStyle,
                    Tag = card,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                transBtn.Click += ToggleCardTranslation_Click;
                card.NormalActionsPanel.Children.Add(transBtn);

                if (HasEnglishAsr && MicrophoneSelector.Items.Count > 0)
                {
                    var practiceBtn = new Button
                    {
                        Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Microphone, "跟读", withBadge: false, iconSize: 14),
                        Style = chipStyle,
                        Tag = card,
                        Margin = new Thickness(0, 0, 6, 0)
                    };
                    practiceBtn.Click += FollowAlong_Click;
                    card.NormalActionsPanel.Children.Add(practiceBtn);
                }

                var copyBtn = new Button
                {
                    Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Copy, "复制", withBadge: false, iconSize: 14),
                    Style = chipStyle,
                    Tag = card
                };
                copyBtn.Click += CopyCardText_Click;
                card.NormalActionsPanel.Children.Add(copyBtn);
            }
            else
            {
                if (editable)
                {
                    var editBtn = new Button
                    {
                        Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Edit, "订正", withBadge: false, iconSize: 13.5),
                        Style = chipStyle,
                        Tag = card,
                        Margin = new Thickness(0, 0, 6, 0),
                        ToolTip = "手动修改识别文字并重新发送"
                    };
                    editBtn.Click += EditCard_Click;
                    card.NormalActionsPanel.Children.Add(editBtn);

                    var redoBtn = new Button
                    {
                        Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.UndoRedo, "撤回重说", withBadge: false, iconSize: 13.5),
                        Style = chipStyle,
                        Tag = card,
                        Margin = new Thickness(0, 0, 6, 0),
                        Foreground = MicErrorRed,
                        BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(253, 164, 175))),
                        ToolTip = "删除本次识别错误的发言及对应回复，重新录音"
                    };
                    redoBtn.Click += RedoStudentTurn_Click;
                    card.NormalActionsPanel.Children.Add(redoBtn);
                }
                var transBtn = new Button
                {
                    Content = TutorActionIcons.BuildButtonContent(TutorActionIconKind.Translate, "译文", withBadge: false, iconSize: 13.5),
                    Style = chipStyle,
                    Tag = card
                };
                transBtn.Click += ToggleCardTranslation_Click;
                card.NormalActionsPanel.Children.Add(transBtn);
            }
            content.Children.Add(card.NormalActionsPanel);

            // Inline Edit Confirmation Bar (hidden until "订正" clicked)
            if (editable)
            {
                card.EditActionsPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 8, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Visibility = Visibility.Collapsed
                };
                var applyBtn = new Button
                {
                    Content = "重新发送",
                    Style = (Style)FindResource("PrimaryPillButton"),
                    Height = 30,
                    Padding = new Thickness(12, 0, 12, 0),
                    FontSize = 12,
                    Tag = card,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                applyBtn.Click += ApplyCorrection_Click;
                var cancelBtn = new Button
                {
                    Content = "取消",
                    Style = chipStyle,
                    Height = 30,
                    Tag = card
                };
                cancelBtn.Click += CancelEditCard_Click;
                card.EditActionsPanel.Children.Add(applyBtn);
                card.EditActionsPanel.Children.Add(cancelBtn);
                content.Children.Add(card.EditActionsPanel);
            }

            bubble.Child = content;
            card.Container = bubble;
            ConversationPanel.Children.Add(bubble);
            _cards.Add(card);
            ConversationScrollViewer.ScrollToEnd();
            return card;
        }

        private async Task TranslateCardSafelyAsync(MessageCard card, Guid sessionId,
            CancellationToken token, SpeechLanguage? language = null)
        {
            try { await TranslateCardAsync(card, sessionId, token, language); }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                if (!IsCurrentSession(sessionId)) return;
                card.TranslationStatusText.Text = "翻译失败：" + exception.Message;
                card.TranslationPanel.Visibility = card.TranslationExpanded
                    ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private IReadOnlyList<ConversationMessage> BuildConversationHistory()
        {
            return _history.Select(entry => new ConversationMessage(entry.Role, entry.Text, entry.Timestamp)).ToArray();
        }

        private string BuildContextString(Guid turnId)
        {
            int end = _history.FindIndex(entry => entry.TurnId == turnId);
            if (end < 0) end = _history.Count;
            return string.Join("\n", _history.Take(end).Skip(Math.Max(0, end - 6))
                .Select(entry => RoleLabel(entry.Role) + ": " + entry.Text));
        }

        private void AddHistoryEntry(Guid turnId, ClassroomRole role, string text)
        {
            _history.Add(new ConversationHistoryEntry(turnId, role, text, DateTimeOffset.UtcNow));
        }

        private void RedoStudentTurn_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.Tag is MessageCard card) || _closing ||
                _processingTurn || _tutorReplyInProgress || _isCalibrating || _isRestarting ||
                (_audioCapture != null && _audioCapture.IsRecording))
                return;

            RemoveTurnCompletely(card.TurnId);
            SessionStatusText.Text = "已撤回该轮发言，点击蓝色麦克风重新说吧！";
        }

        private void RemoveTurnCompletely(Guid turnId)
        {
            if (_activeTurnStudentCard != null && _activeTurnStudentCard.TurnId == turnId)
            {
                _turnCancellation?.Cancel();
                CancelCardGrammarReview(_activeTurnStudentCard);
            }

            // Reply hints are generated after a turn has finished, so the active student card
            // may already be cleared when that turn is removed. Invalidate them on every removal
            // because the conversation history used to generate them is being changed.
            CancellationTokenSource replyHintCancellation = _replyHintCancellation;
            _replyHintCancellation = null;
            replyHintCancellation?.Cancel();
            _latestHints = Array.Empty<string>();
            HintChipsPanel.Children.Clear();
            if (HintChipsBar != null) HintChipsBar.Visibility = Visibility.Collapsed;
            if (ShowHintsPillButton != null) ShowHintsPillButton.Visibility = Visibility.Collapsed;

            RemoveHistoryFromTurn(turnId, retainedCard: null);
            for (int index = _cards.Count - 1; index >= 0; index--)
            {
                MessageCard item = _cards[index];
                if (item.TurnId != turnId) continue;
                item.TranslationCancellation?.Cancel();
                CancelCardGrammarReview(item);
                if (item.Container != null) ConversationPanel.Children.Remove(item.Container);
                _cards.RemoveAt(index);
            }
            if (_cards.Count == 0)
            {
                HintChipsBar.Visibility = Visibility.Collapsed;
                ShowHintsPillButton.Visibility = Visibility.Collapsed;
                _latestHints = Array.Empty<string>();
                SetWelcomeState();
            }
        }

        private void RemoveHistoryFromTurn(Guid turnId, MessageCard retainedCard)
        {
            int firstEntry = _history.FindIndex(entry => entry.TurnId == turnId);
            if (firstEntry < 0) return;
            var removedTurnIds = new HashSet<Guid>();
            for (int index = firstEntry; index < _history.Count; index++)
                removedTurnIds.Add(_history[index].TurnId);
            _history.RemoveRange(firstEntry, _history.Count - firstEntry);

            for (int index = _cards.Count - 1; index >= 0; index--)
            {
                MessageCard card = _cards[index];
                if (ReferenceEquals(card, retainedCard) || !removedTurnIds.Contains(card.TurnId)) continue;
                card.TranslationCancellation?.Cancel();
                CancelCardGrammarReview(card);
                if (card.Container != null) ConversationPanel.Children.Remove(card.Container);
                _cards.RemoveAt(index);
            }
        }

        private SpeechLanguage SelectedLanguage => _selectedLanguage;
        private ClassroomRole SelectedRole => _selectedRole;
        private bool IsCurrentSession(Guid sessionId) => !_closing && !_sessionCancellation.IsCancellationRequested && sessionId == _sessionId;

        private static string CreateDeviceId(AudioInputDevice device) => "winmm:" + device.StableId;

        private string RoleLabel(ClassroomRole role) =>
            role == ClassroomRole.Student ? "🙋 我（学生）" : role == ClassroomRole.Teacher ? "👩‍🏫 教师记录" : $"🎓 {_activeTutorName} · AI 外教";

        private static Brush RoleBrush(ClassroomRole role) =>
            role == ClassroomRole.Tutor
                ? TranslationTextBrush
                : role == ClassroomRole.Student
                    ? Freeze(new SolidColorBrush(Color.FromRgb(15, 118, 110)))
                    : GrammarTextBrush;

        private static Brush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }

        private enum RecordButtonVisualState
        {
            Idle,
            Recording,
            Busy,
            TutorSpeaking,
            EchoGuard
        }

        private sealed class ScenarioOption
        {
            public string Label { get; }
            public string Topic { get; }
            public IReadOnlyList<string> Starters { get; }
            public ScenarioOption(string label, string topic, IReadOnlyList<string> starters)
            {
                Label = label;
                Topic = topic;
                Starters = starters;
            }
            public override string ToString() => Label;
        }

        private sealed class PlacementOption
        {
            public string Label { get; }
            public string Value { get; }
            public PlacementOption(string label, string value) { Label = label; Value = value; }
            public override string ToString() => Label;
        }

        private sealed class ConversationHistoryEntry
        {
            public Guid TurnId { get; }
            public ClassroomRole Role { get; }
            public string Text { get; }
            public DateTimeOffset Timestamp { get; }
            public ConversationHistoryEntry(Guid turnId, ClassroomRole role, string text, DateTimeOffset timestamp)
            {
                TurnId = turnId;
                Role = role;
                Text = text ?? string.Empty;
                Timestamp = timestamp;
            }
        }

        private sealed class PendingVoiceReview
        {
            public ClassroomRole Role { get; }
            public SpeechLanguage Language { get; }
            public Guid TurnId { get; }
            public Guid SessionId { get; }
            public string RawTranscript { get; }
            public AudioClip Audio { get; }
            public AudioQualityReport Quality { get; }
            public string StudentName { get; }

            public PendingVoiceReview(ClassroomRole role, SpeechLanguage language, Guid turnId, Guid sessionId,
                string rawTranscript, AudioClip audio = null, AudioQualityReport quality = null, string studentName = null)
            {
                Role = role;
                Language = language;
                TurnId = turnId;
                SessionId = sessionId;
                RawTranscript = rawTranscript ?? string.Empty;
                StudentName = studentName;
                Audio = audio;
                Quality = quality;
            }
        }

        private sealed class MessageCard
        {
            public ClassroomRole Role { get; }
            public Guid TurnId { get; set; }
            public long Revision { get; set; }
            public bool IsGenerating { get; set; }
            public bool TranslationExpanded { get; set; }
            public string OriginalTextBeforeEdit { get; set; }
            public CancellationTokenSource TranslationCancellation { get; set; }
            public CancellationTokenSource GrammarCancellation { get; set; }
            public SpeechLanguage Language { get; }
            public Border Container { get; set; }
            public TextBox SourceTextBox { get; set; }
            public TextBlock InteractiveEnglishBlock { get; set; }
            public TextBlock RawTranscriptText { get; set; }
            public TextBlock StatusText { get; set; }
            public StackPanel TranslationPanel { get; set; }
            public TextBlock TranslationStatusText { get; set; }
            public TextBlock TranslationText { get; set; }
            public Button ReadTranslationButton { get; set; }
            public StackPanel FeedbackPanel { get; set; }
            public StackPanel PronunciationPanel { get; set; }
            public StackPanel NormalActionsPanel { get; set; }
            public StackPanel EditActionsPanel { get; set; }
            public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
            public GrammarFeedbackResult GrammarResult { get; set; }
            public string GrammarStatusLabel { get; set; }
            public PronunciationScoreSummary PronunciationSummary { get; set; }
            public string PracticeReferenceText { get; set; }
            public AudioClip RecordedPracticeAudio { get; set; }
            public AudioQualityReport RecordedAudioQuality { get; set; }
            public string StudentName { get; set; }

            public MessageCard(ClassroomRole role, Guid turnId, SpeechLanguage language)
            {
                Role = role;
                TurnId = turnId;
                Language = language;
            }
        }
    }
}

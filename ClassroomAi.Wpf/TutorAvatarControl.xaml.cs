using System;
using System.Diagnostics;
using System.IO.Packaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClassroomAi.Wpf
{
    public enum TutorCharacterKind
    {
        FemaleAcademy = 0,
        MaleSporty = 1,
        MaleBritish = 2
    }

    public partial class TutorAvatarControl : UserControl
    {
        // The portrait artwork is a 1:1 square with a circular painting inscribed in it,
        // but each asset leaves a different amount of baked-in decoration around that circle:
        //   female  ~96.3% clean radius (thin white halo ring at the rim)
        //   sporty  ~99.7% clean radius (full-bleed painting)
        //   scholar ~91.3% clean radius (wide cream dashed frame + stars around the circle)
        // The rig also offsets the whole portrait by up to ~2.7px (Thinking / Speaking) and
        // ~5.1px at peak of the Celebrating hop (anim scale 1.034 there), so the per-character
        // base zoom must satisfy:  baseScale * animScale * cleanRadius * 86 >= 86 + shift.
        // Required minimums: female 1.071, sporty 1.034, scholar 1.130; rounded up so ~2px of
        // headroom remains for antialias blending and the ~7px rim jitter in the scholar artwork.
        private const double FemalePortraitBaseScale = 1.085;
        private const double MaleSportyPortraitBaseScale = 1.05;
        private const double MaleScholarPortraitBaseScale = 1.15;

        // Lazily resolved so that constructing the type (or running in hosts without a full
        // WPF Application, e.g. tests / designers) never touches the pack:// scheme at static
        // initialization time; the bitmaps load on first use in SetCharacter.
        private static readonly Lazy<ImageSource> FemalePortrait =
            new Lazy<ImageSource>(() => LoadPortrait("ai_tutor_female.png"));
        private static readonly Lazy<ImageSource> MaleSportyPortrait =
            new Lazy<ImageSource>(() => LoadPortrait("ai_tutor_male_sporty.png"));
        private static readonly Lazy<ImageSource> MaleScholarPortrait =
            new Lazy<ImageSource>(() => LoadPortrait("ai_tutor_male_scholar.png"));

        // Local-repaint patch frames (alpha-masked: opaque only inside the mouth / eye ellipses,
        // transparent everywhere else, so every pixel outside the repainted region is the untouched
        // base portrait and switching frames can never flicker the rest of the artwork).
        // Each character's base portrait already represents one mouth shape:
        //   female   base = clenched-teeth smile (narrow, matches Small) → patches: closed / small(→Open) / wide
        //   sporty   base = clenched-teeth grin  (narrow, matches Small) → patches: closed / small(→Open) / wide
        //   scholar   base = closed gentle smile                          → patches: small / open / wide
        // plus one blink patch per character. The female / sporty 3D artwork's neutral smile opens
        // less than their mouth_small.png patch (which clearly shows the oral cavity), so the base
        // is mapped to Small and the "small" patch carries the mid-open Open state there — that
        // keeps Closed → Small → Open → Wide strictly monotonic in opening.
        private sealed class AvatarFrameSet
        {
            public readonly Lazy<ImageSource> MouthClosed;
            public readonly Lazy<ImageSource> MouthSmall;
            public readonly Lazy<ImageSource> MouthOpen;
            public readonly Lazy<ImageSource> MouthWide;
            public readonly Lazy<ImageSource> Blink;

            public AvatarFrameSet(string assetPrefix)
            {
                MouthClosed = new Lazy<ImageSource>(() => LoadPortrait("Frames/" + assetPrefix + "_mouth_closed.png"));
                MouthSmall = new Lazy<ImageSource>(() => LoadPortrait("Frames/" + assetPrefix + "_mouth_small.png"));
                MouthOpen = new Lazy<ImageSource>(() => LoadPortrait("Frames/" + assetPrefix + "_mouth_open.png"));
                MouthWide = new Lazy<ImageSource>(() => LoadPortrait("Frames/" + assetPrefix + "_mouth_wide.png"));
                Blink = new Lazy<ImageSource>(() => LoadPortrait("Frames/" + assetPrefix + "_blink.png"));
            }
        }

        private static readonly AvatarFrameSet FemaleFrames = new AvatarFrameSet("ai_tutor_female");
        private static readonly AvatarFrameSet MaleSportyFrames = new AvatarFrameSet("ai_tutor_male_sporty");
        private static readonly AvatarFrameSet MaleScholarFrames = new AvatarFrameSet("ai_tutor_male_scholar");

        private enum MouthShape
        {
            Closed = 0,
            Small = 1,
            Open = 2,
            Wide = 3
        }

        // Mouth-shape boundaries over the normalized openness (0..1). Hysteresis margin keeps the
        // frame from chattering when the smoothed level sits right on a boundary.
        private const double SmallThreshold = 0.13;
        private const double OpenThreshold = 0.44;
        private const double WideThreshold = 0.76;
        private const double ShapeHysteresis = 0.035;
        // Crossfade time between mouth patches — very short, just long enough to hide the hard cut.
        private const double MouthCrossfadeSeconds = 0.045;

        // Blink timing (seconds)
        private const double BlinkFadeInSeconds = 0.038;
        private const double BlinkHoldSeconds = 0.082;
        private const double BlinkFadeOutSeconds = 0.070;
        private const double BlinkTotalSeconds = BlinkFadeInSeconds + BlinkHoldSeconds + BlinkFadeOutSeconds;

        private static readonly Brush IdleDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(148, 163, 184)));
        private static readonly Brush IdleBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(147, 197, 253)));
        private static readonly Brush IdleRingStroke = Freeze(new SolidColorBrush(Color.FromArgb(95, 96, 165, 250)));

        private static readonly Brush ListeningDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(244, 63, 94)));
        private static readonly Brush ListeningBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(251, 113, 133)));
        private static readonly Brush ListeningRingStroke = Freeze(new SolidColorBrush(Color.FromArgb(145, 244, 63, 94)));

        private static readonly Brush ThinkingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(124, 58, 237)));
        private static readonly Brush ThinkingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(196, 181, 253)));
        private static readonly Brush ThinkingRingStroke = Freeze(new SolidColorBrush(Color.FromArgb(130, 139, 92, 246)));

        private static readonly Brush SpeakingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(34, 197, 94)));
        private static readonly Brush SpeakingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(74, 222, 128)));
        private static readonly Brush SpeakingRingStroke = Freeze(new SolidColorBrush(Color.FromArgb(150, 34, 197, 94)));

        private static readonly Brush CelebratingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(245, 158, 11)));
        private static readonly Brush CelebratingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(251, 191, 36)));
        private static readonly Brush CelebratingRingStroke = Freeze(new SolidColorBrush(Color.FromArgb(165, 251, 191, 36)));

        private static readonly Brush EncouragingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 38, 38)));
        private static readonly Brush EncouragingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(248, 113, 113)));
        private static readonly Brush EncouragingRingStroke = Freeze(new SolidColorBrush(Color.FromArgb(135, 239, 68, 68)));

        private readonly Stopwatch _clock = new Stopwatch();
        private readonly Random _rng = new Random(2026);
        private bool _isRenderingHooked;
        private double _lastTimestampSeconds;
        private double _elapsedSeconds;

        private TutorAvatarState _state = TutorAvatarState.Idle;
        private double _celebrationSecondsRemaining;

        private double _targetListeningLevel;
        private double _targetSpeakingLevel;

        // Smoothed 60fps whole-portrait rig state (breathe, sway, lean-in, speech pulse, celebratory hop)
        private double _portraitBaseScale = FemalePortraitBaseScale;
        private double _portraitScale = 1.0;
        private double _portraitRotate;
        private double _portraitShiftX;
        private double _portraitShiftY;

        private double _celebrateAlpha;
        private double _thinkingAlpha;
        private double _auraEnergy;
        private double _ripplePhase;

        // ---- Lip sync (mouth patch frames) + blink patch state ----
        private AvatarFrameSet _frames = FemaleFrames;
        private MouthShape _baseMouthShape = MouthShape.Small;
        // True for female / sporty: their base smile IS the Small shape and the patch file named
        // "mouth_small.png" actually depicts the wider, oral-cavity-visible Open shape.
        private bool _smallPatchIsOpenShape = true;

        // Latest raw speaking level from the playback timer (40 ms cadence = 25 fps envelope samples).
        private double _speechRawLevel;
        private double _mouthSampleDelta;
        private double _mouthOpenness;
        private MouthShape _mouthShape = MouthShape.Closed;
        private bool _mouthShapeValid;

        // Two-layer crossfade between mouth patches: Back holds the previous patch, Front the incoming one.
        private ImageSource _mouthVisibleSource;
        private ImageSource _mouthPendingSource;
        private double _mouthFadeElapsed;
        private bool _mouthFadeActive;

        // Random blink scheduling (kept subtle and independent of the avatar state).
        private ImageSource _blinkSource;
        private double _nextBlinkTime = 1.6;
        private double _blinkStartTime = -1.0;

        public TutorAvatarControl()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            SetCharacter(TutorCharacterKind.FemaleAcademy);
            SetState(TutorAvatarState.Idle);
            SnapRigToCurrentState();
        }

        private static ImageSource LoadPortrait(string fileName)
        {
            try
            {
                // Touching PackUriHelper.UriSchemePack runs PackUriHelper's static constructor, which
                // registers the "pack://" scheme with System.Uri. Without this, creating a pack:// URI
                // outside a normal Application startup (unit test host, designer, automation) throws
                // "The URI prefix is not recognized".
                _ = PackUriHelper.UriSchemePack;

                var uri = new Uri(
                    "pack://application:,,,/ClassroomAi.Wpf;component/Assets/Avatars/" + fileName,
                    UriKind.Absolute);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = uri;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception ex)
            {
                // Keep the control usable (empty medallion) instead of crashing the host when the
                // artwork resource cannot be resolved in the current environment.
                Debug.WriteLine("TutorAvatarControl: failed to load portrait '" + fileName + "': " + ex.Message);
                return null;
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_isRenderingHooked) return;
            _clock.Restart();
            _lastTimestampSeconds = 0;
            CompositionTarget.Rendering += OnCompositionTargetRendering;
            _isRenderingHooked = true;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (!_isRenderingHooked) return;
            CompositionTarget.Rendering -= OnCompositionTargetRendering;
            _clock.Stop();
            _isRenderingHooked = false;
        }

        public void SetCharacter(TutorCharacterKind kind)
        {
            switch (kind)
            {
                case TutorCharacterKind.MaleSporty:
                    PortraitImage.Source = MaleSportyPortrait.Value;
                    _portraitBaseScale = MaleSportyPortraitBaseScale;
                    _frames = MaleSportyFrames;
                    _baseMouthShape = MouthShape.Small; // base artwork: clenched-teeth smile, narrower than mouth_small.png
                    _smallPatchIsOpenShape = true;
                    break;
                case TutorCharacterKind.MaleBritish:
                    PortraitImage.Source = MaleScholarPortrait.Value;
                    _portraitBaseScale = MaleScholarPortraitBaseScale;
                    _frames = MaleScholarFrames;
                    _baseMouthShape = MouthShape.Closed; // base artwork: closed gentle smile
                    _smallPatchIsOpenShape = false;
                    break;
                default:
                    PortraitImage.Source = FemalePortrait.Value;
                    _portraitBaseScale = FemalePortraitBaseScale;
                    _frames = FemaleFrames;
                    _baseMouthShape = MouthShape.Small; // base artwork: clenched-teeth smile, narrower than mouth_small.png
                    _smallPatchIsOpenShape = true;
                    break;
            }

            ResetFrameOverlays();
            ApplyVisualRig();
        }

        public void TriggerCelebration(int durationMs = 2000)
        {
            _celebrationSecondsRemaining = Math.Max(0.9, durationMs / 1000.0);
            SetState(TutorAvatarState.Celebrating);
        }

        public void SetState(TutorAvatarState state)
        {
            TutorAvatarState previousState = _state;
            _state = state;
            if (state != TutorAvatarState.Celebrating)
                _celebrationSecondsRemaining = 0;
            if (state != TutorAvatarState.Listening)
                _targetListeningLevel = 0;
            if (state != TutorAvatarState.Speaking)
                _targetSpeakingLevel = 0;

            if (state != TutorAvatarState.Speaking)
            {
                // Natural smiling base mouth outside of speech.
                _speechRawLevel = 0;
                _mouthSampleDelta = 0;
                _mouthOpenness = 0;
                _mouthShapeValid = false;
                DriveMouthTarget(null);
            }
            else if (previousState != TutorAvatarState.Speaking)
            {
                // Start each utterance from closed lips; the incoming 25 fps envelope drives it open.
                _speechRawLevel = 0;
                _mouthSampleDelta = 0;
                _mouthOpenness = 0;
                _mouthShape = MouthShape.Closed;
                _mouthShapeValid = true;
                DriveMouthTarget(ResolveMouthFrame(_mouthShape));
            }
            if (!_isRenderingHooked)
                CommitMouthVisible();

            ApplyStateChrome(state);

            if (state == TutorAvatarState.Speaking)
                _targetSpeakingLevel = Math.Max(_targetSpeakingLevel, 0.22);

            if (!_isRenderingHooked)
                SnapRigToCurrentState();
        }

        public void SetListeningLevel(double level)
        {
            if (_state != TutorAvatarState.Listening) return;
            _targetListeningLevel = Clamp01(level);
            if (!_isRenderingHooked)
            {
                _auraEnergy = _targetListeningLevel;
                ApplyVisualRig();
            }
        }

        public void SetSpeakingLevel(double level)
        {
            if (_state != TutorAvatarState.Speaking)
            {
                _targetSpeakingLevel = 0;
                _speechRawLevel = 0;
                _mouthSampleDelta = 0;
                DriveMouthTarget(null);
                if (!_isRenderingHooked)
                {
                    _portraitScale = 1.0;
                    _auraEnergy = 0;
                    CommitMouthVisible();
                    ApplyVisualRig();
                }
                return;
            }

            // Keep the unclamped envelope (TTS RMS * 8) for lip sync: the arrival rate is 25 fps,
            // the same cadence the playback timer samples _speechLevels at.
            double raw = double.IsNaN(level) || double.IsInfinity(level)
                ? 0.0
                : Math.Max(0.0, Math.Min(level, 1.6));
            _mouthSampleDelta = raw - _speechRawLevel;
            _speechRawLevel = raw;

            _targetSpeakingLevel = Clamp01(level);
            if (!_isRenderingHooked)
            {
                _portraitScale = 1.006 + _targetSpeakingLevel * 0.020;
                _auraEnergy = _targetSpeakingLevel;
                UpdateMouthLipsync(0.04);
                CommitMouthVisible();
                ApplyVisualRig();
            }
        }

        private void ApplyStateChrome(TutorAvatarState state)
        {
            bool showWaveBars = state == TutorAvatarState.Listening || state == TutorAvatarState.Speaking;
            StatusDot.Visibility = showWaveBars ? Visibility.Collapsed : Visibility.Visible;
            WaveBarsPanel.Visibility = showWaveBars ? Visibility.Visible : Visibility.Collapsed;

            switch (state)
            {
                case TutorAvatarState.Listening:
                    StateText.Text = "正在认真听你说…";
                    StatusDot.Fill = ListeningDotBrush;
                    SetWaveBarBrush(ListeningDotBrush);
                    PortraitRing.BorderBrush = ListeningBorderBrush;
                    OuterPulseRing.Stroke = ListeningRingStroke;
                    AudioRippleRing.Stroke = ListeningRingStroke;
                    SetAuraGlowColor(Color.FromRgb(244, 63, 94));
                    PortraitShadow.Color = Color.FromRgb(190, 18, 60);
                    break;

                case TutorAvatarState.Thinking:
                    StateText.Text = "正在组织回复…";
                    StatusDot.Fill = ThinkingDotBrush;
                    PortraitRing.BorderBrush = ThinkingBorderBrush;
                    OuterPulseRing.Stroke = ThinkingRingStroke;
                    AudioRippleRing.Stroke = ThinkingRingStroke;
                    SetAuraGlowColor(Color.FromRgb(139, 92, 246));
                    PortraitShadow.Color = Color.FromRgb(91, 33, 182);
                    break;

                case TutorAvatarState.Speaking:
                    StateText.Text = "正在朗读…";
                    StatusDot.Fill = SpeakingDotBrush;
                    SetWaveBarBrush(SpeakingDotBrush);
                    PortraitRing.BorderBrush = SpeakingBorderBrush;
                    OuterPulseRing.Stroke = SpeakingRingStroke;
                    AudioRippleRing.Stroke = SpeakingRingStroke;
                    SetAuraGlowColor(Color.FromRgb(34, 197, 94));
                    PortraitShadow.Color = Color.FromRgb(21, 128, 61);
                    break;

                case TutorAvatarState.Celebrating:
                    StateText.Text = "达标通过";
                    StatusDot.Fill = CelebratingDotBrush;
                    PortraitRing.BorderBrush = CelebratingBorderBrush;
                    OuterPulseRing.Stroke = CelebratingRingStroke;
                    AudioRippleRing.Stroke = CelebratingRingStroke;
                    SetAuraGlowColor(Color.FromRgb(251, 191, 36));
                    PortraitShadow.Color = Color.FromRgb(180, 83, 9);
                    break;

                case TutorAvatarState.Encouraging:
                    StateText.Text = "发现语法错误 · 请看红框纠正";
                    StatusDot.Fill = EncouragingDotBrush;
                    PortraitRing.BorderBrush = EncouragingBorderBrush;
                    OuterPulseRing.Stroke = EncouragingRingStroke;
                    AudioRippleRing.Stroke = EncouragingRingStroke;
                    SetAuraGlowColor(Color.FromRgb(239, 68, 68));
                    PortraitShadow.Color = Color.FromRgb(185, 28, 28);
                    break;

                default:
                    StateText.Text = "随时准备对话";
                    StatusDot.Fill = IdleDotBrush;
                    PortraitRing.BorderBrush = IdleBorderBrush;
                    OuterPulseRing.Stroke = IdleRingStroke;
                    AudioRippleRing.Stroke = IdleRingStroke;
                    SetAuraGlowColor(Color.FromRgb(99, 102, 241));
                    PortraitShadow.Color = Color.FromRgb(30, 58, 138);
                    break;
            }
        }

        private void OnCompositionTargetRendering(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastTimestampSeconds;
            _lastTimestampSeconds = now;
            if (dt <= 0) return;
            if (dt > 0.045) dt = 0.045;
            _elapsedSeconds += dt;

            if (_state == TutorAvatarState.Celebrating && _celebrationSecondsRemaining > 0)
            {
                _celebrationSecondsRemaining -= dt;
                if (_celebrationSecondsRemaining <= 0)
                    SetState(TutorAvatarState.Idle);
            }

            StepAnimation(dt);
            ApplyVisualRig();
        }

        private void StepAnimation(double dt)
        {
            double t = _elapsedSeconds;

            double targetScale;
            double targetRotate;
            double targetShiftX;
            double targetShiftY;
            double targetCelebrateAlpha = 0;
            double targetThinkingAlpha = 0;
            double targetAura;

            switch (_state)
            {
                case TutorAvatarState.Listening:
                    // Leans in a little and tilts an ear toward the student
                    targetRotate = -2.8 + Math.Sin(t * 1.4) * 0.7;
                    targetShiftX = -0.8 + Math.Sin(t * 0.9) * 0.5;
                    targetShiftY = 0.9 - _targetListeningLevel * 1.4;
                    targetScale = 1.012 + _targetListeningLevel * 0.012;
                    targetAura = 0.25 + _targetListeningLevel * 0.75;
                    break;

                case TutorAvatarState.Thinking:
                    // Gentle curious head tilt while pondering
                    targetRotate = 3.2 + Math.Sin(t * 1.1) * 0.8;
                    targetShiftX = 1.8 + Math.Sin(t * 0.8) * 0.4;
                    targetShiftY = -1.2 + Math.Sin(t * 1.3) * 0.35;
                    targetScale = 1.004;
                    targetThinkingAlpha = 1.0;
                    targetAura = 0.26 + 0.18 * (0.5 + 0.5 * Math.Sin(t * 2.8));
                    break;

                case TutorAvatarState.Speaking:
                    // Rhythmic speech bob & voice-driven pulse
                    double speechPulse = _targetSpeakingLevel;
                    targetRotate = Math.Sin(t * 1.9) * (1.2 + speechPulse * 1.4);
                    targetShiftX = Math.Sin(t * 1.25) * (1.0 + speechPulse * 0.7);
                    targetShiftY = Math.Sin(t * 3.8) * (0.4 + speechPulse * 0.9) - speechPulse * 0.6;
                    targetScale = 1.006 + speechPulse * 0.020;
                    targetAura = 0.22 + speechPulse * 0.78;
                    break;

                case TutorAvatarState.Celebrating:
                    // Joyful little hop + wiggle with sparkles
                    double joyBounce = Math.Sin(t * 6.8);
                    targetShiftY = -Math.Abs(joyBounce) * 5.0;
                    targetShiftX = joyBounce * 1.2;
                    targetRotate = joyBounce * 3.8;
                    targetScale = 1.018 + Math.Abs(joyBounce) * 0.016;
                    targetCelebrateAlpha = 1.0;
                    targetAura = 0.55 + 0.35 * Math.Abs(joyBounce);
                    break;

                case TutorAvatarState.Encouraging:
                    targetRotate = -2.2 + Math.Sin(t * 1.3) * 0.55;
                    targetShiftX = -0.5;
                    targetShiftY = 0.6 + Math.Sin(t * 1.6) * 0.3;
                    targetScale = 1.004;
                    targetAura = 0.24 + 0.14 * (0.5 + 0.5 * Math.Sin(t * 2.2));
                    break;

                default:
                    // Calm idle breathing + slow sway
                    targetRotate = Math.Sin(t * 0.85) * 1.5;
                    targetShiftX = Math.Sin(t * 0.62) * 1.1;
                    targetShiftY = Math.Sin(t * 1.75) * 1.0;
                    targetScale = 1.006 + Math.Sin(t * 1.75) * 0.006;
                    targetAura = 0.08 + 0.07 * (0.5 + 0.5 * Math.Sin(t * 1.75));
                    break;
            }

            _portraitScale = LerpExp(_portraitScale, targetScale, 6.0, dt);
            _portraitRotate = LerpExp(_portraitRotate, targetRotate, 8.0, dt);
            _portraitShiftX = LerpExp(_portraitShiftX, targetShiftX, 7.0, dt);
            _portraitShiftY = LerpExp(_portraitShiftY, targetShiftY, 8.5, dt);

            _celebrateAlpha = LerpExp(_celebrateAlpha, targetCelebrateAlpha, 9.0, dt);
            _thinkingAlpha = LerpExp(_thinkingAlpha, targetThinkingAlpha, 9.0, dt);

            UpdateMouthLipsync(dt);
            UpdateBlink(t);

            double auraRate = targetAura > _auraEnergy ? 18.0 : 9.0;
            _auraEnergy = LerpExp(_auraEnergy, targetAura, auraRate, dt);

            // Smooth expanding audio ripple wave during active voice states
            bool rippleActive = _state == TutorAvatarState.Listening || _state == TutorAvatarState.Speaking || _state == TutorAvatarState.Celebrating;
            if (rippleActive)
            {
                _ripplePhase = (_ripplePhase + dt * (0.65 + _auraEnergy * 0.45)) % 1.0;
            }
            else
            {
                _ripplePhase = 0;
            }
        }

        // ==================== Lip-sync mouth patches & blink ====================

        private static double MouthThresholdForShape(MouthShape shape)
        {
            switch (shape)
            {
                case MouthShape.Small: return SmallThreshold;
                case MouthShape.Open: return OpenThreshold;
                case MouthShape.Wide: return WideThreshold;
                default: return 0.0;
            }
        }

        private static MouthShape QuantizeMouthShape(double openness)
        {
            if (openness < SmallThreshold) return MouthShape.Closed;
            if (openness < OpenThreshold) return MouthShape.Small;
            if (openness < WideThreshold) return MouthShape.Open;
            return MouthShape.Wide;
        }

        private ImageSource ResolveMouthFrame(MouthShape shape)
        {
            // The base artwork already shows one shape natively; no overlay is needed for it.
            if (shape == _baseMouthShape) return null;
            switch (shape)
            {
                case MouthShape.Closed: return _frames.MouthClosed.Value;
                case MouthShape.Small: return _frames.MouthSmall.Value;
                // For female / sporty the base already serves Small, so the "small" patch file is
                // the mid-open Open shape (no dedicated mouth_open.png exists for those two).
                case MouthShape.Open:
                    return _smallPatchIsOpenShape ? _frames.MouthSmall.Value : _frames.MouthOpen.Value;
                default: return _frames.MouthWide.Value;
            }
        }

        private void UpdateMouthLipsync(double dt)
        {
            if (_state == TutorAvatarState.Speaking)
            {
                // Soft-knee the raw envelope so normal speech spreads across small/open/wide
                // instead of pinning at the top (raw RMS * 8 sits in ~0.3..1.6).
                double target = Math.Tanh(_speechRawLevel / 0.9);

                // Rising edges open the mouth faster than falling edges close it (natural attack/release).
                double edge = Math.Min(1.0, Math.Abs(_mouthSampleDelta) / 0.25);
                double rate = _mouthSampleDelta > 0.0
                    ? 22.0 + edge * 30.0
                    : 12.0 + edge * 18.0;
                _mouthOpenness = LerpExp(_mouthOpenness, target, rate, dt);
                if (_speechRawLevel < 0.02 && _mouthOpenness < 0.03)
                    _mouthOpenness = 0.0;

                MouthShape wanted = QuantizeMouthShape(_mouthOpenness);
                if (_mouthShapeValid && wanted != _mouthShape)
                {
                    // Hysteresis: only step across a boundary after clearing it by a small margin.
                    if ((int)wanted > (int)_mouthShape)
                    {
                        if (_mouthOpenness < MouthThresholdForShape(wanted) + ShapeHysteresis)
                            wanted = _mouthShape;
                    }
                    else if (_mouthOpenness > MouthThresholdForShape(_mouthShape) - ShapeHysteresis)
                    {
                        wanted = _mouthShape;
                    }
                }
                _mouthShape = wanted;
                _mouthShapeValid = true;
                DriveMouthTarget(ResolveMouthFrame(_mouthShape));
            }
            else
            {
                _mouthOpenness = 0.0;
                _mouthShapeValid = false;
                DriveMouthTarget(null); // back to the base portrait's natural mouth
            }

            if (_mouthFadeActive)
            {
                _mouthFadeElapsed += dt;
                double p = Clamp01(_mouthFadeElapsed / MouthCrossfadeSeconds);
                ApplyMouthFade(p * p * (3.0 - 2.0 * p));
                if (p >= 1.0)
                    CommitMouthVisible();
            }
        }

        private void DriveMouthTarget(ImageSource target)
        {
            if (_mouthFadeActive)
            {
                if (ReferenceEquals(target, _mouthPendingSource)) return;
                CommitMouthVisible(); // settle the in-flight fade before starting the next brief one
            }
            if (ReferenceEquals(target, _mouthVisibleSource)) return;

            // Back = whatever is currently visible (previous patch, or nothing when base is visible),
            // Front = the incoming patch. The incoming patch fades in over the previous one, so the
            // opaque mouth interior crossfades directly without showing the base through it.
            MouthFrameBack.Source = _mouthVisibleSource;
            MouthFrameBack.Opacity = _mouthVisibleSource != null ? 1.0 : 0.0;
            MouthFrameFront.Source = target;
            MouthFrameFront.Opacity = 0.0;
            _mouthPendingSource = target;
            _mouthFadeElapsed = 0.0;
            _mouthFadeActive = true;
        }

        private void ApplyMouthFade(double eased)
        {
            if (_mouthPendingSource != null)
                MouthFrameFront.Opacity = eased;
            else
                MouthFrameBack.Opacity = 1.0 - eased; // fading back to the base artwork mouth
        }

        private void CommitMouthVisible()
        {
            // Only meaningful while a fade is in flight: if none is active the layers already
            // match _mouthVisibleSource (DriveMouthTarget returned early or never started), so
            // committing would wrongly clear the visible patch (e.g. repeated SetSpeakingLevel
            // calls in the same shape while the render loop is not hooked).
            if (!_mouthFadeActive) return;
            _mouthVisibleSource = _mouthPendingSource;
            _mouthPendingSource = null;
            _mouthFadeActive = false;
            MouthFrameBack.Source = null;
            MouthFrameBack.Opacity = 0.0;
            MouthFrameFront.Source = _mouthVisibleSource;
            MouthFrameFront.Opacity = _mouthVisibleSource != null ? 1.0 : 0.0;
        }

        private void HideMouthImmediately()
        {
            _mouthFadeActive = false;
            _mouthVisibleSource = null;
            _mouthPendingSource = null;
            MouthFrameBack.Source = null;
            MouthFrameBack.Opacity = 0.0;
            MouthFrameFront.Source = null;
            MouthFrameFront.Opacity = 0.0;
        }

        private void ResetFrameOverlays()
        {
            HideMouthImmediately();
            _mouthOpenness = 0.0;
            _mouthShapeValid = false;
            _mouthShape = MouthShape.Closed;
            _speechRawLevel = 0.0;
            _mouthSampleDelta = 0.0;

            _blinkSource = null;
            _blinkStartTime = -1.0;
            BlinkFrameImage.Source = null;
            BlinkFrameImage.Opacity = 0.0;
            _nextBlinkTime = _elapsedSeconds + 1.3 + _rng.NextDouble() * 1.8;
        }

        private void UpdateBlink(double t)
        {
            // Blink patch fades in fast, holds briefly, fades out — a natural ~190 ms blink.
            if (_blinkStartTime < 0.0)
            {
                BlinkFrameImage.Opacity = 0.0;
                if (t < _nextBlinkTime) return;

                if (_blinkSource == null)
                    _blinkSource = _frames.Blink.Value;
                if (_blinkSource == null)
                {
                    _nextBlinkTime = t + 3.0; // assets missing in this host: skip gracefully
                    return;
                }

                BlinkFrameImage.Source = _blinkSource;
                _blinkStartTime = t;
            }

            double e = t - _blinkStartTime;
            double opacity;
            if (e < BlinkFadeInSeconds)
            {
                opacity = e / BlinkFadeInSeconds;
            }
            else if (e < BlinkFadeInSeconds + BlinkHoldSeconds)
            {
                opacity = 1.0;
            }
            else if (e < BlinkTotalSeconds)
            {
                opacity = 1.0 - (e - BlinkFadeInSeconds - BlinkHoldSeconds) / BlinkFadeOutSeconds;
            }
            else
            {
                opacity = 0.0;
                _blinkStartTime = -1.0;
                // Schedule the next blink; occasionally follow with a quick second blink.
                double gap = 2.4 + _rng.NextDouble() * 2.9;
                if (_rng.NextDouble() < 0.12)
                    gap = 0.22 + _rng.NextDouble() * 0.14;
                _nextBlinkTime = t + gap;
            }

            BlinkFrameImage.Opacity = Clamp01(opacity);
        }

        private void SnapRigToCurrentState()
        {
            _ripplePhase = (_state == TutorAvatarState.Listening || _state == TutorAvatarState.Speaking) ? 0.35 : 0;
            _celebrateAlpha = 0;
            _thinkingAlpha = 0;

            switch (_state)
            {
                case TutorAvatarState.Listening:
                    _portraitScale = 1.012; _portraitRotate = -2.8; _portraitShiftX = -0.8; _portraitShiftY = 0.9;
                    _auraEnergy = 0.45;
                    break;
                case TutorAvatarState.Thinking:
                    _portraitScale = 1.004; _portraitRotate = 3.2; _portraitShiftX = 1.8; _portraitShiftY = -1.2;
                    _thinkingAlpha = 1.0;
                    _auraEnergy = 0.36;
                    break;
                case TutorAvatarState.Speaking:
                    _portraitScale = 1.006 + Math.Max(0.22, _targetSpeakingLevel) * 0.020;
                    _portraitRotate = 1.2; _portraitShiftX = 0.6; _portraitShiftY = -0.2;
                    _auraEnergy = 0.55;
                    break;
                case TutorAvatarState.Celebrating:
                    _portraitScale = 1.018; _portraitRotate = 3.2; _portraitShiftX = 0.5; _portraitShiftY = -1.5;
                    _celebrateAlpha = 1.0;
                    _auraEnergy = 0.75;
                    break;
                case TutorAvatarState.Encouraging:
                    _portraitScale = 1.004; _portraitRotate = -2.2; _portraitShiftX = -0.5; _portraitShiftY = 0.6;
                    _auraEnergy = 0.32;
                    break;
                default:
                    _portraitScale = 1.006; _portraitRotate = 0; _portraitShiftX = 0; _portraitShiftY = 0;
                    _auraEnergy = 0.12;
                    break;
            }
            ApplyVisualRig();
        }

        private void ApplyVisualRig()
        {
            double t = _elapsedSeconds;

            // 1. Whole-portrait motion (the artwork already carries the character's own lighting & backdrop)
            double scale = _portraitBaseScale * _portraitScale;
            PortraitScale.ScaleX = scale;
            PortraitScale.ScaleY = scale;
            PortraitRotate.Angle = _portraitRotate;
            PortraitShift.X = _portraitShiftX;
            PortraitShift.Y = _portraitShiftY;

            // 2. Soft ambient glow + expanding soundwave ripple (modern Siri/OpenAI voice aesthetic)
            double glowScale = 0.95 + _auraEnergy * 0.13 + Math.Sin(t * 2.4) * 0.012;
            AmbientGlowScale.ScaleX = glowScale;
            AmbientGlowScale.ScaleY = glowScale;
            AmbientGlowHalo.Opacity = 0.34 + _auraEnergy * 0.46;

            double outerScale = 0.97 + _auraEnergy * 0.06 + Math.Sin(t * 2.8) * 0.008;
            OuterRingScale.ScaleX = outerScale;
            OuterRingScale.ScaleY = outerScale;
            OuterPulseRing.Opacity = 0.16 + _auraEnergy * 0.32;

            bool showRipple = _state == TutorAvatarState.Listening || _state == TutorAvatarState.Speaking || _state == TutorAvatarState.Celebrating;
            if (showRipple && _auraEnergy > 0.08)
            {
                double rScale = 0.97 + _ripplePhase * (0.16 + _auraEnergy * 0.08);
                AudioRippleScale.ScaleX = rScale;
                AudioRippleScale.ScaleY = rScale;
                AudioRippleRing.Opacity = (1.0 - _ripplePhase) * (0.25 + _auraEnergy * 0.55);
            }
            else
            {
                AudioRippleRing.Opacity = 0;
            }

            // 3. Micro 4-bar audio equalizer in status pill
            if (WaveBarsPanel.Visibility == Visibility.Visible)
            {
                double eLevel = Math.Max(0.14, _auraEnergy);
                WaveBar1.Height = 3.2 + eLevel * (4.2 + 3.4 * Math.Abs(Math.Sin(t * 9.0)));
                WaveBar2.Height = 4.4 + eLevel * (5.6 + 3.4 * Math.Abs(Math.Sin(t * 11.4 + 1.0)));
                WaveBar3.Height = 3.8 + eLevel * (5.0 + 3.4 * Math.Abs(Math.Sin(t * 9.8 + 2.1)));
                WaveBar4.Height = 3.2 + eLevel * (4.0 + 3.2 * Math.Abs(Math.Sin(t * 8.2 + 3.0)));
            }

            // 4. Floating thinking cloud & wave dots
            ThinkingBadge.Opacity = _thinkingAlpha;
            if (_thinkingAlpha > 0.01)
            {
                ThinkDot1Shift.Y = -Math.Max(0, Math.Sin(t * 6.0)) * 3.2;
                ThinkDot2Shift.Y = -Math.Max(0, Math.Sin(t * 6.0 - 1.0)) * 3.2;
                ThinkDot3Shift.Y = -Math.Max(0, Math.Sin(t * 6.0 - 2.0)) * 3.2;
            }

            // 5. Floating celebration sparkles
            CelebrationOverlay.Opacity = _celebrateAlpha;
            if (_celebrateAlpha > 0.01)
            {
                Star1Shift.Y = -Math.Abs(Math.Sin(t * 3.6)) * 8.0;
                Star2Shift.Y = -Math.Abs(Math.Cos(t * 4.0)) * 9.0;
                Star3Shift.Y = -Math.Abs(Math.Sin(t * 3.2 + 1.0)) * 7.0;
                Star4Shift.Y = -Math.Abs(Math.Cos(t * 3.8 + 0.7)) * 7.5;
                Star1Rotate.Angle = Math.Sin(t * 3.0) * 14;
                Star2Rotate.Angle = Math.Cos(t * 3.4) * 18;
                Star3Rotate.Angle = Math.Sin(t * 2.8) * 16;
                Star4Rotate.Angle = Math.Cos(t * 3.2) * 14;
            }
        }

        private void SetAuraGlowColor(Color color)
        {
            AuraGlowInnerStop.Color = Color.FromArgb(90, color.R, color.G, color.B);
            AuraGlowMidStop.Color = Color.FromArgb(38, color.R, color.G, color.B);
        }

        private void SetWaveBarBrush(Brush brush)
        {
            WaveBar1.Background = brush;
            WaveBar2.Background = brush;
            WaveBar3.Background = brush;
            WaveBar4.Background = brush;
        }

        private static double LerpExp(double current, double target, double rate, double dt)
        {
            double alpha = 1.0 - Math.Exp(-rate * dt);
            return current + (target - current) * alpha;
        }

        private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);

        private static Brush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }
    }

    public enum TutorAvatarState
    {
        Idle,
        Listening,
        Thinking,
        Speaking,
        Celebrating,
        Encouraging
    }
}

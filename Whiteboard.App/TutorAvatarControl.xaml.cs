using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Whiteboard.App
{
    public enum TutorCharacterKind
    {
        FemaleAcademy = 0,
        MaleSporty = 1,
        MaleBritish = 2
    }

    public partial class TutorAvatarControl : UserControl
    {
        private static readonly Brush IdleDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(148, 163, 184)));
        private static readonly Brush IdleRingBrush = Freeze(new SolidColorBrush(Color.FromArgb(26, 59, 130, 246)));
        private static readonly Brush IdleBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(147, 197, 253)));

        private static readonly Brush ListeningDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(244, 63, 94)));
        private static readonly Brush ListeningRingBrush = Freeze(new SolidColorBrush(Color.FromArgb(44, 251, 113, 133)));
        private static readonly Brush ListeningBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(251, 113, 133)));

        private static readonly Brush ThinkingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(124, 58, 237)));
        private static readonly Brush ThinkingRingBrush = Freeze(new SolidColorBrush(Color.FromArgb(36, 139, 92, 246)));
        private static readonly Brush ThinkingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(196, 181, 253)));

        private static readonly Brush SpeakingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(34, 197, 94)));
        private static readonly Brush SpeakingRingBrush = Freeze(new SolidColorBrush(Color.FromArgb(42, 34, 197, 94)));
        private static readonly Brush SpeakingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(74, 222, 128)));

        private static readonly Brush CelebratingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(245, 158, 11)));
        private static readonly Brush CelebratingRingBrush = Freeze(new SolidColorBrush(Color.FromArgb(52, 251, 191, 36)));
        private static readonly Brush CelebratingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(251, 191, 36)));

        private static readonly Brush EncouragingDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 38, 38)));
        private static readonly Brush EncouragingRingBrush = Freeze(new SolidColorBrush(Color.FromArgb(44, 239, 68, 68)));
        private static readonly Brush EncouragingBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(248, 113, 113)));

        private readonly DispatcherTimer _ambientTimer;
        private TutorAvatarState _state;
        private int _tickCount;
        private int _celebrateTicksRemaining;

        public TutorAvatarControl()
        {
            InitializeComponent();
            _ambientTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(120)
            };
            _ambientTimer.Tick += AmbientTimer_Tick;
            Loaded += (s, e) => _ambientTimer.Start();
            Unloaded += (s, e) => _ambientTimer.Stop();
            SetCharacter(TutorCharacterKind.FemaleAcademy);
            SetState(TutorAvatarState.Idle);
        }

        public void SetCharacter(TutorCharacterKind kind)
        {
            bool isFemale = kind == TutorCharacterKind.FemaleAcademy;
            bool isMaleUs = kind == TutorCharacterKind.MaleSporty;
            bool isMaleUk = kind == TutorCharacterKind.MaleBritish;

            FemaleBackHair.Visibility = isFemale ? Visibility.Visible : Visibility.Collapsed;
            FemaleFrontHair.Visibility = isFemale ? Visibility.Visible : Visibility.Collapsed;
            FemaleOutfit.Visibility = isFemale ? Visibility.Visible : Visibility.Collapsed;

            MaleUsBackHair.Visibility = isMaleUs ? Visibility.Visible : Visibility.Collapsed;
            MaleUsFrontHair.Visibility = isMaleUs ? Visibility.Visible : Visibility.Collapsed;
            MaleUsOutfit.Visibility = isMaleUs ? Visibility.Visible : Visibility.Collapsed;

            MaleUkBackHair.Visibility = isMaleUk ? Visibility.Visible : Visibility.Collapsed;
            MaleUkFrontHair.Visibility = isMaleUk ? Visibility.Visible : Visibility.Collapsed;
            MaleUkOutfit.Visibility = isMaleUk ? Visibility.Visible : Visibility.Collapsed;
            BritishGlasses.Visibility = isMaleUk ? Visibility.Visible : Visibility.Collapsed;
        }

        public void TriggerCelebration(int durationMs = 2000)
        {
            _celebrateTicksRemaining = Math.Max(8, durationMs / 120);
            SetState(TutorAvatarState.Celebrating);
        }

        public void SetState(TutorAvatarState state)
        {
            _state = state;
            if (state != TutorAvatarState.Celebrating)
                _celebrateTicksRemaining = 0;

            // Reset shared overlays
            EyesGroup.Visibility = Visibility.Visible;
            HappyEyesGroup.Visibility = Visibility.Collapsed;
            CelebrateMouth.Visibility = Visibility.Collapsed;
            CelebrationOverlay.Visibility = Visibility.Collapsed;
            ThinkingBadge.Visibility = Visibility.Collapsed;
            HeadTiltTransform.Angle = 0;
            BrowsShift.Y = 0;

            switch (state)
            {
                case TutorAvatarState.Listening:
                    StateText.Text = "正在认真听你说…";
                    StatusDot.Fill = ListeningDotBrush;
                    OuterPulseRing.Fill = ListeningRingBrush;
                    InnerPulseRing.Fill = ListeningRingBrush;
                    PortraitRing.BorderBrush = ListeningBorderBrush;
                    SmileMouth.Visibility = Visibility.Visible;
                    SpeakingMouth.Visibility = Visibility.Collapsed;
                    HeadTiltTransform.Angle = -3.5;
                    BrowsShift.Y = -2.0;
                    SetPulseScale(0.99, 1.0, 0.48);
                    break;

                case TutorAvatarState.Thinking:
                    StateText.Text = "正在组织回复…";
                    StatusDot.Fill = ThinkingDotBrush;
                    OuterPulseRing.Fill = ThinkingRingBrush;
                    InnerPulseRing.Fill = ThinkingRingBrush;
                    PortraitRing.BorderBrush = ThinkingBorderBrush;
                    ThinkingBadge.Visibility = Visibility.Visible;
                    SmileMouth.Visibility = Visibility.Visible;
                    SpeakingMouth.Visibility = Visibility.Collapsed;
                    HeadTiltTransform.Angle = 4.5;
                    BrowsShift.Y = -1.5;
                    SetPulseScale(0.96, 0.98, 0.42);
                    break;

                case TutorAvatarState.Speaking:
                    StateText.Text = "正在朗读…";
                    StatusDot.Fill = SpeakingDotBrush;
                    OuterPulseRing.Fill = SpeakingRingBrush;
                    InnerPulseRing.Fill = SpeakingRingBrush;
                    PortraitRing.BorderBrush = SpeakingBorderBrush;
                    BrowsShift.Y = -1.2;
                    SetSpeakingLevel(0.14);
                    break;

                case TutorAvatarState.Celebrating:
                    StateText.Text = "太棒啦！继续加油";
                    StatusDot.Fill = CelebratingDotBrush;
                    OuterPulseRing.Fill = CelebratingRingBrush;
                    InnerPulseRing.Fill = CelebratingRingBrush;
                    PortraitRing.BorderBrush = CelebratingBorderBrush;
                    EyesGroup.Visibility = Visibility.Collapsed;
                    HappyEyesGroup.Visibility = Visibility.Visible;
                    SmileMouth.Visibility = Visibility.Collapsed;
                    SpeakingMouth.Visibility = Visibility.Collapsed;
                    CelebrateMouth.Visibility = Visibility.Visible;
                    CelebrationOverlay.Visibility = Visibility.Visible;
                    BrowsShift.Y = -2.5;
                    SetPulseScale(1.04, 1.02, 0.62);
                    break;

                case TutorAvatarState.Encouraging:
                    StateText.Text = "发现语法错误 · 请看红框纠正";
                    StatusDot.Fill = EncouragingDotBrush;
                    OuterPulseRing.Fill = EncouragingRingBrush;
                    InnerPulseRing.Fill = EncouragingRingBrush;
                    PortraitRing.BorderBrush = EncouragingBorderBrush;
                    SmileMouth.Visibility = Visibility.Visible;
                    SpeakingMouth.Visibility = Visibility.Collapsed;
                    HeadTiltTransform.Angle = -2.5;
                    SetPulseScale(0.98, 0.99, 0.44);
                    break;

                default:
                    StateText.Text = "随时准备对话";
                    StatusDot.Fill = IdleDotBrush;
                    OuterPulseRing.Fill = IdleRingBrush;
                    InnerPulseRing.Fill = IdleRingBrush;
                    PortraitRing.BorderBrush = IdleBorderBrush;
                    SmileMouth.Visibility = Visibility.Visible;
                    SpeakingMouth.Visibility = Visibility.Collapsed;
                    SetPulseScale(0.93, 0.95, 0.25);
                    break;
            }
        }

        public void SetListeningLevel(double level)
        {
            if (_state != TutorAvatarState.Listening) return;
            double normalized = Math.Max(0, Math.Min(1, level));
            double outer = 0.97 + normalized * 0.14;
            double inner = 0.98 + normalized * 0.09;
            SetPulseScale(outer, inner, 0.35 + normalized * 0.55);
            CharacterFloatTransform.Y = -normalized * 3.0;
        }

        public void SetSpeakingLevel(double level)
        {
            if (_state != TutorAvatarState.Speaking)
            {
                if (_state != TutorAvatarState.Celebrating)
                    SmileMouth.Visibility = Visibility.Visible;
                SpeakingMouth.Visibility = Visibility.Collapsed;
                return;
            }

            double normalized = Math.Max(0, Math.Min(1, level));
            if (normalized < 0.05)
            {
                SmileMouth.Visibility = Visibility.Visible;
                SpeakingMouth.Visibility = Visibility.Collapsed;
                SetPulseScale(0.96, 0.98, 0.35);
                return;
            }

            SmileMouth.Visibility = Visibility.Collapsed;
            SpeakingMouth.Visibility = Visibility.Visible;
            double width = 16 + normalized * 9;
            double height = 5 + normalized * 12;
            SpeakingMouth.Width = width;
            SpeakingMouth.Height = height;
            Canvas.SetLeft(SpeakingMouth, 76 - width / 2.0);
            Canvas.SetTop(SpeakingMouth, 86 - height / 2.0);
            SpeakingMouth.CornerRadius = new CornerRadius(Math.Max(3, height * 0.5));
            CharacterFloatTransform.Y = -normalized * 2.2;
            SetPulseScale(0.97 + normalized * 0.13, 0.98 + normalized * 0.08, 0.35 + normalized * 0.50);
        }

        private void AmbientTimer_Tick(object sender, EventArgs e)
        {
            _tickCount++;

            // Gentle periodic natural eye blink (~every 3.5 seconds).
            if (_state != TutorAvatarState.Celebrating)
            {
                int blinkPhase = _tickCount % 28;
                EyeBlinkScale.ScaleY = blinkPhase == 0 ? 0.10 : 1.0;
            }

            if (_state == TutorAvatarState.Celebrating)
            {
                double bounce = Math.Sin(_tickCount * 0.85);
                CharacterFloatTransform.Y = -Math.Abs(bounce) * 4.5;
                HeadTiltTransform.Angle = bounce * 3.2;
                Star1Shift.Y = -Math.Abs(Math.Sin(_tickCount * 0.55)) * 8;
                Star2Shift.Y = -Math.Abs(Math.Cos(_tickCount * 0.60)) * 9;
                Star3Shift.Y = -Math.Abs(Math.Sin(_tickCount * 0.50 + 1.0)) * 7;
                Star4Shift.Y = -Math.Abs(Math.Cos(_tickCount * 0.55 + 0.8)) * 7;

                if (_celebrateTicksRemaining > 0)
                {
                    _celebrateTicksRemaining--;
                    if (_celebrateTicksRemaining == 0)
                    {
                        CharacterFloatTransform.Y = 0;
                        SetState(TutorAvatarState.Idle);
                    }
                }
            }
            else if (_state == TutorAvatarState.Thinking)
            {
                int dotPhase = _tickCount % 3;
                ThinkDot1.Opacity = dotPhase == 0 ? 1.0 : 0.3;
                ThinkDot2.Opacity = dotPhase == 1 ? 1.0 : 0.3;
                ThinkDot3.Opacity = dotPhase == 2 ? 1.0 : 0.3;
                double wave = 0.5 + 0.5 * Math.Sin(_tickCount * 0.45);
                CharacterFloatTransform.Y = Math.Sin(_tickCount * 0.3) * 1.8;
                SetPulseScale(0.95 + wave * 0.06, 0.97 + wave * 0.04, 0.28 + wave * 0.25);
            }
            else if (_state == TutorAvatarState.Idle || _state == TutorAvatarState.Encouraging)
            {
                double breathe = Math.Sin(_tickCount * 0.22);
                CharacterFloatTransform.Y = breathe * 1.6;
                SetPulseScale(0.92 + (0.5 + 0.5 * breathe) * 0.03, 0.94 + (0.5 + 0.5 * breathe) * 0.02, 0.22 + (0.5 + 0.5 * breathe) * 0.12);
            }
        }

        private void SetPulseScale(double outerScale, double innerScale, double opacity)
        {
            OuterRingScale.ScaleX = outerScale;
            OuterRingScale.ScaleY = outerScale;
            InnerRingScale.ScaleX = innerScale;
            InnerRingScale.ScaleY = innerScale;
            OuterPulseRing.Opacity = opacity * 0.65;
            InnerPulseRing.Opacity = opacity;
        }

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

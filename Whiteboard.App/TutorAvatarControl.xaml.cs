using System;
using System.Windows.Controls;
using System.Windows.Media;

namespace Whiteboard.App
{
    public partial class TutorAvatarControl : UserControl
    {
        private TutorAvatarState _state;

        public TutorAvatarControl()
        {
            InitializeComponent();
            SetState(TutorAvatarState.Idle);
        }

        public void SetState(TutorAvatarState state)
        {
            _state = state;
            StateText.Text = state switch
            {
                TutorAvatarState.Listening => "聆听中",
                TutorAvatarState.Thinking => "思考中",
                TutorAvatarState.Speaking => "正在说话",
                _ => "待机"
            };
            SetSpeakingLevel(state == TutorAvatarState.Speaking ? 0.08 : 0);
        }

        public void SetSpeakingLevel(double level)
        {
            if (_state != TutorAvatarState.Speaking) level = 0;
            double normalized = Math.Max(0, Math.Min(1, level));
            Mouth.Height = 3 + normalized * 13;
            Mouth.Width = 14 + normalized * 5;
            Mouth.CornerRadius = normalized > 0.35 ? new System.Windows.CornerRadius(7) : new System.Windows.CornerRadius(2);
            Mouth.Background = new SolidColorBrush(Color.FromRgb(159, 77, 88));
        }
    }

    public enum TutorAvatarState
    {
        Idle = 0,
        Listening = 1,
        Thinking = 2,
        Speaking = 3
    }
}

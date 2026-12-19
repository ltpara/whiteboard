using System;

namespace ClassroomAi.SystemSpeech
{
    public sealed class SystemSpeechSynthesisOptions
    {
        public string VoiceName { get; }
        public int SampleRate { get; }
        public int MaximumCharacters { get; }
        public int Rate { get; }
        public Func<float> SpeedProvider { get; }

        public SystemSpeechSynthesisOptions(string voiceName = null, int sampleRate = 22050,
            int maximumCharacters = 500, int rate = 0, Func<float> speedProvider = null)
        {
            if (sampleRate < 8000 || sampleRate > 48000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            if (maximumCharacters < 1 || maximumCharacters > 10000)
                throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
            if (rate < -10 || rate > 10) throw new ArgumentOutOfRangeException(nameof(rate));

            VoiceName = voiceName;
            SampleRate = sampleRate;
            MaximumCharacters = maximumCharacters;
            Rate = rate;
            SpeedProvider = speedProvider;
        }

        /// <summary>
        /// Converts a floating-point speed multiplier (e.g., 0.78x slow demo, 1.0x normal, 1.25x fast)
        /// into a Windows SAPI Rate value in [-10, 10].
        /// </summary>
        public static int MapSpeedToSapiRate(float speed)
        {
            if (float.IsNaN(speed) || float.IsInfinity(speed) || speed <= 0f) return 0;
            // SAPI Rate ≈ 0 at 1.0x, ~ -3 at 0.78x, ~ +3 at 1.25x
            double mapped = (speed - 1.0) * 12.0;
            int rate = (int)Math.Round(mapped);
            if (rate < -10) return -10;
            if (rate > 10) return 10;
            return rate;
        }
    }
}

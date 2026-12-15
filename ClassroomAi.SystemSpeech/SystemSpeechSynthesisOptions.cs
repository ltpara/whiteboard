namespace ClassroomAi.SystemSpeech
{
    public sealed class SystemSpeechSynthesisOptions
    {
        public string VoiceName { get; }
        public int SampleRate { get; }
        public int MaximumCharacters { get; }
        public int Rate { get; }

        public SystemSpeechSynthesisOptions(string voiceName = null, int sampleRate = 22050,
            int maximumCharacters = 500, int rate = 0)
        {
            if (sampleRate < 8000 || sampleRate > 48000)
                throw new System.ArgumentOutOfRangeException(nameof(sampleRate));
            if (maximumCharacters < 1 || maximumCharacters > 10000)
                throw new System.ArgumentOutOfRangeException(nameof(maximumCharacters));
            if (rate < -10 || rate > 10) throw new System.ArgumentOutOfRangeException(nameof(rate));

            VoiceName = voiceName;
            SampleRate = sampleRate;
            MaximumCharacters = maximumCharacters;
            Rate = rate;
        }
    }
}

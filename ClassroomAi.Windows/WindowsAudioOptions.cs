using System;

namespace ClassroomAi.Windows
{
    public sealed class WindowsAudioOptions
    {
        public int DeviceNumber { get; }
        public int SampleRate { get; }
        public int BitsPerSample { get; }
        public int Channels { get; }
        public int MaximumDurationSeconds { get; }

        public WindowsAudioOptions(int deviceNumber = 0, int sampleRate = 16000,
            int bitsPerSample = 16, int channels = 1, int maximumDurationSeconds = 600)
        {
            if (deviceNumber < 0) throw new ArgumentOutOfRangeException(nameof(deviceNumber));
            if (sampleRate != 16000 || bitsPerSample != 16 || channels != 1)
                throw new ArgumentException("The classroom speech pipeline requires 16 kHz mono PCM16 capture.");
            if (maximumDurationSeconds < 1 || maximumDurationSeconds > 3600)
                throw new ArgumentOutOfRangeException(nameof(maximumDurationSeconds));

            DeviceNumber = deviceNumber;
            SampleRate = sampleRate;
            BitsPerSample = bitsPerSample;
            Channels = channels;
            MaximumDurationSeconds = maximumDurationSeconds;
        }
    }
}

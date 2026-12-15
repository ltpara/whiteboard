using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Speech
{
    public sealed class AudioClip
    {
        private readonly byte[] _waveData;

        public int SampleRate { get; }
        public int Channels { get; }
        public int BitsPerSample { get; }
        public TimeSpan Duration { get; }
        public long DataLength => _waveData.LongLength;

        public AudioClip(byte[] waveData, int sampleRate, int channels, int bitsPerSample, TimeSpan duration)
        {
            if (waveData == null) throw new ArgumentNullException(nameof(waveData));
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
            if (bitsPerSample <= 0 || bitsPerSample % 8 != 0)
                throw new ArgumentOutOfRangeException(nameof(bitsPerSample));
            if (duration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));

            _waveData = (byte[])waveData.Clone();
            SampleRate = sampleRate;
            Channels = channels;
            BitsPerSample = bitsPerSample;
            Duration = duration;
        }

        public Stream OpenWaveStream()
        {
            return new MemoryStream((byte[])_waveData.Clone(), writable: false);
        }

        public byte[] CopyWaveData()
        {
            return (byte[])_waveData.Clone();
        }
    }

    public sealed class AudioLevelChangedEventArgs : EventArgs
    {
        public double RootMeanSquare { get; }
        public double Peak { get; }
        public DateTimeOffset Timestamp { get; }

        public AudioLevelChangedEventArgs(double rootMeanSquare, double peak, DateTimeOffset timestamp)
        {
            RootMeanSquare = rootMeanSquare;
            Peak = peak;
            Timestamp = timestamp;
        }
    }

    public interface IAudioCaptureService : IDisposable
    {
        event EventHandler<AudioLevelChangedEventArgs> LevelChanged;
        bool IsRecording { get; }
        string DeviceName { get; }
        void StartRecording();
        Task<AudioClip> GetSnapshotAsync(CancellationToken cancellationToken);
        Task<AudioClip> StopRecordingAsync(CancellationToken cancellationToken);
        void CancelRecording();
    }

    public interface IAudioPlaybackService : IDisposable
    {
        bool IsPlaying { get; }
        TimeSpan PlaybackPosition { get; }
        TimeSpan PlaybackDuration { get; }
        Task PlayAsync(AudioClip clip, CancellationToken cancellationToken);
        void Stop();
    }
}

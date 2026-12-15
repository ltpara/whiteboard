using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassroomAi.Core.Speech
{
    public enum AudioQualityStatus
    {
        Usable = 0,
        Rejected = 1,
        Uncalibrated = 2,
        UnsupportedFormat = 3
    }

    public enum AudioQualityIssue
    {
        None = 0,
        EmptyRecording = 1,
        TooShort = 2,
        NoSpeechDetected = 3,
        LowInputLevel = 4,
        Clipping = 5,
        ExcessNoise = 6,
        OverlappingSpeakers = 7,
        ProfileNotCalibrated = 8,
        UnsupportedAudioFormat = 9
    }

    public sealed class AudioQualityProfile
    {
        public string DeviceId { get; }
        public string DeviceName { get; }
        public string Placement { get; }
        public DateTimeOffset CalibratedAt { get; }
        public bool IsCalibrated { get; }
        public int ExpectedSampleRate { get; }
        public TimeSpan MinimumDuration { get; }
        public double SpeechFrameRmsThreshold { get; }
        public double MinimumSpeechFrameRatio { get; }
        public double MinimumOverallRms { get; }
        public double MaximumClippedSampleRatio { get; }
        public double MinimumEstimatedSnrDb { get; }

        public AudioQualityProfile(string deviceId, string deviceName, string placement,
            DateTimeOffset calibratedAt, bool isCalibrated, int expectedSampleRate,
            TimeSpan minimumDuration, double speechFrameRmsThreshold,
            double minimumSpeechFrameRatio, double minimumOverallRms,
            double maximumClippedSampleRatio, double minimumEstimatedSnrDb)
        {
            if (expectedSampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(expectedSampleRate));
            if (minimumDuration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(minimumDuration));
            ValidateRatio(speechFrameRmsThreshold, nameof(speechFrameRmsThreshold));
            ValidateRatio(minimumSpeechFrameRatio, nameof(minimumSpeechFrameRatio));
            ValidateRatio(minimumOverallRms, nameof(minimumOverallRms));
            ValidateRatio(maximumClippedSampleRatio, nameof(maximumClippedSampleRatio));
            if (double.IsNaN(minimumEstimatedSnrDb) || double.IsInfinity(minimumEstimatedSnrDb))
                throw new ArgumentOutOfRangeException(nameof(minimumEstimatedSnrDb));

            DeviceId = deviceId ?? string.Empty;
            DeviceName = deviceName ?? string.Empty;
            Placement = placement ?? string.Empty;
            CalibratedAt = calibratedAt;
            IsCalibrated = isCalibrated;
            ExpectedSampleRate = expectedSampleRate;
            MinimumDuration = minimumDuration;
            SpeechFrameRmsThreshold = speechFrameRmsThreshold;
            MinimumSpeechFrameRatio = minimumSpeechFrameRatio;
            MinimumOverallRms = minimumOverallRms;
            MaximumClippedSampleRatio = maximumClippedSampleRatio;
            MinimumEstimatedSnrDb = minimumEstimatedSnrDb;
        }

        private static void ValidateRatio(double value, string parameterName)
        {
            if (double.IsNaN(value) || value < 0 || value > 1)
                throw new ArgumentOutOfRangeException(parameterName);
        }
    }

    public sealed class AudioQualityReport
    {
        private readonly AudioQualityIssue[] _issues;

        public AudioQualityStatus Status { get; }
        public IReadOnlyList<AudioQualityIssue> Issues => Array.AsReadOnly(_issues);
        public TimeSpan Duration { get; }
        public double OverallRms { get; }
        public double Peak { get; }
        public double ClippedSampleRatio { get; }
        public double SpeechFrameRatio { get; }
        public double EstimatedNoiseRms { get; }
        public double EstimatedSnrDb { get; }

        public AudioQualityReport(AudioQualityStatus status, IEnumerable<AudioQualityIssue> issues,
            TimeSpan duration, double overallRms, double peak, double clippedSampleRatio,
            double speechFrameRatio, double estimatedNoiseRms, double estimatedSnrDb)
        {
            Status = status;
            _issues = issues == null ? Array.Empty<AudioQualityIssue>() : new List<AudioQualityIssue>(issues).ToArray();
            Duration = duration;
            OverallRms = overallRms;
            Peak = peak;
            ClippedSampleRatio = clippedSampleRatio;
            SpeechFrameRatio = speechFrameRatio;
            EstimatedNoiseRms = estimatedNoiseRms;
            EstimatedSnrDb = estimatedSnrDb;
        }
    }

    public static class AudioQualityAnalyzer
    {
        private const int WaveHeaderSize = 44;

        public static AudioQualityReport Analyze(AudioClip clip, AudioQualityProfile profile,
            bool overlappingSpeakersDetected = false)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            var issues = new List<AudioQualityIssue>();
            if (overlappingSpeakersDetected)
                issues.Add(AudioQualityIssue.OverlappingSpeakers);

            if (clip.Channels != 1 || clip.BitsPerSample != 16 || clip.SampleRate <= 0)
            {
                issues.Add(AudioQualityIssue.UnsupportedAudioFormat);
                return CreateReport(AudioQualityStatus.UnsupportedFormat, issues, clip.Duration);
            }

            byte[] data = clip.CopyWaveData();
            int dataOffset = FindPcmData(data);
            if (dataOffset < 0 || dataOffset >= data.Length || data.Length - dataOffset < 2)
            {
                issues.Add(AudioQualityIssue.EmptyRecording);
                return CreateReport(AudioQualityStatus.Rejected, issues, clip.Duration);
            }

            int sampleCount = (data.Length - dataOffset) / 2;
            double sumSquares = 0;
            double peak = 0;
            int clippedSamples = 0;
            int samplesPerFrame = Math.Max(1, clip.SampleRate / 50);
            double frameSquares = 0;
            int samplesInFrame = 0;
            var frameRmsValues = new List<double>();

            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                int offset = dataOffset + sampleIndex * 2;
                short pcm = unchecked((short)(data[offset] | (data[offset + 1] << 8)));
                double normalized = pcm / 32768.0;
                double magnitude = Math.Abs(normalized);
                sumSquares += normalized * normalized;
                frameSquares += normalized * normalized;
                samplesInFrame++;
                if (magnitude > peak) peak = magnitude;
                if (magnitude >= 0.999969) clippedSamples++;

                if (samplesInFrame == samplesPerFrame)
                {
                    frameRmsValues.Add(Math.Sqrt(frameSquares / samplesInFrame));
                    frameSquares = 0;
                    samplesInFrame = 0;
                }
            }

            if (samplesInFrame > 0)
                frameRmsValues.Add(Math.Sqrt(frameSquares / samplesInFrame));

            double overallRms = Math.Sqrt(sumSquares / sampleCount);
            double clippedRatio = (double)clippedSamples / sampleCount;
            if (profile != null && clip.SampleRate != profile.ExpectedSampleRate)
            {
                issues.Add(AudioQualityIssue.UnsupportedAudioFormat);
                return new AudioQualityReport(AudioQualityStatus.UnsupportedFormat, issues, clip.Duration,
                    overallRms, peak, clippedRatio, 0, 0, 0);
            }

            int activeFrames = 0;
            double speechSquares = 0;
            List<double> sortedFrames = frameRmsValues.OrderBy(value => value).ToList();
            int noiseIndex = Math.Max(0, (int)Math.Floor(sortedFrames.Count * 0.2) - 1);
            double estimatedNoiseRms = sortedFrames.Count == 0 ? 0 : sortedFrames[noiseIndex];
            double speechThreshold = profile == null ? 0 : profile.SpeechFrameRmsThreshold;
            foreach (double frameRms in frameRmsValues)
            {
                if (frameRms < speechThreshold) continue;
                activeFrames++;
                speechSquares += frameRms * frameRms;
            }

            double speechRatio = frameRmsValues.Count == 0 ? 0 : (double)activeFrames / frameRmsValues.Count;
            double speechRms = activeFrames == 0 ? 0 : Math.Sqrt(speechSquares / activeFrames);
            double estimatedSnr = 20 * Math.Log10((speechRms + 1e-9) / (estimatedNoiseRms + 1e-9));

            if (profile == null || !profile.IsCalibrated)
            {
                issues.Add(AudioQualityIssue.ProfileNotCalibrated);
                return new AudioQualityReport(AudioQualityStatus.Uncalibrated, issues, clip.Duration,
                    overallRms, peak, clippedRatio, speechRatio, estimatedNoiseRms, estimatedSnr);
            }

            if (clip.Duration < profile.MinimumDuration)
                issues.Add(AudioQualityIssue.TooShort);
            if (overallRms < profile.MinimumOverallRms)
                issues.Add(AudioQualityIssue.LowInputLevel);
            if (speechRatio < profile.MinimumSpeechFrameRatio)
                issues.Add(AudioQualityIssue.NoSpeechDetected);
            if (clippedRatio > profile.MaximumClippedSampleRatio)
                issues.Add(AudioQualityIssue.Clipping);
            if (estimatedSnr < profile.MinimumEstimatedSnrDb)
                issues.Add(AudioQualityIssue.ExcessNoise);

            AudioQualityStatus status = issues.Count == 0 ? AudioQualityStatus.Usable : AudioQualityStatus.Rejected;
            return new AudioQualityReport(status, issues, clip.Duration, overallRms, peak, clippedRatio,
                speechRatio, estimatedNoiseRms, estimatedSnr);
        }

        private static AudioQualityReport CreateReport(AudioQualityStatus status,
            IEnumerable<AudioQualityIssue> issues, TimeSpan duration)
        {
            return new AudioQualityReport(status, issues, duration, 0, 0, 0, 0, 0, 0);
        }

        private static int FindPcmData(byte[] waveData)
        {
            if (waveData.Length < WaveHeaderSize || waveData[0] != 'R' || waveData[1] != 'I' ||
                waveData[2] != 'F' || waveData[3] != 'F')
                return -1;

            int offset = 12;
            while (offset + 8 <= waveData.Length)
            {
                bool isDataChunk = waveData[offset] == 'd' && waveData[offset + 1] == 'a' &&
                    waveData[offset + 2] == 't' && waveData[offset + 3] == 'a';
                int chunkSize = waveData[offset + 4] | (waveData[offset + 5] << 8) |
                    (waveData[offset + 6] << 16) | (waveData[offset + 7] << 24);
                if (isDataChunk) return offset + 8;
                if (chunkSize < 0 || offset + 8L + chunkSize > waveData.Length) return -1;
                offset += 8 + chunkSize + (chunkSize & 1);
            }

            return -1;
        }
    }
}

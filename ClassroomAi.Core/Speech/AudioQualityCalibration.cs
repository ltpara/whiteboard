using System;

namespace ClassroomAi.Core.Speech
{
    public static class AudioQualityCalibration
    {
        public static AudioQualityProfile CreateProfile(string deviceId, string deviceName, string placement,
            AudioClip ambientRecording, AudioClip spokenPhrase, DateTimeOffset? calibratedAt = null)
        {
            if (ambientRecording == null) throw new ArgumentNullException(nameof(ambientRecording));
            if (spokenPhrase == null) throw new ArgumentNullException(nameof(spokenPhrase));
            if (string.IsNullOrWhiteSpace(deviceId))
                throw new ArgumentException("A stable microphone identity is required.", nameof(deviceId));
            if (string.IsNullOrWhiteSpace(placement))
                throw new ArgumentException("The microphone placement must be recorded.", nameof(placement));
            if (ambientRecording.SampleRate != spokenPhrase.SampleRate ||
                ambientRecording.Channels != 1 || spokenPhrase.Channels != 1 ||
                ambientRecording.BitsPerSample != 16 || spokenPhrase.BitsPerSample != 16)
                throw new ArgumentException("Calibration recordings must use the same mono PCM16 sample format.");
            if (ambientRecording.Duration < TimeSpan.FromSeconds(1))
                throw new ArgumentException("Record at least one second of room ambience.", nameof(ambientRecording));
            if (spokenPhrase.Duration < TimeSpan.FromSeconds(2))
                throw new ArgumentException("Record at least two seconds of the calibration phrase.", nameof(spokenPhrase));

            AudioQualityReport ambience = AudioQualityAnalyzer.Analyze(ambientRecording, null);
            AudioQualityReport speech = AudioQualityAnalyzer.Analyze(spokenPhrase, null);
            if (ambience.ClippedSampleRatio > 0.003)
                throw new ArgumentException("The microphone input is clipped while recording room ambience.", nameof(ambientRecording));
            if (speech.Peak >= 0.999969)
                throw new ArgumentException("The calibration phrase is clipped. Reduce microphone gain and repeat calibration.", nameof(spokenPhrase));

            double noiseFloor = Math.Max(ambience.OverallRms, 0.00001);
            if (noiseFloor > 0.35)
                throw new ArgumentException("The room noise is too loud for a stable calibration. Reduce nearby noise and repeat.", nameof(ambientRecording));
            double speechLevel = speech.OverallRms;
            if (speechLevel < noiseFloor * 1.8)
                throw new ArgumentException("The spoken calibration phrase was not clearly above the room noise. Repeat it at normal classroom volume.", nameof(spokenPhrase));
            double observedSnr = 20 * Math.Log10(speechLevel / noiseFloor);
            double minimumSnr = Math.Max(4, Math.Min(18, observedSnr - 6));
            double speechFrameThreshold = Math.Max(noiseFloor * 1.8, speechLevel * 0.12);
            double minimumOverallRms = Math.Max(noiseFloor * 2.0, speechLevel * 0.18);

            return new AudioQualityProfile(deviceId, deviceName, placement, calibratedAt ?? DateTimeOffset.UtcNow,
                true, spokenPhrase.SampleRate, TimeSpan.FromSeconds(0.6), Math.Min(0.95, speechFrameThreshold), 0.10,
                Math.Min(0.95, minimumOverallRms), 0.003, minimumSnr);
        }
    }
}

using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ClassroomAi.Windows
{
    public sealed class FileAudioQualityProfileStore : IAudioQualityProfileStore
    {
        private readonly string _filePath;
        private readonly object _gate = new object();

        public FileAudioQualityProfileStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("An explicit audio profile path is required.", nameof(filePath));
            _filePath = Path.GetFullPath(filePath);
        }

        public IReadOnlyList<AudioQualityProfile> LoadProfiles()
        {
            lock (_gate)
            {
                if (!File.Exists(_filePath)) return Array.Empty<AudioQualityProfile>();
                using (FileStream stream = File.OpenRead(_filePath))
                {
                    AudioQualityProfileData[] data = JsonSerializer.Deserialize<AudioQualityProfileData[]>(stream)
                        ?? Array.Empty<AudioQualityProfileData>();
                    return Array.AsReadOnly(data.Where(item => item != null).Select(item => item.ToProfile()).ToArray());
                }
            }
        }

        public void SaveProfile(AudioQualityProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (!profile.IsCalibrated)
                throw new ArgumentException("Only completed microphone calibration profiles can be stored.", nameof(profile));

            lock (_gate)
            {
                string directory = Path.GetDirectoryName(_filePath);
                Directory.CreateDirectory(directory);
                AudioQualityProfile[] existing;
                try
                {
                    existing = LoadProfiles().Where(item =>
                        !string.Equals(item.DeviceId, profile.DeviceId, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(item.Placement, profile.Placement, StringComparison.OrdinalIgnoreCase)).ToArray();
                }
                catch (JsonException)
                {
                    existing = Array.Empty<AudioQualityProfile>();
                }
                var output = existing.Select(AudioQualityProfileData.FromProfile)
                    .Concat(new[] { AudioQualityProfileData.FromProfile(profile) }).ToArray();
                string temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (FileStream stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        JsonSerializer.Serialize(stream, output, new JsonSerializerOptions { WriteIndented = true });
                    if (File.Exists(_filePath))
                        File.Replace(temporaryPath, _filePath, null);
                    else
                        File.Move(temporaryPath, _filePath);
                }
                finally
                {
                    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                }
            }
        }

        private sealed class AudioQualityProfileData
        {
            public string DeviceId { get; set; }
            public string DeviceName { get; set; }
            public string Placement { get; set; }
            public DateTimeOffset CalibratedAt { get; set; }
            public bool IsCalibrated { get; set; }
            public int ExpectedSampleRate { get; set; }
            public TimeSpan MinimumDuration { get; set; }
            public double SpeechFrameRmsThreshold { get; set; }
            public double MinimumSpeechFrameRatio { get; set; }
            public double MinimumOverallRms { get; set; }
            public double MaximumClippedSampleRatio { get; set; }
            public double MinimumEstimatedSnrDb { get; set; }

            public AudioQualityProfile ToProfile()
            {
                return new AudioQualityProfile(DeviceId, DeviceName, Placement, CalibratedAt, IsCalibrated,
                    ExpectedSampleRate, MinimumDuration, SpeechFrameRmsThreshold, MinimumSpeechFrameRatio,
                    MinimumOverallRms, MaximumClippedSampleRatio, MinimumEstimatedSnrDb);
            }

            public static AudioQualityProfileData FromProfile(AudioQualityProfile profile)
            {
                return new AudioQualityProfileData
                {
                    DeviceId = profile.DeviceId,
                    DeviceName = profile.DeviceName,
                    Placement = profile.Placement,
                    CalibratedAt = profile.CalibratedAt,
                    IsCalibrated = profile.IsCalibrated,
                    ExpectedSampleRate = profile.ExpectedSampleRate,
                    MinimumDuration = profile.MinimumDuration,
                    SpeechFrameRmsThreshold = profile.SpeechFrameRmsThreshold,
                    MinimumSpeechFrameRatio = profile.MinimumSpeechFrameRatio,
                    MinimumOverallRms = profile.MinimumOverallRms,
                    MaximumClippedSampleRatio = profile.MaximumClippedSampleRatio,
                    MinimumEstimatedSnrDb = profile.MinimumEstimatedSnrDb
                };
            }
        }
    }
}

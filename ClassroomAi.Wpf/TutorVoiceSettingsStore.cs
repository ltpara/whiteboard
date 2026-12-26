using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ClassroomAi.Wpf
{
    public sealed class TutorVoicePreset
    {
        public int SpeakerId { get; }
        public string Name { get; }
        public string Description { get; }

        public TutorVoicePreset(int speakerId, string name, string description)
        {
            SpeakerId = speakerId;
            Name = name;
            Description = description;
        }

        public override string ToString() => $"{Name} · {Description}";
    }

    public sealed class TutorVoiceSettings
    {
        public int SpeakerId { get; }
        public int ChineseSpeakerId { get; }
        public float Speed { get; }
        public float SilenceScale { get; }

        public TutorVoiceSettings(int speakerId, float speed, int chineseSpeakerId = 4)
            : this(speakerId, speed, chineseSpeakerId, 0.6f)
        {
        }

        public TutorVoiceSettings(int speakerId, float speed, int chineseSpeakerId, float silenceScale)
        {
            SpeakerId = Math.Max(0, speakerId);
            ChineseSpeakerId = chineseSpeakerId >= 0 && chineseSpeakerId <= 102 ? chineseSpeakerId : 4;
            Speed = float.IsNaN(speed) || float.IsInfinity(speed)
                ? 0.95f
                : Math.Max(0.70f, Math.Min(1.30f, speed));
            SilenceScale = float.IsNaN(silenceScale) || float.IsInfinity(silenceScale)
                ? 0.6f : Math.Max(0.25f, Math.Min(1.0f, silenceScale));
        }
    }

    public sealed class TutorVoiceSettingsStore
    {
        // Kokoro v1.0 multi-lang official English speaker IDs (verified against model.int8.onnx metadata).
        // Default accent is British (Emma) so the Kokoro GB lexicon, the bundled British IPA dictionary
        // (DJ phonetic) and the pronunciation scorer reference stay on the same accent.
        public static readonly TutorVoicePreset[] KokoroPresets =
        {
            new TutorVoicePreset(21, "Emma",    "清晰优雅英音女声（推荐 · 与词典音标一致）"),
            new TutorVoicePreset(3,  "Heart",   "温暖自然美音女声"),
            new TutorVoicePreset(2,  "Bella",   "活泼亲切美音女声"),
            new TutorVoicePreset(9,  "Sarah",   "温柔平稳美音女声"),
            new TutorVoicePreset(16, "Michael", "自然清晰美音男声"),
            new TutorVoicePreset(26, "George",  "沉稳标准英音男声")
        };

        // Kokoro v1.1-zh native Mandarin speaker IDs (verified by F0 pitch analysis on TTS\zh\model.int8.onnx).
        // Females: 212–253 Hz; Males: 107–121 Hz.
        public static readonly TutorVoicePreset[] KokoroV11ChinesePresets =
        {
            new TutorVoicePreset(4,  "知夏", "温润标准女声（推荐）"),
            new TutorVoicePreset(3,  "晴岚", "清亮亲切女声"),
            new TutorVoicePreset(5,  "若曦", "柔和清晰女声"),
            new TutorVoicePreset(6,  "语桐", "自然大方女声"),
            new TutorVoicePreset(58, "明远", "沉稳磁性男声"),
            new TutorVoicePreset(59, "子谦", "标准播音男声"),
            new TutorVoicePreset(60, "博涛", "低沉厚实男声"),
            new TutorVoicePreset(61, "景行", "清朗自然男声")
        };

        // Fallback: Kokoro v1.0 multi-lang Chinese speaker IDs (used only when dedicated TTS\zh is absent).
        // Note: speaker 51 (zm_yunxia) has median F0 ~289 Hz (child/female timbre) despite its "zm_" prefix.
        public static readonly TutorVoicePreset[] KokoroChinesePresets =
        {
            new TutorVoicePreset(47, "晓晓", "清晰标准女声（推荐）"),
            new TutorVoicePreset(45, "晓北", "亲切自然女声"),
            new TutorVoicePreset(46, "晓妮", "温柔平稳女声"),
            new TutorVoicePreset(48, "晓伊", "清脆少女声"),
            new TutorVoicePreset(51, "云夏", "软萌童声（偏女声）"),
            new TutorVoicePreset(49, "云健", "沉稳低音男声"),
            new TutorVoicePreset(52, "云扬", "标准播音男声"),
            new TutorVoicePreset(50, "云希", "年轻青年男声")
        };

        private readonly string _filePath;
        private readonly object _gate = new object();
        private TutorVoiceSettings _cached;
        private float? _temporarySpeedOverride;

        public TutorVoiceSettingsStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("A voice settings file path is required.", nameof(filePath));
            _filePath = Path.GetFullPath(filePath);
        }

        public void SetTemporarySpeedOverride(float? speed)
        {
            lock (_gate)
            {
                _temporarySpeedOverride = speed.HasValue
                    ? Math.Max(0.65f, Math.Min(1.40f, speed.Value))
                    : (float?)null;
            }
        }

        public float GetEffectiveSpeed()
        {
            lock (_gate)
            {
                if (_temporarySpeedOverride.HasValue)
                    return _temporarySpeedOverride.Value;
            }
            return Load().Speed;
        }

        public TutorVoiceSettings Load()
        {
            lock (_gate)
            {
                if (_cached != null) return _cached;
                _cached = ReadFromDisk();
                return _cached;
            }
        }

        public void Save(TutorVoiceSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            lock (_gate)
            {
                string directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var data = new VoiceSettingsFile
                {
                    SpeakerId = settings.SpeakerId,
                    ChineseSpeakerId = settings.ChineseSpeakerId,
                    Speed = settings.Speed,
                    SilenceScale = settings.SilenceScale
                };
                string temporaryPath = _filePath + ".tmp." + Guid.NewGuid().ToString("N");
                try
                {
                    string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(temporaryPath, json, new UTF8Encoding(false));
                    if (File.Exists(_filePath))
                        File.Replace(temporaryPath, _filePath, null);
                    else
                        File.Move(temporaryPath, _filePath);
                }
                finally
                {
                    if (File.Exists(temporaryPath))
                    {
                        try { File.Delete(temporaryPath); }
                        catch { }
                    }
                }

                _cached = settings;
            }
        }

        private TutorVoiceSettings ReadFromDisk()
        {
            if (File.Exists(_filePath))
            {
                try
                {
                    string json = File.ReadAllText(_filePath, Encoding.UTF8);
                    VoiceSettingsFile data = JsonSerializer.Deserialize<VoiceSettingsFile>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (data != null)
                        return new TutorVoiceSettings(data.SpeakerId, data.Speed, data.ChineseSpeakerId, data.SilenceScale);
                }
                catch (Exception ex)
                {
                    ClassroomAiLog.Error("Failed to read tutor voice settings.", ex);
                }
            }

            // Default: Kokoro v1.0 bf_emma British voice (speakerId=21) so TTS accent matches the
            // bundled British IPA dictionary, + Kokoro v1.1-zh zf_002 (chineseSpeakerId=4) at 0.95x.
            return new TutorVoiceSettings(speakerId: 21, speed: 0.95f, chineseSpeakerId: 4);
        }

        private sealed class VoiceSettingsFile
        {
            public int SpeakerId { get; set; } = 21;
            public int ChineseSpeakerId { get; set; } = 4;
            public float SilenceScale { get; set; } = 0.6f;
            public float Speed { get; set; } = 0.95f;
        }
    }
}

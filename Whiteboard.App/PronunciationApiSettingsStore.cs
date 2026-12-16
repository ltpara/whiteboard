using ClassroomAi.Core.Feedback;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Whiteboard.App
{
    internal sealed class PronunciationApiSettingsStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Whiteboard.ClassroomAi.PronunciationApi.v1");
        private readonly string _filePath;
        private readonly object _gate = new object();
        private AzurePronunciationOptions _cached;

        public event EventHandler SettingsChanged;

        public PronunciationApiSettingsStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("A settings file path is required.", nameof(filePath));
            _filePath = Path.GetFullPath(filePath);
        }

        public AzurePronunciationOptions Load()
        {
            lock (_gate)
            {
                if (_cached != null) return _cached;
                _cached = ReadFromDiskOrEnvironment();
                return _cached;
            }
        }

        public void Save(AzurePronunciationOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            lock (_gate)
            {
                string directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var data = new SettingsFileData
                {
                    Enabled = options.Enabled,
                    Region = options.Region,
                    Language = options.Language,
                    TimeoutSeconds = (int)Math.Max(3, Math.Min(60, Math.Round(options.Timeout.TotalSeconds))),
                    ProtectedSubscriptionKey = ProtectSecret(options.SubscriptionKey)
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

                _cached = options;
            }

            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        private AzurePronunciationOptions ReadFromDiskOrEnvironment()
        {
            if (File.Exists(_filePath))
            {
                try
                {
                    string json = File.ReadAllText(_filePath, Encoding.UTF8);
                    SettingsFileData data = JsonSerializer.Deserialize<SettingsFileData>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (data != null)
                    {
                        string key = UnprotectSecret(data.ProtectedSubscriptionKey);
                        string region = string.IsNullOrWhiteSpace(data.Region)
                            ? AzurePronunciationOptions.DefaultRegion
                            : data.Region;
                        string language = string.IsNullOrWhiteSpace(data.Language)
                            ? AzurePronunciationOptions.DefaultLanguage
                            : data.Language;
                        int timeoutSeconds = data.TimeoutSeconds >= 3 && data.TimeoutSeconds <= 60
                            ? data.TimeoutSeconds
                            : 15;
                        return new AzurePronunciationOptions(
                            data.Enabled,
                            region,
                            key,
                            language,
                            TimeSpan.FromSeconds(timeoutSeconds));
                    }
                }
                catch (Exception ex)
                {
                    ApplicationLog.Error("Failed to read Azure pronunciation API settings.", ex);
                }
            }

            string envKey = Environment.GetEnvironmentVariable("WHITEBOARD_AZURE_SPEECH_KEY");
            string envRegion = Environment.GetEnvironmentVariable("WHITEBOARD_AZURE_SPEECH_REGION");
            bool hasEnvKey = !string.IsNullOrWhiteSpace(envKey);
            return new AzurePronunciationOptions(
                enabled: hasEnvKey,
                region: string.IsNullOrWhiteSpace(envRegion) ? AzurePronunciationOptions.DefaultRegion : envRegion,
                subscriptionKey: envKey ?? string.Empty);
        }

        private static string ProtectSecret(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return string.Empty;
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] protectedBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }

        private static string UnprotectSecret(string protectedBase64)
        {
            if (string.IsNullOrWhiteSpace(protectedBase64)) return string.Empty;
            try
            {
                byte[] protectedBytes = Convert.FromBase64String(protectedBase64);
                byte[] plainBytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return string.Empty;
            }
        }

        private sealed class SettingsFileData
        {
            public bool Enabled { get; set; }
            public string Region { get; set; }
            public string Language { get; set; } = AzurePronunciationOptions.DefaultLanguage;
            public int TimeoutSeconds { get; set; } = 15;
            public string ProtectedSubscriptionKey { get; set; }
        }
    }
}

using ClassroomAi.Core.Translation;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Whiteboard.App
{
    internal sealed class TranslationApiSettingsStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Whiteboard.ClassroomAi.TranslationApi.v1");
        private readonly string _filePath;
        private readonly object _gate = new object();
        private OpenAiCompatibleTranslationOptions _cached;
        private bool _useDedicatedHunyuanTranslator;

        public event EventHandler SettingsChanged;

        public TranslationApiSettingsStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("A settings file path is required.", nameof(filePath));
            _filePath = Path.GetFullPath(filePath);
        }

        public bool UseDedicatedHunyuanTranslator
        {
            get
            {
                lock (_gate)
                {
                    if (_cached == null)
                        _cached = ReadFromDiskOrEnvironment();
                    return _useDedicatedHunyuanTranslator;
                }
            }
        }

        public OpenAiCompatibleTranslationOptions Load()
        {
            lock (_gate)
            {
                if (_cached != null) return _cached;
                _cached = ReadFromDiskOrEnvironment();
                return _cached;
            }
        }

        public void Save(OpenAiCompatibleTranslationOptions options, bool? useDedicatedHunyuanTranslator = null)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            lock (_gate)
            {
                if (_cached == null)
                    _cached = ReadFromDiskOrEnvironment();

                bool effectiveUseHunyuan = useDedicatedHunyuanTranslator ?? _useDedicatedHunyuanTranslator;
                string directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var data = new SettingsFileData
                {
                    Enabled = options.Enabled,
                    BaseUrl = options.BaseUrl,
                    Model = options.Model,
                    TimeoutSeconds = (int)Math.Max(3, Math.Min(120, Math.Round(options.Timeout.TotalSeconds))),
                    ProtectedApiKey = ProtectSecret(options.ApiKey),
                    UseDedicatedHunyuanTranslator = effectiveUseHunyuan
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
                _useDedicatedHunyuanTranslator = effectiveUseHunyuan;
            }

            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        private OpenAiCompatibleTranslationOptions ReadFromDiskOrEnvironment()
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
                        _useDedicatedHunyuanTranslator = data.UseDedicatedHunyuanTranslator;
                        string apiKey = UnprotectSecret(data.ProtectedApiKey);
                        string baseUrl = string.IsNullOrWhiteSpace(data.BaseUrl)
                            ? OpenAiCompatibleTranslationOptions.DefaultBaseUrl
                            : data.BaseUrl;
                        string model = string.IsNullOrWhiteSpace(data.Model)
                            ? OpenAiCompatibleTranslationOptions.DefaultModel
                            : data.Model;
                        int timeoutSeconds = data.TimeoutSeconds >= 3 && data.TimeoutSeconds <= 120
                            ? data.TimeoutSeconds
                            : 15;
                        return new OpenAiCompatibleTranslationOptions(
                            data.Enabled,
                            baseUrl,
                            apiKey,
                            model,
                            TimeSpan.FromSeconds(timeoutSeconds));
                    }
                }
                catch (Exception ex)
                {
                    ApplicationLog.Error("Failed to read online translation API settings.", ex);
                }
            }

            string envKey = Environment.GetEnvironmentVariable("WHITEBOARD_TRANSLATION_API_KEY");
            if (string.IsNullOrWhiteSpace(envKey))
                envKey = Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY");
            string envUrl = Environment.GetEnvironmentVariable("WHITEBOARD_TRANSLATION_API_BASE_URL");
            string envModel = Environment.GetEnvironmentVariable("WHITEBOARD_TRANSLATION_API_MODEL");

            bool hasEnvKey = !string.IsNullOrWhiteSpace(envKey);
            return new OpenAiCompatibleTranslationOptions(
                enabled: hasEnvKey,
                baseUrl: string.IsNullOrWhiteSpace(envUrl) ? OpenAiCompatibleTranslationOptions.DefaultBaseUrl : envUrl,
                apiKey: envKey ?? string.Empty,
                model: string.IsNullOrWhiteSpace(envModel) ? OpenAiCompatibleTranslationOptions.DefaultModel : envModel);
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
            public string BaseUrl { get; set; }
            public string Model { get; set; }
            public int TimeoutSeconds { get; set; } = 15;
            public string ProtectedApiKey { get; set; }
            public bool UseDedicatedHunyuanTranslator { get; set; }
        }
    }
}

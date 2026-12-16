using System;

namespace ClassroomAi.Core.Translation
{
    /// <summary>
    /// Configuration for an OpenAI-compatible Chat Completions translation backend (such as DeepSeek API).
    /// </summary>
    public sealed class OpenAiCompatibleTranslationOptions
    {
        public const string DefaultBaseUrl = "https://api.deepseek.com/v1";
        public const string DefaultModel = "deepseek-chat";

        public bool Enabled { get; }
        public string BaseUrl { get; }
        public string ApiKey { get; }
        public string Model { get; }
        public TimeSpan Timeout { get; }

        public bool IsConfigured =>
            Enabled &&
            !string.IsNullOrWhiteSpace(BaseUrl) &&
            !string.IsNullOrWhiteSpace(ApiKey) &&
            !string.IsNullOrWhiteSpace(Model);

        public OpenAiCompatibleTranslationOptions(
            bool enabled,
            string baseUrl,
            string apiKey,
            string model,
            TimeSpan? timeout = null)
        {
            Enabled = enabled;
            BaseUrl = (baseUrl ?? string.Empty).Trim();
            ApiKey = (apiKey ?? string.Empty).Trim();
            Model = (model ?? string.Empty).Trim();
            TimeSpan resolvedTimeout = timeout ?? TimeSpan.FromSeconds(15);
            if (resolvedTimeout <= TimeSpan.Zero || resolvedTimeout > TimeSpan.FromMinutes(2))
                throw new ArgumentOutOfRangeException(nameof(timeout));
            Timeout = resolvedTimeout;
        }

        public Uri ResolveChatCompletionsUri()
        {
            if (string.IsNullOrWhiteSpace(BaseUrl))
                throw new InvalidOperationException("Translation API Base URL is empty.");

            string normalized = BaseUrl.TrimEnd('/');
            if (!normalized.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                if (normalized.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
                    normalized += "/chat/completions";
                else
                    normalized += "/v1/chat/completions";
            }

            if (!Uri.TryCreate(normalized, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
                throw new InvalidOperationException("Translation API Base URL must be a valid HTTP or HTTPS URL.");

            return uri;
        }
    }
}

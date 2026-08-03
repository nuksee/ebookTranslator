using System;

namespace EpubTranslator.Core.Translation
{
    /// <summary>Configuration for <see cref="GeminiTranslator"/>.</summary>
    public sealed class GeminiTranslatorOptions
    {
        /// <summary>Google AI Studio API key. Required.</summary>
        public string ApiKey { get; set; } = string.Empty;

        /// <summary>
        /// Model id. Quality-wise any "flash" model translates well, but on the
        /// free tier only the "flash-lite" line carries a requests-per-day quota
        /// large enough to finish a book — the full "flash" models allow a
        /// couple of dozen requests per day, which is a chapter at best.
        /// </summary>
        public string Model { get; set; } = "gemini-3.5-flash-lite";

        /// <summary>Base URL of the Generative Language API.</summary>
        public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";

        /// <summary>How many times to retry a request after a 429/5xx before giving up.</summary>
        public int MaxRetries { get; set; } = 5;

        /// <summary>Base delay for exponential backoff between retries.</summary>
        public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Upper bound on any single backoff wait.</summary>
        public TimeSpan RetryMaxDelay { get; set; } = TimeSpan.FromMinutes(2);
    }
}

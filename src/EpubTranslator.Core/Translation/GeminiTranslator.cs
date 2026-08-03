using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using EpubTranslator.Core.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EpubTranslator.Core.Translation
{
    /// <summary>
    /// <see cref="ITranslator"/> backed by Google's Generative Language API
    /// (Gemini). Uses structured output (a JSON array response schema) so the
    /// batch of fragments comes back as an ordered array, then throttles and
    /// retries to stay inside the free tier's limits.
    /// </summary>
    public sealed class GeminiTranslator : ITranslator
    {
        private static readonly JsonSerializerOptions ReadJson = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _http;
        private readonly IRateLimiter _rateLimiter;
        private readonly GeminiTranslatorOptions _options;
        private readonly ILogger<GeminiTranslator> _logger;

        public GeminiTranslator(
            HttpClient http,
            IRateLimiter rateLimiter,
            GeminiTranslatorOptions options,
            ILogger<GeminiTranslator>? logger = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
            _options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                throw new ArgumentException("A Gemini API key is required.", nameof(options));
            }

            _logger = logger ?? NullLogger<GeminiTranslator>.Instance;
        }

        public string Name => _options.Model;

        public async Task<IReadOnlyList<string>> TranslateBatchAsync(
            IReadOnlyList<string> texts,
            string targetLanguage,
            string? sourceLanguage,
            CancellationToken cancellationToken)
        {
            if (texts == null) throw new ArgumentNullException(nameof(texts));
            if (texts.Count == 0) return Array.Empty<string>();
            if (string.IsNullOrWhiteSpace(targetLanguage))
            {
                throw new ArgumentException("A target language is required.", nameof(targetLanguage));
            }

            var payload = BuildRequestBody(texts, targetLanguage, sourceLanguage);
            var body = JsonSerializer.Serialize(payload);

            var responseText = await SendWithRetryAsync(body, cancellationToken).ConfigureAwait(false);
            var translations = ParseTranslations(responseText, texts.Count);
            return translations;
        }

        private object BuildRequestBody(
            IReadOnlyList<string> texts,
            string targetLanguage,
            string? sourceLanguage)
        {
            var sourceClause = string.IsNullOrWhiteSpace(sourceLanguage)
                ? "Automatically detect the source language."
                : $"The source language is {sourceLanguage}.";

            var instruction =
                "You are a professional literary translator. " +
                $"Translate text into {targetLanguage}. " + sourceClause + " " +
                "You receive a JSON array of text fragments taken, in reading order, " +
                "from a book. Translate each fragment faithfully, preserving tone, " +
                "meaning, names, numbers, and punctuation. Keep any HTML-like tags or " +
                "placeholders exactly as they appear. Do not merge, split, reorder, add, " +
                "or drop fragments. Return a JSON array of the translated fragments with " +
                "exactly the same length and order as the input. If a fragment is a proper " +
                "noun, code, or should not be translated, return it unchanged.";

            // Fragments are passed as a JSON array so the model sees explicit boundaries.
            var inputArray = JsonSerializer.Serialize(texts);

            return new
            {
                systemInstruction = new
                {
                    parts = new[] { new { text = instruction } }
                },
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[]
                        {
                            new { text = "Translate this JSON array of fragments:\n" + inputArray }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.2,
                    responseMimeType = "application/json",
                    responseSchema = new
                    {
                        type = "ARRAY",
                        items = new { type = "STRING" }
                    }
                }
            };
        }

        private async Task<string> SendWithRetryAsync(string body, CancellationToken cancellationToken)
        {
            var url = $"{_options.BaseUrl.TrimEnd('/')}/models/{_options.Model}:generateContent";
            Exception? lastError = null;

            for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await _rateLimiter.AcquireAsync(cancellationToken).ConfigureAwait(false);

                using (var request = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    // Key travels in a header rather than the query string so it
                    // never leaks into logs or proxy access records.
                    request.Headers.Add("x-goog-api-key", _options.ApiKey);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");

                    HttpResponseMessage response;
                    try
                    {
                        response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                    }
                    catch (HttpRequestException ex)
                    {
                        lastError = ex;
                        await BackoffAsync(attempt, null, cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    using (response)
                    {
                        var content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (response.IsSuccessStatusCode)
                        {
                            return content;
                        }

                        if (IsRetryable(response.StatusCode) && attempt < _options.MaxRetries)
                        {
                            _logger.LogWarning(
                                "Gemini returned {Status}; retry {Attempt}/{Max}. {Reason}",
                                (int)response.StatusCode, attempt + 1, _options.MaxRetries, Truncate(content));
                            lastError = new TranslationException(
                                $"HTTP {(int)response.StatusCode}: {Truncate(content)}");
                            await BackoffAsync(attempt, response, cancellationToken).ConfigureAwait(false);
                            continue;
                        }

                        throw new TranslationException(
                            $"Gemini request failed: HTTP {(int)response.StatusCode} {response.StatusCode}. {Truncate(content)}");
                    }
                }
            }

            throw new TranslationException(
                "Gemini request failed after all retries.", lastError ?? new Exception("unknown"));
        }

        private static bool IsRetryable(HttpStatusCode status)
        {
            return status == HttpStatusCode.TooManyRequests // 429 (quota / rate limit)
                || (int)status >= 500;                      // transient server errors
        }

        private async Task BackoffAsync(int attempt, HttpResponseMessage? response, CancellationToken cancellationToken)
        {
            // Honour a server-provided Retry-After when present, otherwise use
            // capped exponential backoff.
            TimeSpan delay;
            if (response?.Headers.RetryAfter?.Delta is TimeSpan serverDelay && serverDelay > TimeSpan.Zero)
            {
                delay = serverDelay;
            }
            else
            {
                var factor = Math.Pow(2, attempt);
                var seconds = _options.RetryBaseDelay.TotalSeconds * factor;
                delay = TimeSpan.FromSeconds(seconds);
            }

            if (delay > _options.RetryMaxDelay)
            {
                delay = _options.RetryMaxDelay;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }

        private static IReadOnlyList<string> ParseTranslations(string responseJson, int expectedCount)
        {
            GeminiResponse? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<GeminiResponse>(responseJson, ReadJson);
            }
            catch (JsonException ex)
            {
                throw new TranslationException("Could not parse Gemini response envelope.", ex);
            }

            var candidate = parsed?.Candidates != null && parsed.Candidates.Count > 0
                ? parsed.Candidates[0]
                : null;

            if (candidate?.Content?.Parts == null || candidate.Content.Parts.Count == 0)
            {
                var reason = candidate?.FinishReason ?? parsed?.PromptFeedback?.BlockReason ?? "no content";
                throw new TranslationException($"Gemini returned no translatable content (reason: {reason}).");
            }

            // Structured output packs the JSON array into the part text.
            var arrayText = candidate.Content.Parts[0].Text ?? string.Empty;

            string[]? items;
            try
            {
                items = JsonSerializer.Deserialize<string[]>(arrayText, ReadJson);
            }
            catch (JsonException ex)
            {
                throw new TranslationException("Gemini did not return a JSON array of translations.", ex);
            }

            if (items == null)
            {
                throw new TranslationException("Gemini returned a null translation array.");
            }

            if (items.Length != expectedCount)
            {
                // The caller (translation service) catches this and retries with
                // a smaller batch, which almost always resolves the mismatch.
                throw new TranslationCountMismatchException(expectedCount, items.Length);
            }

            return items;
        }

        private static string Truncate(string s)
        {
            const int max = 500;
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        // ---- Response DTOs (subset of the Gemini generateContent schema) ----

        private sealed class GeminiResponse
        {
            [JsonPropertyName("candidates")]
            public List<Candidate>? Candidates { get; set; }

            [JsonPropertyName("promptFeedback")]
            public PromptFeedback? PromptFeedback { get; set; }
        }

        private sealed class Candidate
        {
            [JsonPropertyName("content")]
            public Content? Content { get; set; }

            [JsonPropertyName("finishReason")]
            public string? FinishReason { get; set; }
        }

        private sealed class Content
        {
            [JsonPropertyName("parts")]
            public List<Part>? Parts { get; set; }
        }

        private sealed class Part
        {
            [JsonPropertyName("text")]
            public string? Text { get; set; }
        }

        private sealed class PromptFeedback
        {
            [JsonPropertyName("blockReason")]
            public string? BlockReason { get; set; }
        }
    }
}

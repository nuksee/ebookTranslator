using System;
using System.Security.Cryptography;
using System.Text;

namespace EpubTranslator.Core.Caching
{
    /// <summary>
    /// Builds stable cache keys from the inputs that determine a translation:
    /// the model, the target language, the (optional) source language, and the
    /// exact source fragment. Changing any of these produces a different key,
    /// so switching model or target language does not collide with prior runs.
    /// </summary>
    public static class TranslationCacheKey
    {
        public static string Compute(string model, string targetLanguage, string? sourceLanguage, string text)
        {
            var canonical = string.Join(
                "␞", // record separator, will not occur in normal text
                model ?? string.Empty,
                targetLanguage ?? string.Empty,
                sourceLanguage ?? "auto",
                text ?? string.Empty);

            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
                return Convert.ToHexString(bytes);
            }
        }
    }
}

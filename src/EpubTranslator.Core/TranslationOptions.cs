using System;

namespace EpubTranslator.Core
{
    /// <summary>Settings controlling a single ePub translation run.</summary>
    public sealed class TranslationOptions
    {
        /// <summary>Target language name or code (e.g. "French", "fr"). Required.</summary>
        public string TargetLanguage { get; set; } = string.Empty;

        /// <summary>Source language, or null to auto-detect (the default).</summary>
        public string? SourceLanguage { get; set; }

        /// <summary>Path to the resumable checkpoint/cache file. Required.</summary>
        public string CachePath { get; set; } = string.Empty;

        /// <summary>
        /// Working directory for extraction. If null, a unique temp directory
        /// is created and removed afterwards.
        /// </summary>
        public string? WorkDirectory { get; set; }

        /// <summary>Maximum characters of source text per backend request.</summary>
        public int MaxCharsPerBatch { get; set; } = 4000;

        /// <summary>Maximum fragments per backend request.</summary>
        public int MaxItemsPerBatch { get; set; } = 80;

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(TargetLanguage))
                throw new ArgumentException("TargetLanguage is required.");
            if (string.IsNullOrWhiteSpace(CachePath))
                throw new ArgumentException("CachePath is required.");
            if (MaxCharsPerBatch <= 0)
                throw new ArgumentOutOfRangeException(nameof(MaxCharsPerBatch));
            if (MaxItemsPerBatch <= 0)
                throw new ArgumentOutOfRangeException(nameof(MaxItemsPerBatch));
        }
    }
}

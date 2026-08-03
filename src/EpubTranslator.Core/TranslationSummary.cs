namespace EpubTranslator.Core
{
    /// <summary>Totals describing a completed run.</summary>
    public sealed class TranslationSummary
    {
        public TranslationSummary(
            int documents,
            int totalSegments,
            int translatedByBackend,
            int servedFromCache,
            int keptUntranslated)
        {
            Documents = documents;
            TotalSegments = totalSegments;
            TranslatedByBackend = translatedByBackend;
            ServedFromCache = servedFromCache;
            KeptUntranslated = keptUntranslated;
        }

        public int Documents { get; }
        public int TotalSegments { get; }
        public int TranslatedByBackend { get; }
        public int ServedFromCache { get; }

        /// <summary>Fragments the backend could not translate and were left as-is.</summary>
        public int KeptUntranslated { get; }
    }
}

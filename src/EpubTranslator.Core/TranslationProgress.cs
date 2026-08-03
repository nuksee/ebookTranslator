namespace EpubTranslator.Core
{
    /// <summary>A progress snapshot emitted as a run proceeds.</summary>
    public sealed class TranslationProgress
    {
        public TranslationProgress(
            int currentDocument,
            int totalDocuments,
            string documentName,
            int newlyTranslated,
            int fromCache,
            int documentSegments)
        {
            CurrentDocument = currentDocument;
            TotalDocuments = totalDocuments;
            DocumentName = documentName;
            NewlyTranslated = newlyTranslated;
            FromCache = fromCache;
            DocumentSegments = documentSegments;
        }

        /// <summary>1-based index of the document being processed.</summary>
        public int CurrentDocument { get; }

        public int TotalDocuments { get; }

        public string DocumentName { get; }

        /// <summary>Fragments translated via the backend so far in this document.</summary>
        public int NewlyTranslated { get; }

        /// <summary>Fragments served from the cache in this document.</summary>
        public int FromCache { get; }

        /// <summary>Total translatable fragments in this document.</summary>
        public int DocumentSegments { get; }
    }
}

namespace EpubTranslator.Core.Translation
{
    /// <summary>
    /// Raised when the backend returns a different number of translations than
    /// fragments it was given. This is recoverable: the caller can retry with a
    /// smaller batch, which reliably resolves it. Distinct from a plain
    /// <see cref="TranslationException"/> (e.g. quota exhaustion), which is not
    /// recoverable by splitting and should abort the run so it can be resumed.
    /// </summary>
    public sealed class TranslationCountMismatchException : TranslationException
    {
        public TranslationCountMismatchException(int expected, int actual)
            : base($"Backend returned {actual} translations for {expected} fragments.")
        {
            Expected = expected;
            Actual = actual;
        }

        public int Expected { get; }

        public int Actual { get; }
    }
}

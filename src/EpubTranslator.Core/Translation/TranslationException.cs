using System;

namespace EpubTranslator.Core.Translation
{
    /// <summary>Raised when a translation backend fails irrecoverably.</summary>
    public class TranslationException : Exception
    {
        public TranslationException(string message) : base(message)
        {
        }

        public TranslationException(string message, Exception inner) : base(message, inner)
        {
        }
    }
}

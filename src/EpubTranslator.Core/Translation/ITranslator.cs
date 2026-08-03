using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace EpubTranslator.Core.Translation
{
    /// <summary>
    /// Abstraction over a machine-translation backend.
    ///
    /// Implementations translate a batch of independent text fragments in a
    /// single call. Batching keeps request counts (and therefore free-tier
    /// quota usage) low, and gives the backend a little cross-fragment context.
    ///
    /// The contract is strict: the returned list MUST have the same length and
    /// ordering as <paramref name="texts"/>. Element i of the result is the
    /// translation of element i of the input.
    /// </summary>
    public interface ITranslator
    {
        /// <summary>A short human-readable name, e.g. "gemini-3.5-flash-lite".</summary>
        string Name { get; }

        /// <summary>
        /// Translate every fragment in <paramref name="texts"/> into
        /// <paramref name="targetLanguage"/>.
        /// </summary>
        /// <param name="texts">Fragments to translate; never null, may be empty.</param>
        /// <param name="targetLanguage">
        /// Target language name or BCP-47 tag (e.g. "French", "fr").
        /// </param>
        /// <param name="sourceLanguage">
        /// Source language, or null to let the backend auto-detect it.
        /// </param>
        /// <returns>
        /// One translation per input fragment, in the same order. Same length
        /// as <paramref name="texts"/>.
        /// </returns>
        Task<IReadOnlyList<string>> TranslateBatchAsync(
            IReadOnlyList<string> texts,
            string targetLanguage,
            string? sourceLanguage,
            CancellationToken cancellationToken);
    }
}

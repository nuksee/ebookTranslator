using System.Threading;
using System.Threading.Tasks;

namespace EpubTranslator.Core.Caching
{
    /// <summary>
    /// A persistent key/value store of already-translated fragments. Keys are
    /// content hashes (see <see cref="TranslationCacheKey"/>), so an identical
    /// fragment is never sent to the backend — or paid for — twice. This is
    /// what makes a run resumable: re-running a partially-translated book skips
    /// every fragment already present here.
    /// </summary>
    public interface ITranslationCache
    {
        /// <summary>Returns the cached translation for <paramref name="key"/>, or null.</summary>
        string? Get(string key);

        /// <summary>Stores (or overwrites) the translation for <paramref name="key"/>.</summary>
        void Set(string key, string translation);

        /// <summary>Persists pending changes to durable storage (a checkpoint).</summary>
        Task FlushAsync(CancellationToken cancellationToken);

        /// <summary>Number of entries currently held.</summary>
        int Count { get; }
    }
}

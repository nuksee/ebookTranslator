using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EpubTranslator.Core.Caching
{
    /// <summary>
    /// A <see cref="ITranslationCache"/> backed by a single JSON file on disk.
    /// The whole map is held in memory and rewritten atomically on flush, which
    /// is simple and robust for the scale of one book (thousands of fragments).
    /// </summary>
    public sealed class JsonFileTranslationCache : ITranslationCache
    {
        private static readonly JsonSerializerOptions WriteJson = new JsonSerializerOptions
        {
            WriteIndented = false
        };

        private readonly string _path;
        private readonly ConcurrentDictionary<string, string> _entries;
        private int _dirty;

        private JsonFileTranslationCache(string path, ConcurrentDictionary<string, string> entries)
        {
            _path = path;
            _entries = entries;
        }

        /// <summary>
        /// Opens the cache at <paramref name="path"/>, loading existing entries
        /// if the file is present. A missing or unreadable file yields an empty
        /// cache rather than failing the run.
        /// </summary>
        public static JsonFileTranslationCache Open(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));

            var entries = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
            if (File.Exists(path))
            {
                try
                {
                    var json = File.ReadAllText(path);
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (loaded != null)
                    {
                        foreach (var kvp in loaded)
                        {
                            entries[kvp.Key] = kvp.Value;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
                {
                    // Corrupt or unreadable checkpoint: start fresh rather than
                    // aborting. Worst case we re-translate, which is safe.
                }
            }

            return new JsonFileTranslationCache(path, entries);
        }

        public int Count => _entries.Count;

        public string? Get(string key)
        {
            return _entries.TryGetValue(key, out var value) ? value : null;
        }

        public void Set(string key, string translation)
        {
            _entries[key] = translation;
            Interlocked.Exchange(ref _dirty, 1);
        }

        public async Task FlushAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.CompareExchange(ref _dirty, 0, 1) == 0)
            {
                return; // nothing changed since last flush
            }

            var snapshot = new Dictionary<string, string>(_entries.Count, StringComparer.Ordinal);
            foreach (var kvp in _entries)
            {
                snapshot[kvp.Key] = kvp.Value;
            }

            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Write to a sibling temp file then move into place so a crash mid
            // write can never corrupt an existing checkpoint.
            var temp = _path + ".tmp";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, WriteJson);
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await stream.WriteAsync(bytes, 0, bytes.Length, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temp, _path, overwrite: true);
        }
    }
}

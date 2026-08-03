using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Html.Parser;
using EpubTranslator.Core.Caching;
using EpubTranslator.Core.Epub;
using EpubTranslator.Core.Text;
using EpubTranslator.Core.Translation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EpubTranslator.Core
{
    /// <summary>
    /// Orchestrates a full ePub translation: open the book, translate the text
    /// of every content document (using the cache to skip already-done work and
    /// checkpointing after every batch), then repackage the result.
    /// </summary>
    public sealed class EpubTranslationService
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        private readonly ITranslator _translator;
        private readonly ITranslationCache _cache;
        private readonly IHtmlParser _parser;
        private readonly ILogger<EpubTranslationService> _logger;

        public EpubTranslationService(
            ITranslator translator,
            ITranslationCache cache,
            ILogger<EpubTranslationService>? logger = null)
        {
            _translator = translator ?? throw new ArgumentNullException(nameof(translator));
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _parser = new HtmlParser();
            _logger = logger ?? NullLogger<EpubTranslationService>.Instance;
        }

        public async Task<TranslationSummary> TranslateAsync(
            string inputPath,
            string outputPath,
            TranslationOptions options,
            IProgress<TranslationProgress>? progress,
            CancellationToken cancellationToken)
        {
            if (inputPath == null) throw new ArgumentNullException(nameof(inputPath));
            if (outputPath == null) throw new ArgumentNullException(nameof(outputPath));
            if (options == null) throw new ArgumentNullException(nameof(options));
            options.Validate();

            var workDir = options.WorkDirectory
                ?? Path.Combine(Path.GetTempPath(), "epubtranslate-" + Guid.NewGuid().ToString("N"));

            var totalSegments = 0;
            var translatedByBackend = 0;
            var servedFromCache = 0;
            var keptUntranslated = 0;
            var documentCount = 0;

            using (var package = EpubPackage.Open(inputPath, workDir))
            {
                var docs = package.XhtmlDocuments;
                documentCount = docs.Count;
                for (var d = 0; d < docs.Count; d++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var path = docs[d];
                    var name = Path.GetFileName(path);

                    var html = File.ReadAllText(path);
                    var xhtml = TranslatableXhtml.Parse(html, _parser);
                    var segments = xhtml.Segments;

                    var result = await TranslateDocumentAsync(segments, options, cancellationToken)
                        .ConfigureAwait(false);

                    xhtml.ApplyTranslations(result.Translations);
                    File.WriteAllText(path, xhtml.Serialize(), Utf8NoBom);

                    totalSegments += segments.Count;
                    translatedByBackend += result.NewlyTranslated;
                    servedFromCache += result.FromCache;
                    keptUntranslated += result.KeptUntranslated;

                    progress?.Report(new TranslationProgress(
                        d + 1, docs.Count, name,
                        result.NewlyTranslated, result.FromCache, segments.Count));
                }

                // Final checkpoint, then repackage.
                await _cache.FlushAsync(cancellationToken).ConfigureAwait(false);
                package.Save(outputPath);
            }

            return new TranslationSummary(
                documentCount,
                totalSegments,
                translatedByBackend,
                servedFromCache,
                keptUntranslated);
        }

        private async Task<DocumentResult> TranslateDocumentAsync(
            IReadOnlyList<string> segments,
            TranslationOptions options,
            CancellationToken cancellationToken)
        {
            var translations = new string[segments.Count];
            var keys = new string[segments.Count];
            var pending = new List<int>();
            var fromCache = 0;

            for (var i = 0; i < segments.Count; i++)
            {
                keys[i] = TranslationCacheKey.Compute(
                    _translator.Name, options.TargetLanguage, options.SourceLanguage, segments[i]);

                var cached = _cache.Get(keys[i]);
                if (cached != null)
                {
                    translations[i] = cached;
                    fromCache++;
                }
                else
                {
                    pending.Add(i);
                }
            }

            var newlyTranslated = 0;
            var keptUntranslated = 0;

            if (pending.Count > 0)
            {
                var lengths = new List<int>(pending.Count);
                foreach (var i in pending)
                {
                    lengths.Add(segments[i].Length);
                }

                var chunks = TextChunker.Chunk(lengths, options.MaxCharsPerBatch, options.MaxItemsPerBatch);
                foreach (var chunk in chunks)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var indices = pending.GetRange(chunk.Offset, chunk.Count);
                    var inputs = new List<string>(indices.Count);
                    foreach (var i in indices)
                    {
                        inputs.Add(segments[i]);
                    }

                    var outputs = await TranslateWithSplitAsync(inputs, options, cancellationToken)
                        .ConfigureAwait(false);

                    for (var k = 0; k < indices.Count; k++)
                    {
                        var idx = indices[k];
                        translations[idx] = outputs.Values[k];
                        _cache.Set(keys[idx], outputs.Values[k]);
                    }

                    newlyTranslated += outputs.Translated;
                    keptUntranslated += outputs.Kept;

                    // Checkpoint after every batch so a crash or quota stop loses
                    // at most one batch of work.
                    await _cache.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            return new DocumentResult(translations, newlyTranslated, fromCache, keptUntranslated);
        }

        /// <summary>
        /// Translates a batch, recovering from count mismatches by splitting the
        /// batch in half. A single fragment that still mismatches is kept in its
        /// original language rather than aborting the book. Other backend errors
        /// (e.g. exhausted quota) propagate so the run can be resumed later.
        /// </summary>
        private async Task<BatchResult> TranslateWithSplitAsync(
            IReadOnlyList<string> inputs,
            TranslationOptions options,
            CancellationToken cancellationToken)
        {
            try
            {
                var values = await _translator
                    .TranslateBatchAsync(inputs, options.TargetLanguage, options.SourceLanguage, cancellationToken)
                    .ConfigureAwait(false);
                return new BatchResult(new List<string>(values), inputs.Count, 0);
            }
            catch (TranslationCountMismatchException) when (inputs.Count > 1)
            {
                var mid = inputs.Count / 2;
                var left = await TranslateWithSplitAsync(Slice(inputs, 0, mid), options, cancellationToken)
                    .ConfigureAwait(false);
                var right = await TranslateWithSplitAsync(Slice(inputs, mid, inputs.Count - mid), options, cancellationToken)
                    .ConfigureAwait(false);

                var merged = new List<string>(inputs.Count);
                merged.AddRange(left.Values);
                merged.AddRange(right.Values);
                return new BatchResult(merged, left.Translated + right.Translated, left.Kept + right.Kept);
            }
            catch (TranslationCountMismatchException)
            {
                // Single fragment the backend won't translate cleanly: keep the
                // original so the book still builds.
                _logger.LogWarning("Keeping a fragment untranslated after repeated backend mismatch.");
                return new BatchResult(new List<string> { inputs[0] }, 0, 1);
            }
        }

        private static IReadOnlyList<string> Slice(IReadOnlyList<string> source, int offset, int count)
        {
            var slice = new List<string>(count);
            for (var i = 0; i < count; i++)
            {
                slice.Add(source[offset + i]);
            }

            return slice;
        }

        private sealed class DocumentResult
        {
            public DocumentResult(string[] translations, int newlyTranslated, int fromCache, int keptUntranslated)
            {
                Translations = translations;
                NewlyTranslated = newlyTranslated;
                FromCache = fromCache;
                KeptUntranslated = keptUntranslated;
            }

            public string[] Translations { get; }
            public int NewlyTranslated { get; }
            public int FromCache { get; }
            public int KeptUntranslated { get; }
        }

        private sealed class BatchResult
        {
            public BatchResult(List<string> values, int translated, int kept)
            {
                Values = values;
                Translated = translated;
                Kept = kept;
            }

            public List<string> Values { get; }
            public int Translated { get; }
            public int Kept { get; }
        }
    }
}

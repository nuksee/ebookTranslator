using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using EpubTranslator.Core;
using EpubTranslator.Core.Caching;
using EpubTranslator.Tests.Support;
using Xunit;

namespace EpubTranslator.Tests
{
    public class EpubTranslationServiceTests : IDisposable
    {
        private readonly string _dir;
        private readonly string _input;
        private readonly string _output;
        private readonly string _cachePath;

        public EpubTranslationServiceTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "epubtest-" + Path.GetRandomFileName());
            Directory.CreateDirectory(_dir);
            _input = Path.Combine(_dir, "sample.epub");
            _output = Path.Combine(_dir, "sample.fr.epub");
            _cachePath = Path.Combine(_dir, "sample.cache.json");
            EpubTestFactory.CreateSample(_input);
        }

        private TranslationOptions NewOptions() => new TranslationOptions
        {
            TargetLanguage = "French",
            SourceLanguage = null,
            CachePath = _cachePath,
            MaxCharsPerBatch = 4000,
            MaxItemsPerBatch = 80
        };

        [Fact]
        public async Task Translate_ReplacesTextAndPreservesAssets()
        {
            var fake = new FakeTranslator("»");
            var cache = JsonFileTranslationCache.Open(_cachePath);
            var service = new EpubTranslationService(fake, cache);

            var summary = await service.TranslateAsync(_input, _output, NewOptions(), null, CancellationToken.None);

            Assert.True(File.Exists(_output));
            Assert.True(summary.TotalSegments > 0);
            Assert.True(summary.TranslatedByBackend > 0);
            // Every fragment is accounted for. Duplicate fragments (e.g. a TOC
            // label repeating a heading) are served from the just-populated
            // cache even within the same run, so the two counts sum to the total.
            Assert.Equal(summary.TotalSegments, summary.TranslatedByBackend + summary.ServedFromCache);

            using (var archive = ZipFile.OpenRead(_output))
            {
                // ePub spec: first entry must be the mimetype.
                Assert.Equal("mimetype", archive.Entries[0].FullName);

                var chapter = ReadEntry(archive, "OEBPS/chapter1.xhtml");
                Assert.Contains("»Chapter One", chapter);
                Assert.Contains("»brown", chapter);
                // Image reference preserved.
                Assert.Contains("src=\"img/pic.png\"", chapter);

                // CSS unchanged.
                var css = ReadEntry(archive, "OEBPS/style.css");
                Assert.Equal(EpubTestFactory.CssContent, css);

                // Binary image bytes unchanged.
                var png = ReadEntryBytes(archive, "OEBPS/img/pic.png");
                Assert.Equal(EpubTestFactory.PngBytes, png);
            }
        }

        [Fact]
        public async Task Translate_SecondRun_IsFullyServedFromCache()
        {
            var fake1 = new FakeTranslator("»");
            var cache1 = JsonFileTranslationCache.Open(_cachePath);
            var service1 = new EpubTranslationService(fake1, cache1);
            var first = await service1.TranslateAsync(_input, _output, NewOptions(), null, CancellationToken.None);
            Assert.True(fake1.FragmentCount > 0);

            // Fresh service + fresh cache instance reading the same checkpoint file.
            var fake2 = new FakeTranslator("»");
            var cache2 = JsonFileTranslationCache.Open(_cachePath);
            var service2 = new EpubTranslationService(fake2, cache2);
            var second = await service2.TranslateAsync(_input, _output, NewOptions(), null, CancellationToken.None);

            Assert.Equal(0, fake2.CallCount);
            Assert.Equal(0, second.TranslatedByBackend);
            Assert.Equal(first.TotalSegments, second.ServedFromCache);
        }

        private static string ReadEntry(ZipArchive archive, string name)
        {
            var entry = archive.GetEntry(name);
            Assert.NotNull(entry);
            using (var reader = new StreamReader(entry!.Open()))
            {
                return reader.ReadToEnd();
            }
        }

        private static byte[] ReadEntryBytes(ZipArchive archive, string name)
        {
            var entry = archive.GetEntry(name);
            Assert.NotNull(entry);
            using (var stream = entry!.Open())
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}

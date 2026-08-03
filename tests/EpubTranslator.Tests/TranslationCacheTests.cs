using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EpubTranslator.Core.Caching;
using Xunit;

namespace EpubTranslator.Tests
{
    public class TranslationCacheTests
    {
        [Fact]
        public void Key_IsDeterministic()
        {
            var a = TranslationCacheKey.Compute("m", "fr", null, "hello");
            var b = TranslationCacheKey.Compute("m", "fr", null, "hello");
            Assert.Equal(a, b);
        }

        [Fact]
        public void Key_ChangesWithEveryInput()
        {
            var baseKey = TranslationCacheKey.Compute("m", "fr", null, "hello");
            Assert.NotEqual(baseKey, TranslationCacheKey.Compute("m", "de", null, "hello"));
            Assert.NotEqual(baseKey, TranslationCacheKey.Compute("m", "fr", "en", "hello"));
            Assert.NotEqual(baseKey, TranslationCacheKey.Compute("m2", "fr", null, "hello"));
            Assert.NotEqual(baseKey, TranslationCacheKey.Compute("m", "fr", null, "world"));
        }

        [Fact]
        public async Task JsonCache_RoundTripsThroughDisk()
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
            try
            {
                var cache = JsonFileTranslationCache.Open(path);
                cache.Set("k1", "v1");
                cache.Set("k2", "v2");
                await cache.FlushAsync(CancellationToken.None);

                var reopened = JsonFileTranslationCache.Open(path);
                Assert.Equal(2, reopened.Count);
                Assert.Equal("v1", reopened.Get("k1"));
                Assert.Equal("v2", reopened.Get("k2"));
                Assert.Null(reopened.Get("missing"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public async Task JsonCache_CorruptFile_StartsEmpty()
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
            File.WriteAllText(path, "{ this is not valid json ");
            try
            {
                var cache = JsonFileTranslationCache.Open(path);
                Assert.Equal(0, cache.Count);

                // Still usable afterwards.
                cache.Set("k", "v");
                await cache.FlushAsync(CancellationToken.None);
                Assert.Equal("v", JsonFileTranslationCache.Open(path).Get("k"));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}

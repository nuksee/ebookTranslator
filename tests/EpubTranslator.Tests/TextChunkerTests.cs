using System.Collections.Generic;
using EpubTranslator.Core.Text;
using Xunit;

namespace EpubTranslator.Tests
{
    public class TextChunkerTests
    {
        [Fact]
        public void Chunk_SplitsByCharacterBudget()
        {
            var lengths = new List<int> { 1000, 1000, 1000, 1000, 1000 };
            var chunks = TextChunker.Chunk(lengths, maxChars: 2500, maxItems: 80);

            Assert.Equal(3, chunks.Count);
            Assert.Equal((0, 2), (chunks[0].Offset, chunks[0].Count));
            Assert.Equal((2, 2), (chunks[1].Offset, chunks[1].Count));
            Assert.Equal((4, 1), (chunks[2].Offset, chunks[2].Count));
        }

        [Fact]
        public void Chunk_SplitsByItemCount()
        {
            var lengths = new List<int> { 1, 1, 1, 1, 1 };
            var chunks = TextChunker.Chunk(lengths, maxChars: 1_000_000, maxItems: 2);

            Assert.Equal(3, chunks.Count);
            Assert.Equal(2, chunks[0].Count);
            Assert.Equal(2, chunks[1].Count);
            Assert.Equal(1, chunks[2].Count);
        }

        [Fact]
        public void Chunk_OversizedSingleFragment_GetsOwnChunk()
        {
            var lengths = new List<int> { 5000 };
            var chunks = TextChunker.Chunk(lengths, maxChars: 4000, maxItems: 80);

            Assert.Single(chunks);
            Assert.Equal(1, chunks[0].Count);
        }

        [Fact]
        public void Chunk_Empty_ReturnsNothing()
        {
            var chunks = TextChunker.Chunk(new List<int>(), maxChars: 100, maxItems: 10);
            Assert.Empty(chunks);
        }
    }
}
